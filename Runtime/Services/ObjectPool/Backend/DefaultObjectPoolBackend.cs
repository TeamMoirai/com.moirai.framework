using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Asset;
using Moirai.Atropos.Debugger;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.ObjectPool
{
    /// <summary>
    /// 基于 Unity 原生 Instantiate/Destroy 的默认 GameObject 池处理器。
    /// </summary>
    /// <remarks>
    /// <see cref="IObjectPoolService"/> 的内置实现：分页槽位存储 + 代系句柄校验 + 共享最小堆维护调度，PoolCatalog 数据驱动配置；
    /// 经 <see cref="ObjectPoolServiceSettings"/> 序列化配置。
    /// </remarks>
    [Serializable]
    [UnityEngine.Scripting.Preserve]
    [ServiceDependency(typeof(IAssetService))]
    [ProviderDisplay(title: "默认 GameObject 池", description: "分页槽位 + 代系句柄校验 + 最小堆维护调度，PoolCatalog 数据驱动")]
    [MovedFrom(true, "Moirai.Atropos.ObjectPool", "Moirai.Atropos", "DefaultObjectPoolHandler")]
    internal sealed class DefaultObjectPoolBackend : ServiceBase, IServiceTickable, IObjectPoolService, IObjectPoolInternals, IServiceDebuggerPanels
    {
        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.OBJECT_POOL;
        #region 常量 [CONSTANTS]

        private const int INITIAL_POOL_CAPACITY = 8;

        // 归一化备忘表上界：超限即整表清空（不维护 LRU）——地址集合天然很小，
        // 真撞上动态拼接的路径洪流时，宁可重来也不无界留住字符串。
        private const int NORMALIZED_LOCATION_CACHE_LIMIT = 256;
        private const int INITIAL_GROUP_ROOT_CAPACITY = 4;

        #endregion

        #region 字段 [FIELDS]

        [Tooltip("池配置。为空时使用空配置（所有地址都会警告未注册）。")]
        [SerializeField] private List<PoolEntry> m_PoolConfig = new List<PoolEntry>()
        {
            new PoolEntry()
            {
                entryName = "默认规则",
                group = PoolEntry.DEFAULT_GROUP,
                pattern = "Assets/AssetRaw/**",
                policy = EPoolPolicy.Burst,
                priority = -999,
            }
        };

        // struct 哈希表/调度器必须存于可变字段（方法直接改写字段状态），禁止 readonly。
        [NonSerialized] private PoolMaintenanceScheduler _scheduler;
        [NonSerialized] private readonly IPrefabLoader _loader = new ResourcePrefabLoader();
        [NonSerialized] private readonly List<ObjectPoolSnapshot> _debugSnapshots = new List<ObjectPoolSnapshot>(16);
        // 取池热路径的归一化结果备忘：只登记"确实改写过"的地址（扩展名剥离必然产生一次 Substring），
        // 原样返回的输入本就零分配，不入表以免白白留住字符串。主线程访问，与相邻哈希表同一约定。
        [NonSerialized] private Dictionary<string, string> _normalizedLocations;
        [NonSerialized] private StringOpenHashMap _unregisteredWarned;
        [NonSerialized] private StringOpenHashMap _unhandledDespawnWarned;
        [NonSerialized] private StringOpenHashMap _groupRootMap;
        [NonSerialized] private StringOpenHashMap _poolByLocation;
        // struct 哈希表必须存于可变字段；Prefab 源热路径零字符串分配查找。
        [NonSerialized] private ReferenceOpenHashMap _poolByPrefab;
        [NonSerialized] private RuntimeObjectPool[] _pools;
        [NonSerialized] private int _poolCount;
        [NonSerialized] private PoolCompiledCatalog _catalog;
        [NonSerialized] private Transform _containerRoot;
        [NonSerialized] private Transform[] _groupRoots;
        [NonSerialized] private int _groupRootCount;
        [NonSerialized] private PooledInstanceRegistry _registry;

        private static readonly Comparison<ObjectPoolSnapshot> s_SnapshotComparer = CompareSnapshot;

        #endregion

        #region 调试面板 [DEBUGGER PANELS]

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.RegisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.RegisterDebuggerWindow("Profiler/GameObject Pool", new ObjectPoolServiceDebuggerWindow());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.UnregisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.UnregisterDebuggerWindow("Profiler/GameObject Pool");
        }

        #endregion

        #region 生命周期 [LIFECYCLE]

        /// <summary>
        /// 处理器初始化（幂等：无条件重建全部运行时状态并加载目录配置）。由容器在拓扑位驱动；
        /// 容器编排（调试面板注册）以 Context 就位为闸随行。
        /// </summary>
        protected override void OnInit()
        {
            _scheduler = new PoolMaintenanceScheduler();
            _pools = new RuntimeObjectPool[INITIAL_POOL_CAPACITY];
            _poolCount = 0;
            _catalog = PoolCompiledCatalog.Empty();
            _groupRoots = new Transform[INITIAL_GROUP_ROOT_CAPACITY];
            _groupRootCount = 0;
            _unregisteredWarned = new StringOpenHashMap(8);
            _unhandledDespawnWarned = new StringOpenHashMap(8);
            _groupRootMap = new StringOpenHashMap(8);
            _poolByLocation = new StringOpenHashMap(32);
            _poolByPrefab = new ReferenceOpenHashMap(16);
            _registry = new PooledInstanceRegistry(64);

            GameObject rootGo = new GameObject("[ObjectPool]");
            // EditMode 下 DontDestroyOnLoad 抛 InvalidOperationException——仅播放态常驻跨场景
            if (Application.isPlaying)
            {
                UnityEngine.Object.DontDestroyOnLoad(rootGo);
            }
            _containerRoot = rootGo.transform;

            Application.lowMemory += OnLowMemory;

            // 加载池配置（重建全部池）
            if (m_PoolConfig != null)
            {
                ClearAllPools();
                _catalog.Dispose();
                
                // 规范化所有条目
                for (int i = 0; i < m_PoolConfig.Count; i++)
                {
                    m_PoolConfig[i]?.Normalize();
                }
                // 构建编译后的目录
                _catalog = PoolCompiledCatalog.Build(m_PoolConfig);       
            }
        }

        /// <summary>
        /// 处理器关闭。由容器在关闭期驱动（注销/世界收口）：缓存失效与容器编排收尾随行。
        /// </summary>
        protected override void OnShutdown()
        {
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                ObjectPoolService.InvalidateHandler(this);
            }
            Application.lowMemory -= OnLowMemory;

            ClearAllPools();
            // _catalog/_registry 只在 OnInit 建，未初始化路径跳过
            _catalog?.Dispose();
            _catalog = null;
            _registry?.Dispose();
            _registry = null;

            if (_containerRoot != null)
            {
                PoolDestroyUtility.Destroy(_containerRoot.gameObject);
                _containerRoot = null;
            }

            _normalizedLocations?.Clear();
            _normalizedLocations = null;
            // 其余容器字段同上
            if (_scheduler != null)
            {
                _poolByLocation.Dispose();
                _poolByPrefab.Dispose();
                _unregisteredWarned.Dispose();
                _unhandledDespawnWarned.Dispose();
                _groupRootMap.Dispose();
            }
        }

        /// <summary>
        /// 每帧轮询——处理到期的维护操作。
        /// </summary>
        /// <param name="elapseSeconds">逻辑流逝时间。</param>
        /// <param name="realElapseSeconds">真实流逝时间。</param>
        public void Tick(float elapseSeconds, float realElapseSeconds)
        {
            // 未就绪静默降级（容器先入轮询列表后跑 OnInit；OnInit 失败的服务不得毒化整帧）
            if (_scheduler == null) return;

            // 帧边界补偿：归还时父级失活、无法在回调栈内迁移的实例，此刻过渡已结束，
            // 统一迁回池根。必须在任何可能触发用户回调的维护之前执行，确保层级干净。
            for (int i = 0; i < _poolCount; i++)
            {
                _pools[i]?.FlushPendingReparent();
            }

            _scheduler.ProcessDue(Time.time);
        }

        #endregion

        #region 获取 [SPAWN]

        /// <summary>
        /// 同步获取游戏对象。
        /// </summary>
        /// <param name="source">池化来源。</param>
        /// <param name="parent">父级 Transform。</param>
        /// <returns>游戏对象。</returns>
        public GameObject Spawn(ObjectPoolSource source, Transform parent)
        {
            RuntimeObjectPool pool = ResolveSourcePool(source);
            return pool == null ? null : pool.Spawn(parent);
        }

        /// <summary>
        /// 同步获取组件。
        /// </summary>
        /// <typeparam name="T">组件类型。</typeparam>
        /// <param name="source">池化来源。</param>
        /// <param name="parent">父级 Transform。</param>
        /// <returns>组件。</returns>
        public T Spawn<T>(ObjectPoolSource source, Transform parent) where T : Component
        {
            GameObject instance = Spawn(source, parent);
            if (instance == null)
            {
                return null;
            }

            T component = instance.GetComponent<T>();
            if (component == null)
            {
                // 实例已经算发出去了：不归还就变成一个谁也 Despawn 不到的活跃对象（调用方只拿到 null，
                // 连 GameObject 引用都没有），池的 _activeCount 也随之虚高。
                Despawn(instance);
            }

            return component;
        }

        /// <summary>
        /// 尝试同步获取游戏对象。
        /// </summary>
        /// <param name="source">池化来源。</param>
        /// <param name="parent">父级 Transform。</param>
        /// <param name="instance">获取的游戏对象。</param>
        /// <returns>是否成功。</returns>
        public bool TrySpawn(ObjectPoolSource source, Transform parent, out GameObject instance)
        {
            instance = Spawn(source, parent);
            return instance != null;
        }

        /// <summary>
        /// 异步获取游戏对象。
        /// </summary>
        /// <param name="source">池化来源。</param>
        /// <param name="parent">父级 Transform。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>游戏对象。</returns>
        public async UniTask<GameObject> SpawnAsync(ObjectPoolSource source, Transform parent, CancellationToken cancellationToken)
        {
            RuntimeObjectPool pool = ResolveSourcePool(source);
            return pool == null ? null : await pool.SpawnAsync(parent, cancellationToken);
        }

        /// <summary>
        /// 异步获取组件。
        /// </summary>
        /// <typeparam name="T">组件类型。</typeparam>
        /// <param name="source">池化来源。</param>
        /// <param name="parent">父级 Transform。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>组件。</returns>
        public async UniTask<T> SpawnAsync<T>(ObjectPoolSource source, Transform parent, CancellationToken cancellationToken) where T : Component
        {
            GameObject instance = await SpawnAsync(source, parent, cancellationToken);
            if (instance == null)
            {
                return default;
            }

            T component = instance.GetComponent<T>();
            if (component == null)
            {
                // 同同步路径：取不到组件也要把实例还池，否则它永久滞留在活跃计数里。
                Despawn(instance);
            }

            return component;
        }

        #endregion

        #region 预制体与预热 [PREFAB & WARMUP]

        /// <summary>
        /// 同步加载预制体。
        /// </summary>
        /// <param name="location">资源地址。</param>
        /// <returns>预制体。</returns>
        public GameObject LoadPrefab(string location)
        {
            RuntimeObjectPool pool = ResolvePool(location);
            return pool == null ? null : pool.LoadPrefab();
        }

        /// <summary>
        /// 异步加载预制体。
        /// </summary>
        /// <param name="location">资源地址。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>预制体。</returns>
        public async UniTask<GameObject> LoadPrefabAsync(string location, CancellationToken cancellationToken)
        {
            RuntimeObjectPool pool = ResolvePool(location);
            return pool == null ? null : await pool.LoadPrefabAsync(cancellationToken);
        }

        /// <summary>
        /// 异步预热指定来源的池。
        /// </summary>
        /// <param name="source">池化来源。</param>
        /// <param name="count">预热数量。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>异步任务。</returns>
        public async UniTask WarmupAsync(ObjectPoolSource source, int count, CancellationToken cancellationToken)
        {
            RuntimeObjectPool pool = ResolveSourcePool(source);
            if (pool != null)
            {
                await pool.WarmupAsync(count, cancellationToken);
            }
        }

        #endregion

        #region 回收与刷新 [DESPAWN & FLUSH]

        /// <summary>
        /// 回收游戏对象。仅外来（未注册）对象才会 Destroy；已注册但非 Active 的重复 Despawn 为安全 no-op。
        /// </summary>
        /// <param name="instance">游戏对象。</param>
        public void Despawn(GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            if (TryResolveInstance(instance, out RuntimeObjectPool pool, out int slotIndex))
            {
                switch (pool.ReleaseByInstance(slotIndex, instance))
                {
                    case EPoolReleaseResult.Released:
                        return;
                    case EPoolReleaseResult.NotActive:
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        LogUtility.Warning("[ObjectPool] Despawn ignored: instance is not active (duplicate Despawn?): {0}", instance.name);
#endif
                        return;
                    default:
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        LogUtility.Warning("[ObjectPool] Despawn ignored: instance does not own the resolved slot: {0}", instance.name);
#endif
                        return;
                }
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            WarnUnhandledDespawn(instance);
#endif
            PoolDestroyUtility.Destroy(instance);
        }

        /// <summary>
        /// 通过租约回收游戏对象。
        /// </summary>
        /// <param name="pooled">池化租约。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Despawn(PooledGameObject pooled)
        {
            pooled?.Dispose();
        }

        /// <summary>
        /// 尝试解析实例身份。
        /// </summary>
        public bool TryResolveInstance(GameObject instance, out RuntimeObjectPool pool, out int slotIndex)
        {
            pool = null;
            slotIndex = -1;
            return _registry != null && _registry.TryResolve(instance, out pool, out slotIndex);
        }

        /// <summary>
        /// 刷新指定来源的池。
        /// </summary>
        /// <param name="source">池化来源。</param>
        public void Flush(ObjectPoolSource source)
        {
            if (!source.IsValid)
            {
                return;
            }

            RuntimeObjectPool pool = source.IsPrefab
                ? FindPrefabPool(source.Prefab)
                : FindPool(source.Location);
            pool?.Flush();
        }

        /// <summary>
        /// 刷新指定分组的所有池。
        /// </summary>
        /// <param name="group">分组名称。</param>
        public void FlushGroup(string group)
        {
            string groupName = string.IsNullOrWhiteSpace(group) ? PoolEntry.DEFAULT_GROUP : group.Trim();
            for (int i = 0; i < _poolCount; i++)
            {
                RuntimeObjectPool pool = _pools[i];
                if (pool != null && string.Equals(pool.Group, groupName, StringComparison.Ordinal))
                {
                    pool.Flush();
                }
            }
        }

        /// <summary>
        /// 刷新所有池。
        /// </summary>
        public void FlushAll()
        {
            for (int i = 0; i < _poolCount; i++)
            {
                _pools[i]?.Flush();
            }
        }

        #endregion
        
        #region 调试接口 [DEBUG INTERFACE]

        /// <summary>
        /// 获取调试摘要。
        /// </summary>
        public ObjectPoolSummarySnapshot GetDebugSummary()
        {
            int loadedPrefabCount = 0;
            int totalInstanceCount = 0;
            int activeInstanceCount = 0;
            int inactiveInstanceCount = 0;
            for (int i = 0; i < _poolCount; i++)
            {
                RuntimeObjectPool pool = _pools[i];
                if (pool == null)
                {
                    continue;
                }

                if (pool.IsPrefabLoaded)
                {
                    loadedPrefabCount++;
                }

                totalInstanceCount += pool.TotalCount;
                activeInstanceCount += pool.ActiveCount;
                inactiveInstanceCount += pool.InactiveCount;
            }

            return new ObjectPoolSummarySnapshot(
                true,
                _poolCount,
                loadedPrefabCount,
                totalInstanceCount,
                activeInstanceCount,
                inactiveInstanceCount,
                _scheduler.Count);
        }

        /// <summary>
        /// 获取调试快照。
        /// </summary>
        public int GetDebugSnapshots(ObjectPoolSnapshot[] snapshots)
        {
            if (snapshots == null || snapshots.Length == 0)
            {
                ReleaseDebugSnapshots();
                return 0;
            }

            ReleaseDebugSnapshots();
            for (int i = 0; i < _poolCount; i++)
            {
                RuntimeObjectPool pool = _pools[i];
                if (pool != null)
                {
                    _debugSnapshots.Add(pool.CreateSnapshot(false));
                }
            }

            _debugSnapshots.Sort(s_SnapshotComparer);
            int copyCount = Mathf.Min(snapshots.Length, _debugSnapshots.Count);
            for (int i = 0; i < copyCount; i++)
            {
                snapshots[i] = _debugSnapshots[i];
            }

            return copyCount;
        }

        /// <summary>
        /// 填充实例级调试快照。
        /// </summary>
        public void FillDebugInstances(ObjectPoolSnapshot snapshot)
        {
            if (snapshot == null || string.IsNullOrEmpty(snapshot.location))
            {
                return;
            }

            FindPool(snapshot.location)?.FillInstances(snapshot);
        }

        #endregion

        #region 私有方法 — 池解析 [PRIVATE POOL RESOLUTION]

        private RuntimeObjectPool ResolveSourcePool(ObjectPoolSource source)
        {
            if (!source.IsValid)
            {
                return null;
            }

            if (source.IsPrefab)
            {
                return ResolveOrCreatePrefabPool(source.Prefab, source.Group);
            }

            if (!string.IsNullOrEmpty(source.Group))
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                LogUtility.Warning("[ObjectPool] Group on location source is ignored; catalog rule decides group: {0}", source.Location);
#endif
            }

            return ResolvePool(source.Location);
        }

        /// <summary>
        /// 取池地址的归一化：先按原样命中池表（与 <see cref="FindPool"/> 同一快路），未命中再走带备忘的归一化。
        /// </summary>
        /// <remarks>
        /// 已注册成原样键的池因此完全不碰字符串改写。
        /// </remarks>
        internal string NormalizeLocationCached(string location)
        {
            if (location == null)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(location) && _poolByLocation.ContainsKey(location))
            {
                return location;
            }

            if (_normalizedLocations != null && _normalizedLocations.TryGetValue(location, out string cached))
            {
                return cached;
            }

            string normalized = PoolEntry.NormalizeLocation(location);
            if (!ReferenceEquals(normalized, location))
            {
                _normalizedLocations ??= new Dictionary<string, string>(64);
                if (_normalizedLocations.Count >= NORMALIZED_LOCATION_CACHE_LIMIT)
                {
                    _normalizedLocations.Clear();
                }

                _normalizedLocations[location] = normalized;
            }

            return normalized;
        }

        private RuntimeObjectPool ResolvePool(string location)
        {
            string normalized = NormalizeLocationCached(location);
            if (string.IsNullOrEmpty(normalized))
            {
                return null;
            }

            if (_poolByLocation.TryGetValue(normalized, out int poolIndex))
            {
                return _pools[poolIndex];
            }

            int ruleIndex = _catalog.Resolve(normalized);
            if (ruleIndex < 0)
            {
                WarnUnregistered(normalized);
                return GetOrCreatePoolWithRule(DefaultPoolRules.CreateLocationRule(normalized), normalized);
            }

            return GetOrCreatePool(ruleIndex, normalized);
        }

        private RuntimeObjectPool ResolveOrCreatePrefabPool(GameObject prefab, string group = null)
        {
            if (prefab == null)
            {
                return null;
            }

            if (_poolByPrefab.TryGetValue(prefab, out int poolIndex))
            {
                return _pools[poolIndex];
            }

            string location = DefaultPoolRules.GetPrefabPoolLocation(prefab);
            if (_poolByLocation.TryGetValue(location, out int existing))
            {
                _poolByPrefab.AddOrUpdate(prefab, existing);
                return _pools[existing];
            }

            // 目录优先：PoolConfig 可用 "Prefab:" 前缀模式（需含通配，如 Prefab:Bullet* ——合成键
            // 带 instanceID，字面量无法预知）为外部预制体定制容量/分组/策略；未命中回落默认规则。
            int catalogRuleIndex = _catalog.Resolve(location);
            if (catalogRuleIndex >= 0)
            {
                ref readonly PoolCompiledRule catalogRule = ref _catalog.GetRule(catalogRuleIndex);
                return GetOrCreateExternalPrefabPool(in catalogRule, location, prefab);
            }

            PoolCompiledRule rule = DefaultPoolRules.CreateExternalRule(location, group);
            return GetOrCreateExternalPrefabPool(in rule, location, prefab);
        }

        private RuntimeObjectPool FindPool(string location)
        {
            // raw 优先：合成 Prefab 键可含 '.'，规范化会剥扩展名导致查找失败。
            if (!string.IsNullOrEmpty(location) && _poolByLocation.TryGetValue(location, out int rawIndex))
            {
                return _pools[rawIndex];
            }

            string normalized = NormalizeLocationCached(location);
            return !string.IsNullOrEmpty(normalized) && _poolByLocation.TryGetValue(normalized, out int poolIndex)
                ? _pools[poolIndex]
                : null;
        }

        private RuntimeObjectPool FindPrefabPool(GameObject prefab)
        {
            if (prefab != null && _poolByPrefab.TryGetValue(prefab, out int poolIndex))
            {
                return _pools[poolIndex];
            }

            return prefab == null ? null : FindPool(DefaultPoolRules.GetPrefabPoolLocation(prefab));
        }

        private RuntimeObjectPool GetOrCreatePool(int ruleIndex, string location)
        {
            if (_poolByLocation.TryGetValue(location, out int existing))
            {
                return _pools[existing];
            }

            ref readonly PoolCompiledRule rule = ref _catalog.GetRule(ruleIndex);
            return GetOrCreatePoolWithRule(rule, location);
        }

        private RuntimeObjectPool GetOrCreatePoolWithRule(in PoolCompiledRule rule, string location)
        {
            if (_poolByLocation.TryGetValue(location, out int existing))
            {
                return _pools[existing];
            }

            EnsurePoolCapacity(_poolCount + 1);
            RuntimeObjectPool pool = MemoryPool.Acquire<RuntimeObjectPool>();
            pool.Initialize(_scheduler, rule, location, _loader, GetOrCreateGroupRoot(rule.Group), _registry);
            RegisterPool(pool, location);
            return pool;
        }

        private RuntimeObjectPool GetOrCreateExternalPrefabPool(in PoolCompiledRule rule, string location, GameObject prefab)
        {
            if (_poolByLocation.TryGetValue(location, out int existing))
            {
                _poolByPrefab.AddOrUpdate(prefab, existing);
                return _pools[existing];
            }

            EnsurePoolCapacity(_poolCount + 1);
            RuntimeObjectPool pool = MemoryPool.Acquire<RuntimeObjectPool>();
            pool.InitializeWithPrefab(_scheduler, rule, location, prefab, GetOrCreateGroupRoot(rule.Group), _registry);
            RegisterPool(pool, location);
            _poolByPrefab.AddOrUpdate(prefab, _poolCount - 1);
            return pool;
        }

        private void RegisterPool(RuntimeObjectPool pool, string location)
        {
            _pools[_poolCount] = pool;
            _poolByLocation.AddOrUpdate(location, _poolCount);
            _poolCount++;
        }

        private Transform GetOrCreateGroupRoot(string group)
        {
            string groupName = string.IsNullOrWhiteSpace(group) ? PoolEntry.DEFAULT_GROUP : group.Trim();
            if (_groupRootMap.TryGetValue(groupName, out int groupIndex))
            {
                Transform existing = _groupRoots[groupIndex];
                if (existing != null)
                {
                    return existing;
                }
            }

            if (_groupRootCount >= _groupRoots.Length)
            {
                Array.Resize(ref _groupRoots, _groupRoots.Length << 1);
            }

            GameObject rootObject = new GameObject(StringUtility.Concat("[", groupName, "]"));
            Transform root = rootObject.transform;
            root.SetParent(_containerRoot, false);
            int newIndex = _groupRootCount++;
            _groupRoots[newIndex] = root;
            _groupRootMap.AddOrUpdate(groupName, newIndex);
            return root;
        }

        #endregion

        #region 私有方法 — 清理 [PRIVATE CLEANUP]

        private void ClearAllPools()
        {
            // 未初始化时容器字段全是 null，语义等价「池从未建」
            if (_scheduler == null)
            {
                return;
            }

            for (int i = 0; i < _poolCount; i++)
            {
                RuntimeObjectPool pool = _pools[i];
                if (pool == null)
                {
                    continue;
                }

                pool.Shutdown();
                MemoryPool.Release(pool);
                _pools[i] = null;
            }

            _poolCount = 0;
            _scheduler.Clear();
            _poolByLocation.Clear();
            _poolByPrefab.Clear();
            _unregisteredWarned.Clear();
            ClearGroupRoots();
            ReleaseDebugSnapshots();
        }

        private void ClearGroupRoots()
        {
            for (int i = 0; i < _groupRootCount; i++)
            {
                Transform root = _groupRoots[i];
                if (root != null)
                {
                    PoolDestroyUtility.Destroy(root.gameObject);
                    _groupRoots[i] = null;
                }
            }

            _groupRootCount = 0;
            _groupRootMap.Clear();
        }

        #endregion

        #region 私有方法 — 警告 [PRIVATE WARNINGS]

        private void WarnUnregistered(string location)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_unregisteredWarned.TryGetValue(location, out _))
            {
                return;
            }

            _unregisteredWarned.AddOrUpdate(location, 1);
            LogUtility.Warning("[ObjectPool] Location is not in PoolConfig, using default rule: {0}", location);
#endif
        }

        private void WarnUnhandledDespawn(GameObject instance)
        {
            string name = instance == null ? "<null>" : instance.name;
            if (_unhandledDespawnWarned.TryGetValue(name, out _))
            {
                return;
            }

            _unhandledDespawnWarned.AddOrUpdate(name, 1);
            LogUtility.Warning("[ObjectPool] Despawn target is not a registered pooled instance (foreign or already destroyed) and will be destroyed: {0}", name);
        }

        #endregion

        #region 私有方法 — 低内存 [PRIVATE LOW MEMORY]

        private void OnLowMemory()
        {
            float now = Time.time;
            for (int i = 0; i < _poolCount; i++)
            {
                try
                {
                    _pools[i]?.ExecuteMaintenance(now, true);
                }
                catch (Exception exception)
                {
                    // 有意隔离：池 A 的低内存维护抛出不该让 B..Z 全部躲过收缩。
                    LogUtility.Fatal(exception);
                }
            }
        }

        #endregion

        #region 私有方法 — 工具 [PRIVATE UTILITIES]

        private void EnsurePoolCapacity(int required)
        {
            if (_pools.Length >= required)
            {
                return;
            }

            Array.Resize(ref _pools, Mathf.Max(required, _pools.Length << 1));
        }

        private void ReleaseDebugSnapshots()
        {
            for (int i = 0; i < _debugSnapshots.Count; i++)
            {
                MemoryPool.Release(_debugSnapshots[i]);
            }

            _debugSnapshots.Clear();
        }

        private static int CompareSnapshot(ObjectPoolSnapshot left, ObjectPoolSnapshot right)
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

            int groupCompare = string.CompareOrdinal(left.group, right.group);
            return groupCompare != 0 ? groupCompare : string.CompareOrdinal(left.location, right.location);
        }

        #endregion
    }
}
