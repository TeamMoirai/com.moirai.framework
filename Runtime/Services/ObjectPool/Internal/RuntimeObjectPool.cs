using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Moirai.Atropos.ObjectPool
{
    /// <summary>
    /// 运行时 GameObject 池，使用分页 Slot 存储 + 侵入式链表实现零 GC 热路径，维护经共享调度器驱动。
    /// </summary>
    internal sealed class RuntimeObjectPool : MemoryObject, IPoolMaintenanceItem
    {
        #region 常量 [CONSTANTS]

        /// <summary>
        /// 槽位状态机。Transitioning=激活/回收回调（含 OnEnable/OnDisable 序列）执行中——
        /// 一切回收与租约路径按非 Active 拒绝，防回调重入（计数双扣、OnDespawn 双发、同槽二次挂入 inactive 链）。
        /// </summary>
        private enum SlotState : byte
        {
            Free = 0,
            Inactive = 1,
            Active = 2,
            Transitioning = 3
        }

        private const int WARMUP_CREATE_BATCH = 8;
        private const float WARMUP_FRAME_BUDGET_SECONDS = 0.001f;

        /// <summary>兜底僵尸清扫间隔秒数——池无自发到期维护且有实例时按此周期扫描外部销毁的槽位。</summary>
        private const float ZOMBIE_SWEEP_SECONDS = 30f;

        /// <summary>维护故障退避基准秒数：按下限与上限夹住 <c>基准 × 连续失败次数</c>。</summary>
        /// <remarks>
        /// 只退避不摘出维护项：维护是槽位泄漏的唯一回收通道，退避仅阻止 <c>due == now</c> 的池每帧重投。
        /// </remarks>
        private const float MAINTENANCE_FAULT_BACKOFF_SECONDS = 5f;

        private const float MAINTENANCE_FAULT_BACKOFF_MAX_SECONDS = 60f;

        #endregion

        #region 结构体 [STRUCTS]

        private struct Slot
        {
            public GameObject Instance;
            public Transform Transform;
            public object UserData;
            public IObjectPoolable[] Poolables;
            public int PoolableCount;
            public float SpawnTime;
            public float LastReleaseTime;
            public int PrevInactive;
            public int NextInactive;
            public uint Generation;
            public SlotState State;
            // 归还时父级失活无法当场 SetParent（Unity 禁止迁出过渡中的父级），
            // 标记后由帧边界补偿归池，避免实例永久滞留失活容器。
            public bool NeedsReparent;
        }

        #endregion

        #region 字段 [FIELDS]

        private PoolMaintenanceScheduler _scheduler;
        private readonly PrefabSource _prefabSource = new PrefabSource();
        private PooledInstanceRegistry _registry;
        private PoolCompiledRule _rule;
        private string _location;
        private Transform _root;
        private float _nextMaintenanceAt;
        private int _maintenanceFailureCount;
        // 关停标志：Shutdown 会把槽位页归还 ArrayPool，挂起中的异步续体（SpawnAsync / WarmupAsync）
        // 若在其后复跑，写的就是可能已被他池复用的内存，故一切异步入口续跑前必须先问它。
        private bool _isShuttingDown;
        // 隐藏托管：根对象自身实现 IObjectPoolable 即为真——回收不代管 SetActive(false)，由池件 OnDespawn 自管
        private bool _ownsVisibility;

        private PoolSlotStorage<Slot> _storage;

        private int _inactiveHead;
        private int _inactiveTail;
        private int _activeCount;
        private int _inactiveCount;
        private int _totalCount;
        private int _retainTarget;
        private int _spawnCount;
        private int _despawnCount;
        private int _hitCount;
        private int _missCount;
        private int _expandCount;
        private int _destroyCount;
        private int _peakActive;
        private uint _generationCounter;
        private readonly List<IObjectPoolable> _poolableBuffer = new List<IObjectPoolable>(8);
        // 归还时父级处于失活过渡、无法当场迁移的槽位；由帧边界补偿归池。
        private readonly List<int> _pendingReparent = new List<int>(8);

        private static readonly Comparison<ObjectPoolInstanceSnapshot> s_InstanceComparer = CompareInstanceSnapshot;

        #endregion

        #region 属性 [PROPERTIES]

        /// <summary>获取资源地址。</summary>
        public string Location => _location;

        /// <summary>获取分组名称。</summary>
        public string Group => _rule.Group;

        /// <summary>获取对象总数。</summary>
        public int TotalCount => _totalCount;

        /// <summary>获取活跃对象数量。</summary>
        public int ActiveCount => _activeCount;

        /// <summary>获取非活跃对象数量。</summary>
        public int InactiveCount => _inactiveCount;

        /// <summary>获取预制体是否已就绪（Location 源需已加载；External 源取决于 prefab 是否有效）。</summary>
        public bool IsPrefabLoaded => _prefabSource.IsReady;

        /// <summary>获取下次维护时间。</summary>
        public float NextMaintenanceAt => _nextMaintenanceAt;

        #endregion

        #region 维护调度 [MAINTENANCE SCHEDULING]

        /// <summary>维护堆索引——由 <see cref="PoolMaintenanceScheduler"/> 独占维护。</summary>
        public int MaintenanceHeapIndex { get; set; } = -1;

        #endregion

        #region 初始化 [INITIALIZATION]

        /// <summary>
        /// 初始化池（资源地址加载预制体）。
        /// </summary>
        /// <param name="scheduler">所属服务的维护调度器。</param>
        /// <param name="rule">编译后的池规则。</param>
        /// <param name="location">资源地址。</param>
        /// <param name="loader">预制体加载器。</param>
        /// <param name="inactiveRoot">非活跃对象挂载根。</param>
        /// <param name="registry">实例注册表。</param>
        public void Initialize(
            PoolMaintenanceScheduler scheduler,
            in PoolCompiledRule rule,
            string location,
            IPrefabLoader loader,
            Transform inactiveRoot,
            PooledInstanceRegistry registry)
        {
            InitializeCore(scheduler, rule, location, inactiveRoot, registry);
            _prefabSource.InitializeLocation(loader);
        }

        /// <summary>
        /// 初始化池（外部预制体引用，池不负责卸载预制体）。
        /// </summary>
        /// <param name="scheduler">所属服务的维护调度器。</param>
        /// <param name="rule">编译后的池规则。</param>
        /// <param name="location">池键（合成地址）。</param>
        /// <param name="prefab">外部预制体引用。</param>
        /// <param name="inactiveRoot">非活跃对象挂载根。</param>
        /// <param name="registry">实例注册表。</param>
        public void InitializeWithPrefab(
            PoolMaintenanceScheduler scheduler,
            in PoolCompiledRule rule,
            string location,
            GameObject prefab,
            Transform inactiveRoot,
            PooledInstanceRegistry registry)
        {
            InitializeCore(scheduler, rule, location, inactiveRoot, registry);
            _prefabSource.InitializeExternal(prefab);
        }

        private void InitializeCore(
            PoolMaintenanceScheduler scheduler,
            in PoolCompiledRule rule,
            string location,
            Transform inactiveRoot,
            PooledInstanceRegistry registry)
        {
            _scheduler = scheduler;
            _rule = rule;
            _location = location;
            _registry = registry;
            _root = inactiveRoot;
            _retainTarget = rule.MinIdle;
            _nextMaintenanceAt = float.MaxValue;
            _maintenanceFailureCount = 0;
            _inactiveHead = -1;
            _inactiveTail = -1;
            _pendingReparent.Clear();
            _storage.Initialize();
            ScheduleMaintenance(float.MaxValue);
        }

        #endregion

        #region 公共方法 — Spawn [PUBLIC SPAWN]

        /// <summary>
        /// 同步获取对象。
        /// </summary>
        /// <remarks>
        /// Location 源需预制体已加载（先 <c>LoadPrefab</c> / <c>Warmup</c> / <c>SpawnAsync</c>），否则返回 <c>null</c>；External 源需 prefab 引用仍有效。
        /// </remarks>
        public GameObject Spawn(Transform parent)
        {
            if (!_prefabSource.IsExternal && !_prefabSource.IsReady)
            {
                return null;
            }

            if (!_prefabSource.EnsureLoaded(_location))
            {
                return null;
            }

            return SpawnPrepared(parent);
        }

        /// <summary>
        /// 异步获取对象。
        /// </summary>
        public async UniTask<GameObject> SpawnAsync(Transform parent, CancellationToken cancellationToken)
        {
            if (!await _prefabSource.EnsureLoadedAsync(_location, cancellationToken))
            {
                return null;
            }

            // 等预制体期间池可能已被关停（槽位页已归还 ArrayPool）：只能按"取不到对象"降级，不能再碰存储。
            if (_isShuttingDown)
            {
                return null;
            }

            return SpawnPrepared(parent);
        }

        /// <summary>
        /// 异步预热指定数量的对象。
        /// </summary>
        public async UniTask WarmupAsync(int count, CancellationToken cancellationToken)
        {
            int target = Mathf.Min(Mathf.Max(0, count), _rule.HardCapacity);
            if (target <= 0 || _inactiveCount >= target)
            {
                return;
            }

            if (!await _prefabSource.EnsureLoadedAsync(_location, cancellationToken))
            {
                return;
            }

            int createdThisFrame = 0;
            float frameStart = Time.realtimeSinceStartup;
            // 关停判据挂在循环条件上：Yield 之后每次续跑都会先过它，池已 Shutdown 就绝不再建实例。
            while (!_isShuttingDown && _inactiveCount < target && _totalCount < _rule.HardCapacity)
            {
                int slotIndex = CreateTrackedInstance();
                if (slotIndex < 0)
                {
                    break;
                }

                ParkInactive(slotIndex);
                createdThisFrame++;
                if (createdThisFrame >= WARMUP_CREATE_BATCH || Time.realtimeSinceStartup - frameStart >= WARMUP_FRAME_BUDGET_SECONDS)
                {
                    createdThisFrame = 0;
                    frameStart = Time.realtimeSinceStartup;
                    await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
                }
            }

            // 已关停的池不得再把自己挂回调度堆（调度项会带着已归还的存储被唤醒）。
            if (!_isShuttingDown)
            {
                RefreshMaintenance();
            }
        }

        #endregion

        #region 公共方法 — 预制体加载 [PUBLIC PREFAB LOADING]

        /// <summary>
        /// 同步加载预制体。
        /// </summary>
        public GameObject LoadPrefab()
        {
            return _prefabSource.EnsureLoaded(_location) ? _prefabSource.Prefab : null;
        }

        /// <summary>
        /// 异步加载预制体。
        /// </summary>
        public async UniTask<GameObject> LoadPrefabAsync(CancellationToken cancellationToken)
        {
            return await _prefabSource.EnsureLoadedAsync(_location, cancellationToken) ? _prefabSource.Prefab : null;
        }

        #endregion

        #region 公共方法 — 回收与租约 [PUBLIC DESPAWN & LEASE]

        /// <summary>
        /// 按槽位与租期代系回收活跃实例。
        /// </summary>
        public bool TryRelease(int slotIndex, uint generation)
        {
            if (!_storage.IsValidIndex(slotIndex))
            {
                return false;
            }

            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            if (slot.Generation != generation || slot.State != SlotState.Active)
            {
                return false;
            }

            ReleaseTrackedInstance(slotIndex);
            return true;
        }

        /// <summary>
        /// 按槽位与实例引用回收（代系由 Slot 独占校验）。
        /// </summary>
        public EPoolReleaseResult ReleaseByInstance(int slotIndex, GameObject instance)
        {
            if (!_storage.IsValidIndex(slotIndex))
            {
                return EPoolReleaseResult.NotOwned;
            }

            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            if (!ReferenceEquals(slot.Instance, instance))
            {
                return EPoolReleaseResult.NotOwned;
            }

            if (slot.State != SlotState.Active)
            {
                return EPoolReleaseResult.NotActive;
            }

            ReleaseTrackedInstance(slotIndex);
            return EPoolReleaseResult.Released;
        }

        /// <summary>
        /// 尝试绑定租约：仅 Active 且实例有效时返回租期代系与引用。
        /// </summary>
        public bool TryBindLease(int slotIndex, out uint generation, out GameObject instance, out Transform transform)
        {
            generation = 0;
            instance = null;
            transform = null;
            if (!_storage.IsValidIndex(slotIndex))
            {
                return false;
            }

            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            if (slot.State != SlotState.Active || slot.Instance == null)
            {
                return false;
            }

            generation = slot.Generation;
            instance = slot.Instance;
            transform = slot.Transform;
            return true;
        }

        /// <summary>
        /// 槽位是否仍指向有效 Active 实例。
        /// </summary>
        public bool IsAlive(int slotIndex, uint generation)
        {
            if (!_storage.IsValidIndex(slotIndex))
            {
                return false;
            }

            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            return slot.Generation == generation && slot.State == SlotState.Active && slot.Instance != null;
        }

        /// <summary>
        /// 获取实例与 Transform（代系校验）。
        /// </summary>
        public bool TryGetInstance(int slotIndex, uint generation, out GameObject instance, out Transform transform)
        {
            instance = null;
            transform = null;
            if (!IsAlive(slotIndex, generation))
            {
                return false;
            }

            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            instance = slot.Instance;
            transform = slot.Transform;
            return true;
        }

        /// <summary>
        /// 获取用户数据。
        /// </summary>
        public T GetUserData<T>(int slotIndex) where T : class =>
            _storage.IsValidIndex(slotIndex) ? _storage.GetSlotRef(slotIndex).UserData as T : null;

        /// <summary>
        /// 获取或创建用户数据。
        /// </summary>
        public T GetOrAddUserData<T>(int slotIndex) where T : class, new()
        {
            if (!_storage.IsValidIndex(slotIndex))
            {
                return null;
            }

            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            if (slot.UserData is T typed)
            {
                return typed;
            }

            if (slot.UserData != null)
            {
                return null;
            }

            typed = new T();
            slot.UserData = typed;
            return typed;
        }

        /// <summary>
        /// 覆盖用户数据。
        /// </summary>
        public void SetUserData(int slotIndex, object value)
        {
            if (_storage.IsValidIndex(slotIndex))
            {
                _storage.GetSlotRef(slotIndex).UserData = value;
            }
        }

        #endregion

        #region 公共方法 — 维护 [PUBLIC MAINTENANCE]

        /// <summary>
        /// 执行维护操作（由调度器到期唤醒或服务低内存遍历调用）。
        /// </summary>
        /// <param name="now">当前缩放时钟。</param>
        /// <param name="lowMemory">是否为低内存强制维护。</param>
        public void ExecuteMaintenance(float now, bool lowMemory)
        {
            try
            {
                SweepDestroyedInstances();
                PoolRecyclePlan plan = PoolPolicyPlanner.Plan(in _rule, _totalCount, lowMemory);
                _retainTarget = Mathf.Clamp(plan.RetainTarget, _rule.MinIdle, _rule.HardCapacity);

                int budget = Mathf.Max(1, plan.TrimBudget);
                while (_inactiveHead >= 0 && budget > 0 && ShouldTrimHead(now, in plan))
                {
                    // 预算先扣：抛出若发生在摘链之前，后扣会让本轮原地打转。
                    budget--;
                    try
                    {
                        DestroyTrackedInstance(_inactiveHead);
                    }
                    catch (Exception exception)
                    {
                        // 有意隔离：单个实例的 OnPooledDestroy 抛出不得截断本轮其余裁剪。
                        // 该槽位的销毁与归还已由 DestroyTrackedInstance 的 finally 结清。
                        LogUtility.Fatal(exception);
                    }
                }

                if (_prefabSource.IsReady && _totalCount == 0 && plan.UnloadPrefab && !_prefabSource.IsExternal)
                {
                    _prefabSource.UnloadIfOwned();
                }

                _maintenanceFailureCount = 0;
            }
            catch (Exception exception)
            {
                // 能逃到这里的不再是用户回调（那些都在循环里逐项隔离了），而是框架自身缺陷。
                // 带上池身份再报一次：调度器那一层的日志只能给出异常，指不出是哪个池在退化。
                _maintenanceFailureCount++;
                LogUtility.Fatal(
                    "[ObjectPool] Maintenance faulted (consecutive {0}), next wake backed off. Rule:{1}, Location:{2}\n{3}",
                    _maintenanceFailureCount, _rule.EntryName, _location, exception);
            }
            finally
            {
                // 必达：本轮半途抛出绝不能让池从调度堆上消失——那会让泄漏再无回收通道。
                RefreshMaintenance();
            }
        }

        /// <summary>
        /// 刷新池（强制回收所有非活跃对象）。
        /// </summary>
        public void Flush()
        {
            ExecuteMaintenance(Time.time, true);
        }

        #endregion

        #region 公共方法 — 关闭 [PUBLIC SHUTDOWN]

        /// <summary>
        /// 关闭池，销毁所有对象。
        /// </summary>
        public void Shutdown()
        {
            _isShuttingDown = true;
            // 先摘调度：_prefabSource.Shutdown() 一旦抛出，池不该还留在调度堆上等着被唤醒。
            _scheduler.Remove(this);
            _prefabSource.Shutdown();

            try
            {
                int slotCount = _storage.SlotCount;
                for (int i = 0; i < slotCount; i++)
                {
                    ref Slot slot = ref _storage.GetSlotRef(i);
                    if (slot.State == SlotState.Free && slot.Instance == null)
                    {
                        continue;
                    }

                    try
                    {
                        InvokeOnPooledDestroy(ref slot);
                    }
                    catch (Exception exception)
                    {
                        // 有意隔离：关停里单个池件的回调抛出，不得让整池其余实例躲过销毁
                        LogUtility.Fatal(exception);
                    }

                    try
                    {
                        GameObject instance = slot.Instance;
                        _registry?.Unregister(instance);
                        if (instance != null)
                        {
                            PoolDestroyUtility.Destroy(instance);
                        }
                    }
                    catch (Exception exception)
                    {
                        // 有意隔离：注销/销毁自身抛出同样不得中止整池拆除。
                        LogUtility.Fatal(exception);
                    }
                    finally
                    {
                        // 账目必达：漏掉 ClearSlot 会把该槽位租用的 Poolables 数组永远留在数组池外
                        // （ReturnStorage 只兜未清的槽位，与这里配对而非重复归还）。
                        ClearSlot(ref slot);
                        _destroyCount++;
                    }
                }
            }
            finally
            {
                _inactiveHead = -1;
                _inactiveTail = -1;
                _activeCount = 0;
                _inactiveCount = 0;
                _totalCount = 0;
                _maintenanceFailureCount = 0;
                _pendingReparent.Clear();

                // 页数组立即归还，不依赖后续 MemoryPool.Clear 配对。
                ReturnStorage();
            }
        }

        #endregion

        #region 公共方法 — 快照 [PUBLIC SNAPSHOT]

        /// <summary>
        /// 创建池快照。
        /// </summary>
        public ObjectPoolSnapshot CreateSnapshot(bool includeInstances)
        {
            float now = Time.time;
            ObjectPoolSnapshot snapshot = MemoryPool.Acquire<ObjectPoolSnapshot>();
            snapshot.entryName = _rule.EntryName;
            snapshot.group = _rule.Group;
            snapshot.location = _location;
            snapshot.policy = _rule.Policy;
            snapshot.minIdle = _rule.MinIdle;
            snapshot.retainTarget = _retainTarget;
            snapshot.softCapacity = _rule.SoftCapacity;
            snapshot.hardCapacity = _rule.HardCapacity;
            snapshot.unloadPrefab = _rule.UnloadPrefab;
            snapshot.totalCount = _totalCount;
            snapshot.activeCount = _activeCount;
            snapshot.inactiveCount = _inactiveCount;
            snapshot.prefabLoaded = _prefabSource.IsReady;
            snapshot.nextMaintenanceIn = _nextMaintenanceAt >= float.MaxValue ? -1f : Mathf.Max(0f, _nextMaintenanceAt - now);
            snapshot.spawnCount = _spawnCount;
            snapshot.despawnCount = _despawnCount;
            snapshot.hitCount = _hitCount;
            snapshot.missCount = _missCount;
            snapshot.expandCount = _expandCount;
            snapshot.destroyCount = _destroyCount;
            snapshot.peakActive = _peakActive;
            if (includeInstances)
            {
                FillInstances(snapshot, now);
            }

            return snapshot;
        }

        /// <summary>
        /// 填充实例快照。
        /// </summary>
        public void FillInstances(ObjectPoolSnapshot snapshot)
        {
            FillInstances(snapshot, Time.time);
        }

        #endregion

        #region MemoryObject 重写 [MEMORY OBJECT OVERRIDE]

        /// <summary>
        /// 清理池状态。
        /// </summary>
        public override void Clear()
        {
            ReturnStorage();
            _prefabSource.Clear();
            _scheduler = null;
            _registry = null;
            _rule = default;
            _location = null;
            _root = null;
            _nextMaintenanceAt = float.MaxValue;
            _maintenanceFailureCount = 0;
            _inactiveHead = -1;
            _inactiveTail = -1;
            _activeCount = 0;
            _inactiveCount = 0;
            _totalCount = 0;
            _retainTarget = 0;
            _spawnCount = 0;
            _despawnCount = 0;
            _hitCount = 0;
            _missCount = 0;
            _expandCount = 0;
            _destroyCount = 0;
            _peakActive = 0;
            // 回收再用的池必须解开关停判定：本对象经 MemoryPool.Acquire/Release 循环使用
            // （见 DefaultObjectPoolBackend），残留 true 会让复用池的 SpawnAsync 永久返回 null、
            // WarmupAsync 永不挂调度，且第二次 Shutdown 被自身重入守卫吞掉——同步 Spawn 照常，故极隐蔽。
            _isShuttingDown = false;
            // 代系计数在池对象 CLR 生命期内单调递增，避免回收再用时与陈旧租约碰撞。
        }

        #endregion

        #region 私有方法 — Spawn 核心 [PRIVATE SPAWN CORE]

        private GameObject SpawnPrepared(Transform parent)
        {
            _spawnCount++;
            int slotIndex = -1;
            while (_inactiveTail >= 0)
            {
                slotIndex = _inactiveTail;
                RemoveFromInactive(slotIndex);
                // Sticky 池可能长期不排维护：外部 Destroy 的槽位在此惰性清扫。
                if (_storage.GetSlotRef(slotIndex).Instance == null)
                {
                    // 槽位已由上面的弹出摘链，且 State 仍是 Inactive：再走 RemoveDestroyedSlot
                    // 会对同一槽位二次 RemoveFromInactive，此时 Prev/Next 已被置 -1，
                    // 会把 _inactiveHead/_inactiveTail 一起抹平、_inactiveCount 多减一次。
                    ClearDestroyedSlot(slotIndex);
                    slotIndex = -1;
                    continue;
                }

                _hitCount++;
                break;
            }

            if (slotIndex < 0)
            {
                _missCount++;
                // 扩容前惰性清扫外部销毁的僵尸槽位（含 Active）——Sticky 池可能长期不排维护，
                // 清扫腾出的容量供本次分配复用，避免僵尸把池撑大。
                SweepDestroyedInstances();
                slotIndex = CreateTrackedInstance();
                if (slotIndex < 0)
                {
                    RefreshMaintenance();
                    return null;
                }
            }

            ActivateTrackedInstance(slotIndex, parent);
            if (_activeCount > _peakActive)
            {
                _peakActive = _activeCount;
            }

            RefreshMaintenance();
            return _storage.GetSlotRef(slotIndex).Instance;
        }

        private void ActivateTrackedInstance(int slotIndex, Transform parent)
        {
            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            // 过渡态：整个激活序列（SetParent/SetActive 触发的 OnEnable、OnSpawn 回调）期间
            // 拒绝一切回收与租约路径——回调重入 Despawn 会计数双扣、同槽二次挂链。
            slot.State = SlotState.Transitioning;
            // 租期级代系：每次激活递增，使旧租约在槽位复用后必然失效。
            slot.Generation = ++_generationCounter;
            // 借出即接管层级：后续 normal SetParent(parent) 会把实例从任意旧父级迁出，
            // 故清掉上一帧归还时登记的延迟归位，避免帧边界补偿又把活跃实例拽回池根。
            slot.NeedsReparent = false;
            _activeCount++;
            slot.Transform.SetParent(parent, false);
            if (_prefabSource.Prefab != null)
            {
                // 与 Object.Instantiate(prefab, parent) 对齐：复用实例重置到预制体局部姿态。
                Transform prefabTransform = _prefabSource.Prefab.transform;
                slot.Transform.localPosition = prefabTransform.localPosition;
                slot.Transform.localRotation = prefabTransform.localRotation;
                slot.Transform.localScale = prefabTransform.localScale;
            }

            // 借出激活归池（预热实例入链时已隐藏）；隐藏可托管：根对象自带池件时
            // 回收不代管 SetActive(false)，由池件的 OnDespawn 自行控制
            if (!slot.Instance.activeSelf)
            {
                slot.Instance.SetActive(true);
            }

            ObjectPoolSpawnContext context = new ObjectPoolSpawnContext(_location, _rule.Group, parent, (uint)Time.frameCount);
            try
            {
                InvokeOnSpawn(ref slot, in context);
            }
            catch
            {
                // 回调抛出时调用方拿不到实例引用：不回滚就变成一个谁都无法归还的活跃对象，
                // _activeCount 与活跃链一起虚高。回滚后原样上抛，不改变对调用方的异常契约。
                // 回调无法再经池路径动本槽（Transitioning 拒绝一切回收/租约），State 仍为
                // Transitioning 即可安全回滚。
                if (slot.State == SlotState.Transitioning)
                {
                    _activeCount--;
                    // 托管档（根对象自带池件）可见性归池件自管，回滚不代管隐藏
                    if (!_ownsVisibility && slot.Instance != null && slot.Instance.activeSelf)
                    {
                        slot.Instance.SetActive(false);
                    }

                    ParkInactive(slotIndex);
                    RefreshMaintenance();
                }

                throw;
            }

            slot.State = SlotState.Active;
        }

        private void ReleaseTrackedInstance(int slotIndex)
        {
            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            if (slot.State != SlotState.Active)
            {
                return;
            }

            // 帧末延迟销毁窗口：外部 Destroy 后实例已假空，禁止再访问 .activeSelf。
            if (slot.Instance == null)
            {
                RemoveDestroyedSlot(slotIndex);
                return;
            }

            _despawnCount++;
            _activeCount = Mathf.Max(0, _activeCount - 1);
            // 过渡态：OnDespawn 回调窗口内拒绝一切回收与租约路径，防重入递归（计数双扣、双发、二次挂链）。
            slot.State = SlotState.Transitioning;
            try
            {
                InvokeOnDespawn(ref slot);
            }
            catch (Exception exception)
            {
                // 有意隔离：OnDespawn 属于拆除路径，抛出也必须走完隐藏与入链，
                // 否则实例停在 Active 态、既不回 inactive 链也不再被维护回收。
                LogUtility.Fatal(exception);
            }

            // 回调窗口结束：先落回稳定态再走隐藏与入链——SetActive(false) 触发的 OnDisable
            // 若再重入回收，按非 Active 判拒绝。
            slot.State = SlotState.Inactive;

            if (slot.Instance == null)
            {
                // 实例已在 OnDespawn 里同步销毁（EditMode 的 DestroyImmediate、或用户直接 DestroyImmediate）：
                // 绝不能入 inactive 链——槽位会停在 Inactive 却不在链上，trim 与 SpawnPrepared 的惰性清扫
                // 都看不见它，日后它作为僵尸被摘除时还会以 Prev/Next 均为 -1 走一遍 RemoveFromInactive，
                // 把整条 inactive 链的头尾指针抹平。摘链与 _activeCount 本方法已结清，故走 ClearDestroyedSlot。
                ClearDestroyedSlot(slotIndex);
                return;
            }

            // 可见性托管：根对象自带池件时由其 OnDespawn 自管隐藏（池不做 SetActive）
            if (!_ownsVisibility && slot.Instance.activeSelf)
            {
                slot.Instance.SetActive(false);
            }

            ParkInactive(slotIndex);
            RefreshMaintenance();
        }

        private void ParkInactive(int slotIndex)
        {
            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            slot.State = SlotState.Inactive;
            slot.LastReleaseTime = Time.time;

            Transform parent = slot.Transform.parent;
            // 情形一/二：父级已删除（Unity 侧表现为 null）或父级仍活跃——无过渡约束，
            // 立即归池。注意此时实例本身必然存活：ReleaseTrackedInstance 入口与回调后
            // 已有两次 Instance == null 检查，走到这里的槽位都有效。
            if (parent == null || parent.gameObject.activeInHierarchy)
            {
                slot.NeedsReparent = false;
                slot.Transform.SetParent(_root, false);
            }
            // 情形三/四：父级失活。activeInHierarchy 无法区分「正处于 SetActive(false)
            // 过渡栈内」（此刻 SetParent 会报 Unity 错误）与「已稳定失活」（此刻安全）。
            // 因此统一延迟到帧边界补偿：过渡态下一帧已结束、迁移安全；稳定态下一帧迁也没问题。
            // 绝不「跳过且永不补偿」——那会让实例永久滞留失活容器，随容器销毁成僵尸或产生幽灵布局。
            else
            {
                slot.NeedsReparent = true;
                _pendingReparent.Add(slotIndex);
            }

            AddToInactiveTail(slotIndex);
        }

        /// <summary>
        /// 帧边界补偿：把归还时因父级失活而暂留原容器的实例迁回池根。
        /// </summary>
        /// <remarks>
        /// 必须在 Unity 的激活/失活回调栈之外调用（由后端每帧 Tick 驱动），
        /// 届时过渡已结束，SetParent 不再触发 "Cannot set parent while activating or deactivating"。
        /// 借出（ActivateTrackedInstance）会清掉标志，故已复用的槽位不会被误迁。
        /// </remarks>
        internal void FlushPendingReparent()
        {
            int count = _pendingReparent.Count;
            if (count == 0)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                int slotIndex = _pendingReparent[i];
                if (!_storage.IsValidIndex(slotIndex))
                {
                    continue;
                }

                ref Slot slot = ref _storage.GetSlotRef(slotIndex);
                if (!slot.NeedsReparent)
                {
                    // 已在本次归还到下一帧之间被借出并清标志。
                    continue;
                }

                // 槽位可能在等待期间被外部销毁（容器连带销毁）或被裁剪回收。
                // 有效性与实例存活都复查，避免对假空 transform 调用 SetParent。
                if (slot.State != SlotState.Inactive || slot.Instance == null)
                {
                    slot.NeedsReparent = false;
                    continue;
                }

                slot.Transform.SetParent(_root, false);
                slot.NeedsReparent = false;
            }

            _pendingReparent.Clear();
        }

        #endregion

        #region 私有方法 — 实例管理 [PRIVATE INSTANCE MANAGEMENT]

        private int CreateTrackedInstance()
        {
            if (_totalCount >= _rule.HardCapacity)
            {
                // 硬顶自愈：优先清扫外部销毁的僵尸槽位（Active / Inactive 均可），腾出容量后再判定。
                SweepDestroyedInstances();
                if (_totalCount >= _rule.HardCapacity)
                {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    LogUtility.Warning("[ObjectPool] HardCapacity reached. Rule:{0}, Location:{1}, Hard:{2}",
                        _rule.EntryName, _location, _rule.HardCapacity);
#endif
                    return -1;
                }
            }

            int slotIndex = _storage.AllocSlot();
            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            slot = default;
            slot.Generation = ++_generationCounter;
            slot.State = SlotState.Inactive;
            slot.SpawnTime = Time.time;
            slot.LastReleaseTime = Time.time;
            slot.PrevInactive = -1;
            slot.NextInactive = -1;
            slot.Instance = UnityEngine.Object.Instantiate(_prefabSource.Prefab, _root, false);
            slot.Transform = slot.Instance.transform;
#if UNITY_EDITOR
            slot.Instance.name = StringUtility.Format("{0}[Pool]", _prefabSource.Prefab.name);
#endif
            if (slot.Instance.activeSelf)
            {
                slot.Instance.SetActive(false);
            }

            _registry?.Register(slot.Instance, this, slotIndex);
            CachePoolables(ref slot);
            // 首实例上探测隐藏托管档：根对象自带池件 → 回收不代管隐藏（后续实例同 prefab，档位一致）
            if (_totalCount == 0)
            {
                _ownsVisibility = slot.PoolableCount > 0 && slot.Poolables[0] != null
                    && (slot.Instance.GetComponent<IObjectPoolable>() != null);
            }
            _totalCount++;
            _expandCount++;
            return slotIndex;
        }

        private void DestroyTrackedInstance(int slotIndex)
        {
            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            RemoveFromInactive(slotIndex);
            if (slot.State == SlotState.Active)
            {
                _activeCount = Mathf.Max(0, _activeCount - 1);
            }

            try
            {
                InvokeOnPooledDestroy(ref slot);
            }
            finally
            {
                // 拆除必须走完：回调抛出也不能让实例躲过销毁、槽位永久占着索引与计数。
                GameObject instance = slot.Instance;
                _registry?.Unregister(instance);
                if (instance != null)
                {
                    PoolDestroyUtility.Destroy(instance);
                }

                ClearSlot(ref slot);
                _storage.FreeSlot(slotIndex);
                _totalCount = Mathf.Max(0, _totalCount - 1);
                _destroyCount++;
            }
        }

        private void RemoveDestroyedSlot(int slotIndex)
        {
            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            RemoveFromInactive(slotIndex);
            if (slot.State == SlotState.Active)
            {
                _activeCount = Mathf.Max(0, _activeCount - 1);
            }

            ClearDestroyedSlot(slotIndex);
        }

        /// <summary>
        /// 销毁实例已失效的槽位的收尾摘除。调用方须自行完成 inactive 摘链与 <c>_activeCount</c> 扣减。
        /// </summary>
        private void ClearDestroyedSlot(int slotIndex)
        {
            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            try
            {
                InvokeOnPooledDestroy(ref slot);
            }
            finally
            {
                // 僵尸槽位也要完成摘除与归还，否则清扫本身成为新的泄漏源。
                _registry?.Unregister(slot.Instance);
                ClearSlot(ref slot);
                _storage.FreeSlot(slotIndex);
                _totalCount = Mathf.Max(0, _totalCount - 1);
                _destroyCount++;
                RefreshMaintenance();
            }
        }

        private void SweepDestroyedInstances()
        {
            int slotCount = _storage.SlotCount;
            for (int i = 0; i < slotCount; i++)
            {
                ref Slot slot = ref _storage.GetSlotRef(i);
                if (slot.State != SlotState.Free && slot.Instance == null)
                {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    LogUtility.Warning("[ObjectPool] Pooled object destroyed outside pool. Rule:{0}, Location:{1}",
                        _rule.EntryName, _location);
#endif
                    try
                    {
                        RemoveDestroyedSlot(i);
                    }
                    catch (Exception exception)
                    {
                        // 有意隔离：一个僵尸槽位的 OnPooledDestroy 抛出不得中止本轮其余槽位的清扫。
                        // 槽位自身的账已由 ClearDestroyedSlot 的 finally 结清。
                        LogUtility.Fatal(exception);
                    }
                }
            }
        }

        #endregion

        #region 私有方法 — 维护调度 [PRIVATE MAINTENANCE]

        private bool ShouldTrimHead(float now, in PoolRecyclePlan plan)
        {
            if (_inactiveHead < 0 || _totalCount <= plan.RetainTarget)
            {
                return false;
            }

            if (plan.ForceTrim || _rule.Policy == EPoolPolicy.Fixed || _totalCount > _rule.SoftCapacity)
            {
                return true;
            }

            if (_rule.Policy == EPoolPolicy.Sticky)
            {
                return false;
            }

            return now - _storage.GetSlotRef(_inactiveHead).LastReleaseTime >= _rule.IdleSeconds;
        }

        private void RefreshMaintenance()
        {
            float now = Time.time;
            float due = float.MaxValue;
            if (_rule.Policy != EPoolPolicy.Sticky)
            {
                int retain = Mathf.Max(_rule.MinIdle, _retainTarget);
                if (_inactiveHead >= 0 && _totalCount > retain)
                {
                    // 与执行侧 ShouldTrimHead 用同一判据：Fixed 或已超软容量即刻排到期。
                    // 否则 Burst/Gradual 池的超额修剪只能等空闲期满才醒，那条超额分支基本走不到。
                    due = _rule.Policy == EPoolPolicy.Fixed || _totalCount > _rule.SoftCapacity
                        ? now
                        : _storage.GetSlotRef(_inactiveHead).LastReleaseTime + _rule.IdleSeconds;
                }
                else if (!_prefabSource.IsExternal && _prefabSource.IsReady && _totalCount == 0 && _rule.UnloadPrefab)
                {
                    due = _rule.Policy == EPoolPolicy.Burst ? now + _rule.IdleSeconds : now;
                }
            }

            // 兜底清扫排期：仍有实例但无自发到期维护（Sticky 池 / 全活跃池）时按周期扫描
            // 外部销毁的僵尸槽位——保证回收有上界并触发告警，不再依赖 Flush / 低内存。
            if (due >= float.MaxValue && _totalCount > 0)
            {
                due = now + ZOMBIE_SWEEP_SECONDS;
            }

            // 故障退避：连续失败线性放大重排间隔，钳在上限内。
            // 只在已排到事时生效——due 仍是 MaxValue 说明本轮无事可做，不必为此造一个周期性唤醒。
            if (_maintenanceFailureCount > 0 && due < float.MaxValue)
            {
                float backoff = Mathf.Min(MAINTENANCE_FAULT_BACKOFF_SECONDS * _maintenanceFailureCount,
                    MAINTENANCE_FAULT_BACKOFF_MAX_SECONDS);
                due = Mathf.Max(due, now + backoff);
            }

            ScheduleMaintenance(due);
        }

        private void ScheduleMaintenance(float dueTime)
        {
            _nextMaintenanceAt = dueTime;
            _scheduler.Schedule(this, dueTime);
        }

        #endregion

        #region 私有方法 — Poolable 回调 [PRIVATE POOLABLE CALLBACKS]

        /// <summary>
        /// 缓存实例上的 <see cref="IObjectPoolable"/> 组件列表。
        /// </summary>
        /// <remarks>
        /// 使用预分配的 buffer，避免 GC 分配。
        /// </remarks>
        private void CachePoolables(ref Slot slot)
        {
            _poolableBuffer.Clear();
            slot.Instance.GetComponentsInChildren(true, _poolableBuffer);
            slot.PoolableCount = _poolableBuffer.Count;
            if (slot.PoolableCount == 0)
            {
                slot.Poolables = null;
                return;
            }

            slot.Poolables = SlotArrayPool<IObjectPoolable>.Rent(slot.PoolableCount);
            for (int i = 0; i < slot.PoolableCount; i++)
            {
                slot.Poolables[i] = _poolableBuffer[i];
            }
        }

        private static void InvokeOnSpawn(ref Slot slot, in ObjectPoolSpawnContext context)
        {
            for (int i = 0; i < slot.PoolableCount; i++)
            {
                slot.Poolables[i].OnSpawn(in context);
            }
        }

        private static void InvokeOnDespawn(ref Slot slot)
        {
            for (int i = 0; i < slot.PoolableCount; i++)
            {
                slot.Poolables[i].OnDespawn();
            }
        }

        private static void InvokeOnPooledDestroy(ref Slot slot)
        {
            for (int i = 0; i < slot.PoolableCount; i++)
            {
                try
                {
                    slot.Poolables[i].OnPooledDestroy();
                }
                catch (Exception exception)
                {
                    // 隔离粒度必须是"逐个池件"：调用点那一圈 try/catch 会让第一个池件抛出后，
                    // 同实例上其余池件永远收不到 OnPooledDestroy，它们各自持有的资源/租约就地泄漏。
                    LogUtility.Fatal(exception);
                }
            }
        }

        #endregion

        #region 私有方法 — 侵入式链表 [PRIVATE LINKED LIST]

        private void AddToInactiveTail(int slotIndex)
        {
            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            slot.PrevInactive = _inactiveTail;
            slot.NextInactive = -1;
            if (_inactiveTail >= 0)
            {
                _storage.GetSlotRef(_inactiveTail).NextInactive = slotIndex;
            }
            else
            {
                _inactiveHead = slotIndex;
            }

            _inactiveTail = slotIndex;
            _inactiveCount++;
        }

        private void RemoveFromInactive(int slotIndex)
        {
            ref Slot slot = ref _storage.GetSlotRef(slotIndex);
            if (slot.State != SlotState.Inactive)
            {
                return;
            }

            int prev = slot.PrevInactive;
            int next = slot.NextInactive;
            if (prev >= 0)
            {
                _storage.GetSlotRef(prev).NextInactive = next;
            }
            else
            {
                _inactiveHead = next;
            }

            if (next >= 0)
            {
                _storage.GetSlotRef(next).PrevInactive = prev;
            }
            else
            {
                _inactiveTail = prev;
            }

            slot.PrevInactive = -1;
            slot.NextInactive = -1;
            _inactiveCount = Mathf.Max(0, _inactiveCount - 1);
        }

        #endregion

        #region 私有方法 — 快照填充 [PRIVATE SNAPSHOT FILL]

        private void FillInstances(ObjectPoolSnapshot snapshot, float now)
        {
            snapshot.ClearInstances();
            int slotCount = _storage.SlotCount;
            for (int i = 0; i < slotCount; i++)
            {
                ref Slot slot = ref _storage.GetSlotRef(i);
                if (slot.State == SlotState.Free && slot.Instance == null)
                {
                    continue;
                }

                ObjectPoolInstanceSnapshot instanceSnapshot = MemoryPool.Acquire<ObjectPoolInstanceSnapshot>();
                instanceSnapshot.instanceName = slot.Instance == null ? "<destroyed>" : slot.Instance.name;
                instanceSnapshot.isActive = slot.State == SlotState.Active;
                instanceSnapshot.idleDuration = slot.State == SlotState.Active ? 0f : Mathf.Max(0f, now - slot.LastReleaseTime);
                instanceSnapshot.lifeDuration = Mathf.Max(0f, now - slot.SpawnTime);
                instanceSnapshot.gameObject = slot.Instance;
                snapshot.instances.Add(instanceSnapshot);
            }

            snapshot.instances.Sort(s_InstanceComparer);
        }

        private static int CompareInstanceSnapshot(ObjectPoolInstanceSnapshot left, ObjectPoolInstanceSnapshot right)
        {
            if (ReferenceEquals(left, right))
            {
                return 0;
            }

            if (left == null)
            {
                return 1;
            }

            if (right == null)
            {
                return -1;
            }

            int state = right.isActive.CompareTo(left.isActive);
            return state != 0 ? state : string.CompareOrdinal(left.instanceName, right.instanceName);
        }

        #endregion

        #region 私有方法 — Slot 管理 [PRIVATE SLOT MANAGEMENT]

        private void ClearSlot(ref Slot slot)
        {
            if (slot.Poolables != null)
            {
                SlotArrayPool<IObjectPoolable>.Return(slot.Poolables, true);
            }

            slot = default;
            slot.PrevInactive = -1;
            slot.NextInactive = -1;
            slot.State = SlotState.Free;
        }

        private void ReturnStorage()
        {
            int slotCount = _storage.SlotCount;
            for (int i = 0; i < slotCount; i++)
            {
                if (_storage.GetSlotRef(i).Poolables != null)
                {
                    SlotArrayPool<IObjectPoolable>.Return(_storage.GetSlotRef(i).Poolables, true);
                }
            }

            _storage.ReturnStorage();
        }

        #endregion
    }
}
