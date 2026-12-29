using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.ObjectPool;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using UObject = UnityEngine.Object;
using Mp = Moirai.Atropos.MemoryPool;
using static Moirai.Atropos.LogSink;

namespace Service.ObjectPool
{
    /// <summary>
    /// GameObject 池回归测试：注入 fake <c>IPrefabLoader</c> 直测 <c>RuntimeObjectPool</c> 的 Spawn/Despawn 往返、句柄代系校验、容量约束、 <br />
    /// Flush 裁剪与策略规划器。
    /// </summary>
    /// <remarks>故障注入路径的日志数量不可枚举，消噪窗口经 <c>UtfLogExpect.ScopedIgnore()</c> 打开；框架故障的身份日志经 <br />
    /// <see cref="LogUtility.onMessageLogged"/> 捕获断内容。</remarks>
    public sealed class ObjectPoolTests
    {
        #region 测试桩 [TEST FAKE]

        private sealed class FakePrefabLoader : IPrefabLoader
        {
            public GameObject Prefab;
            public int LoadCount;
            public int UnloadCount;
            public System.Exception UnloadException;

            public FakePrefabLoader()
            {
                Prefab = new GameObject("FakePrefab");
            }

            public GameObject LoadPrefab(string location)
            {
                LoadCount++;
                return Prefab;
            }

            public UniTask<GameObject> LoadPrefabAsync(string location, CancellationToken cancellationToken = default)
            {
                LoadCount++;
                return UniTask.FromResult(Prefab);
            }

            public void UnloadPrefab(GameObject prefab)
            {
                UnloadCount++;
                if (UnloadException != null)
                {
                    throw UnloadException;
                }
            }
        }

        /// <summary>
        /// 可故障池件：抛出开关按实例逐个设置，不用静态位以免跨用例、跨并行域串味。
        /// </summary>
        private sealed class FaultyPoolable : MonoBehaviour, IObjectPoolable
        {
            public int SpawnCount;
            public int DespawnCount;
            public int PooledDestroyCount;
            public bool ThrowOnDespawn;
            public bool ThrowOnPooledDestroy;
            public System.Action OnDespawned;

            /// <summary>OnSpawn 重入注入点：由用例 try/finally 内设置并清零—— 实例组件的非序列化委托字段不随 Instantiate 复制，只能走类型级注入。</summary>
            public static System.Action<GameObject> OnSpawnedHook;

            public void OnSpawn(in ObjectPoolSpawnContext context)
            {
                SpawnCount++;
                OnSpawnedHook?.Invoke(gameObject);
            }

            public void OnDespawn()
            {
                DespawnCount++;
                OnDespawned?.Invoke();
                if (ThrowOnDespawn)
                {
                    throw new System.InvalidOperationException("OnDespawn boom");
                }
            }

            public void OnPooledDestroy()
            {
                PooledDestroyCount++;
                if (ThrowOnPooledDestroy)
                {
                    throw new System.InvalidOperationException("OnPooledDestroy boom");
                }
            }
        }

        #endregion

        #region 基础设施 [INFRASTRUCTURE]

        private PoolMaintenanceScheduler _scheduler;
        private FakePrefabLoader _loader;
        private Transform _root;
        private RuntimeObjectPool _pool;
        private PoolCompiledRule _lastRule;
        private PooledInstanceRegistry _registry;
        private List<(ELogLevel Level, string Message)> _logs;
        private Action<ELogLevel, string, Exception> _logCallback;

        [SetUp]
        public void SetUp()
        {
            _scheduler = new PoolMaintenanceScheduler();
            _loader = new FakePrefabLoader();
            _root = new GameObject("PoolRoot").transform;
            _registry = new PooledInstanceRegistry(16);

            _logs = new List<(ELogLevel, string)>();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;

            if (_pool != null)
            {
                _pool.Shutdown();
                _pool = null;
            }

            _registry?.Dispose();
            _registry = null;

            if (_root != null)
            {
                UObject.DestroyImmediate(_root.gameObject);
                _root = null;
            }

            if (_loader != null && _loader.Prefab != null)
            {
                UObject.DestroyImmediate(_loader.Prefab);
                _loader = null;
            }
        }

        private RuntimeObjectPool CreatePool(
            EPoolPolicy policy = EPoolPolicy.Burst,
            int minIdle = 0,
            int softCapacity = 4,
            int hardCapacity = 8,
            float idleSeconds = 15f,
            bool unloadPrefab = true)
        {
            PoolCompiledRule rule = new PoolCompiledRule(
                0, "TestEntry", PoolEntry.DEFAULT_GROUP, "Assets/Test/Fake",
                policy, minIdle, softCapacity, hardCapacity, idleSeconds, unloadPrefab, 0,
                PoolGlobMatcher.Compile("Assets/Test/Fake"));
            _lastRule = rule;
            _pool = new RuntimeObjectPool();
            _pool.Initialize(_scheduler, rule, "Assets/Test/Fake", _loader, _root, _registry);
            return _pool;
        }

        private GameObject SpawnOne(RuntimeObjectPool pool)
        {
            GameObject prefab = pool.LoadPrefab();
            Assert.NotNull(prefab);
            return pool.Spawn(null);
        }

        private void DespawnOne(RuntimeObjectPool pool, GameObject instance)
        {
            Assert.IsTrue(_registry.TryResolve(instance, out RuntimeObjectPool owner, out int slotIndex));
            Assert.AreSame(pool, owner);
            Assert.AreEqual(EPoolReleaseResult.Released, pool.ReleaseByInstance(slotIndex, instance));
        }

        #endregion

        #region Spawn / Despawn 往返 [SPAWN ROUND TRIP]

        [Test]
        public void Spawn_CreatesInstanceAndRegisters()
        {
            RuntimeObjectPool pool = CreatePool();

            GameObject instance = SpawnOne(pool);

            Assert.NotNull(instance);
            Assert.IsTrue(_registry.TryResolve(instance, out _, out _));
            Assert.AreEqual(1, pool.TotalCount);
            Assert.AreEqual(1, pool.ActiveCount);
            Assert.AreEqual(0, pool.InactiveCount);
        }

        #endregion

        #region 回调重入守卫 [REENTRANCY GUARD]

        [Test]
        public void Spawn_ReentrantDespawnInOnSpawn_IsRejected_InstanceStaysActive()
        {
            RuntimeObjectPool pool = CreatePool();
            _loader.Prefab.AddComponent<FaultyPoolable>();
            EPoolReleaseResult inner = EPoolReleaseResult.Released;
            try
            {
                FaultyPoolable.OnSpawnedHook = spawned =>
                {
                    if (_registry.TryResolve(spawned, out _, out int slotIndex))
                    {
                        inner = pool.ReleaseByInstance(slotIndex, spawned);
                    }
                };

                GameObject instance = SpawnOne(pool);

                Assert.AreEqual(EPoolReleaseResult.NotActive, inner, "OnSpawn 回调窗口内的重入回收必须被拒绝");
                Assert.IsTrue(instance.activeSelf, "重入被拒后实例必须保持激活");
                Assert.AreEqual(1, pool.ActiveCount);
                Assert.AreEqual(0, pool.InactiveCount);

                DespawnOne(pool, instance);
                Assert.AreEqual(1, pool.InactiveCount);

                GameObject reused = SpawnOne(pool);
                Assert.AreSame(instance, reused, "链未损坏：正常回收后复用应取回同一实例");
            }
            finally
            {
                FaultyPoolable.OnSpawnedHook = null;
            }
        }

        #endregion

        #region 容量约束 [CAPACITY]

        [Test]
        public void Spawn_BeyondHardCapacity_ReturnsNull()
        {
            RuntimeObjectPool pool = CreatePool(hardCapacity: 3);

            GameObject a = SpawnOne(pool);
            GameObject b = SpawnOne(pool);
            GameObject c = SpawnOne(pool);
            GameObject d = pool.Spawn(null);

            Assert.NotNull(a);
            Assert.NotNull(b);
            Assert.NotNull(c);
            Assert.IsNull(d);
            Assert.AreEqual(3, pool.TotalCount);
        }

        #endregion

        #region 维护与裁剪 [MAINTENANCE & TRIM]

        [Test]
        public void ExecuteMaintenance_LowMemory_TrimsToMinIdle()
        {
            RuntimeObjectPool pool = CreatePool(policy: EPoolPolicy.Burst, minIdle: 1, softCapacity: 8, hardCapacity: 16);
            GameObject a = SpawnOne(pool);
            GameObject b = SpawnOne(pool);
            DespawnOne(pool, a);
            DespawnOne(pool, b);

            pool.ExecuteMaintenance(Time.time, true);

            Assert.AreEqual(1, pool.TotalCount, "low memory trims to minIdle");
            Assert.AreEqual(1, pool.InactiveCount);
            Assert.AreEqual(0, _loader.UnloadCount, "totalCount > 0 keeps prefab loaded");
        }

        [Test]
        public void Flush_EmptyPool_UnloadsPrefab()
        {
            RuntimeObjectPool pool = CreatePool(unloadPrefab: true);
            GameObject a = SpawnOne(pool);
            DespawnOne(pool, a);

            pool.Flush();

            Assert.AreEqual(0, pool.TotalCount);
            Assert.AreEqual(1, _loader.UnloadCount);
            Assert.IsFalse(pool.IsPrefabLoaded);
        }

        #endregion

        #region 快照 [SNAPSHOT]

        [Test]
        public void CreateSnapshot_ReportsPoolStatistics()
        {
            RuntimeObjectPool pool = CreatePool();
            GameObject a = SpawnOne(pool);
            GameObject b = SpawnOne(pool);
            DespawnOne(pool, a);

            ObjectPoolSnapshot snapshot = pool.CreateSnapshot(false);
            try
            {
                Assert.AreEqual("Assets/Test/Fake", snapshot.location);
                Assert.AreEqual(2, snapshot.totalCount);
                Assert.AreEqual(1, snapshot.activeCount);
                Assert.AreEqual(1, snapshot.inactiveCount);
                Assert.IsTrue(snapshot.prefabLoaded);
                Assert.AreEqual(2, snapshot.spawnCount);
                Assert.AreEqual(1, snapshot.despawnCount);
                Assert.AreEqual(0, snapshot.hitCount, "both spawns were misses (new instances)");
                Assert.AreEqual(2, snapshot.missCount);
                Assert.AreEqual(2, snapshot.expandCount);
                Assert.AreEqual(2, snapshot.peakActive);
            }
            finally
            {
                Mp.Release(snapshot);
            }
        }

        #endregion

        #region 外部 Prefab [EXTERNAL PREFAB]

        #endregion

        #region 租期代系与 Despawn 语义 [LEASE GENERATION & DESPAWN]

        [Test]
        public void Generation_Recycle_InvalidatesOldLease()
        {
            RuntimeObjectPool pool = CreatePool();
            GameObject first = SpawnOne(pool);
            Assert.IsTrue(_registry.TryResolve(first, out _, out int slotIndex));
            Assert.IsTrue(pool.TryBindLease(slotIndex, out uint gen1, out _, out _));

            Assert.AreEqual(EPoolReleaseResult.Released, pool.ReleaseByInstance(slotIndex, first));
            GameObject second = SpawnOne(pool);
            Assert.AreSame(first, second);
            Assert.IsTrue(_registry.TryResolve(second, out _, out int slot2));
            Assert.IsTrue(pool.TryBindLease(slot2, out uint gen2, out _, out _));
            Assert.AreNotEqual(gen1, gen2, "lease generation must bump on re-activate");
            Assert.IsFalse(pool.TryRelease(slotIndex, gen1), "stale lease must fail");
            Assert.IsTrue(pool.IsAlive(slot2, gen2));
        }

        [Test]
        public void Despawn_ForeignInstance_Destroys()
        {
            DefaultObjectPoolBackend handler = new DefaultObjectPoolBackend();
            try
            {
                ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();
                GameObject foreign = new GameObject("ForeignInstance");
                handler.Despawn(foreign);
                Assert.IsTrue(foreign == null, "foreign instance must be destroyed");
            }
            finally
            {
                ((Moirai.Atropos.IServiceLifecycle)handler).Destroy();
            }
        }

        #endregion

        #region 异常隔离与拆除收口 [FAULT ISOLATION]

        [Test]
        public void PooledDestroy_FirstPoolableThrows_SecondPoolableOnSameInstanceStillNotified()
        {
            _loader.Prefab.AddComponent<FaultyPoolable>();
            _loader.Prefab.AddComponent<FaultyPoolable>();
            RuntimeObjectPool pool = CreatePool();
            GameObject instance = SpawnOne(pool);
            DespawnOne(pool, instance);

            FaultyPoolable[] poolables = instance.GetComponents<FaultyPoolable>();
            Assert.AreEqual(2, poolables.Length, "前置条件：同一实例挂两个池件");
            poolables[0].ThrowOnPooledDestroy = true;

            using (UtfLogExpect.ScopedIgnore())
            {
                Assert.DoesNotThrow(() => pool.ExecuteMaintenance(Time.time, true));
                poolables[0].ThrowOnPooledDestroy = false;
            }

            Assert.AreEqual(1, poolables[0].PooledDestroyCount);
            // 回归：隔离粒度原本是"整圈回调"，第一个池件抛出就吃掉了同实例其余池件的 OnPooledDestroy，
            // 它们各自持有的资源/租约就此泄漏——隔离必须在逐个池件这一层。
            Assert.AreEqual(1, poolables[1].PooledDestroyCount, "同实例的其余池件必须照常收到 OnPooledDestroy");
        }

        [Test]
        public void ProcessDue_PoisonedMaintenance_PoolIsNotLostFromTheScheduler()
        {
            _loader.Prefab.AddComponent<FaultyPoolable>();
            // Fixed 策略的到期时间恒为 now，ProcessDue 必定把它弹出并回调。
            RuntimeObjectPool pool = CreatePool(policy: EPoolPolicy.Fixed);
            GameObject instance = SpawnOne(pool);
            SpawnOne(pool); // 留一个在借实例：全清空时池会转为「无事可排期」，那样断言不到重排
            FaultyPoolable poolable = instance.GetComponent<FaultyPoolable>();
            poolable.ThrowOnPooledDestroy = true;
            DespawnOne(pool, instance);

            using (UtfLogExpect.ScopedIgnore())
            {
                _scheduler.ProcessDue(Time.time);
                poolable.ThrowOnPooledDestroy = false;
            }

            Assert.AreEqual(1, pool.TotalCount, "poisoned trim must still complete");
            // 回归：ProcessDue 先 RemoveAt 再回调，而抛出的那一轮曾跳过末尾的 RefreshMaintenance
            // ——池从此掉出调度堆，直到业务侧再碰它才重新排期（Sticky 池连僵尸兜底一并停摆）。
            Assert.AreEqual(1, _scheduler.Count, "a faulted maintenance must not cost the pool its slot");
            Assert.GreaterOrEqual(pool.MaintenanceHeapIndex, 0);
        }

        #endregion
    }
}
