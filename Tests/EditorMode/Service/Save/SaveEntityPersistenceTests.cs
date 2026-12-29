using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UObject = UnityEngine.Object;
using static Moirai.Atropos.LogSink;

namespace Service.Save
{
    /// <summary>
    /// 动态实体持久化闭环测试：生成（注入 ID/块键/命名规整）→ 差分捕获（体积与内容）→ 销毁标记 → 恢复（原 ID/字段值/模板默认/父子接线/SaveEntityRestoredEvent 事件）→ 陈旧块清理 → 加载失败降级。
    /// </summary>
    /// <remarks>
    /// 模板加载器注入假实现（绕开 AssetService/EditMode 限制）；模板源保持未激活避免 Awake 注册污染。 <br />
    /// 告警/错误断言经 <see cref="LogUtility.onMessageLogged"/> 事件捕获（Handler 无关）； <br />
    /// UTF 可见链路的 <c>LogAssert.Expect</c> 由 <see cref="UtfLogExpect"/> 统一声明。
    /// </remarks>
    public partial class SaveEntityPersistenceTests
    {
        /// <summary>
        /// 实体测试组件（public 字段 = Unity 可序列化——Instantiate 克隆携带模板值；SG 生成捕获器经模块初始化器注册；嵌套链全 partial 为生成器约束）。
        /// </summary>
        public partial class EntityTestComponent : MonoBehaviour
        {
            [SaveField]
            public int Hp;

            [SaveField("player_name")]
            public string PlayerName;

            [SaveField]
            public float Speed;
        }

        /// <summary>注册键：测试模板。</summary>
        private const string ENEMY_KEY = "enemy";

        private readonly List<GameObject> _objects = new List<GameObject>();
        private GameObject _prefabSource;
        private PlainSaveBackend _handler;
        private List<(ELogLevel Level, string Message)> _capturedLogs;
        private List<SaveEntityRestoredEvent> _restoredEvents;

        [SetUp]
        public void SetUp()
        {
            _capturedLogs = new List<(ELogLevel, string)>();
            _restoredEvents = new List<SaveEntityRestoredEvent>();
            LogUtility.onMessageLogged += CaptureLog;
            EventBus.Subscribe<SaveEntityRestoredEvent>(OnEntityRestoredBusBridge);
            SaveEntityRegistry.ResetTables();
            SaveEntityPersistence.ResetForTests();
            SaveBuiltInCapturers.RegisterBuiltIns();

            Assert.IsTrue(SaveCapturerRegistry.TryGet(typeof(SaveEntityPersistenceTests.EntityTestComponent), out _),
                "测试组件捕获器应已由 SaveServiceCodegen 生成并注册");

            // 模板源：未激活（Awake 不跑——克隆捕获与生成均不染指注册表）
            _prefabSource = new GameObject("entity-src-enemy");
            _prefabSource.SetActive(false);
            var kv = _prefabSource.AddComponent<SaveEntityPersistenceTests.EntityTestComponent>();
            kv.Hp = 100;
            kv.PlayerName = "goblin";
            _prefabSource.AddComponent<SaveObjectIdentity>();
            var saveComponent = _prefabSource.AddComponent<SaveComponent>();
            saveComponent.Targets.Add(new SaveTargetBinding
            {
                Target = kv,
                EnabledFields = new List<string> { "Hp", "player_name" },
            });
            saveComponent.Targets.Add(new SaveTargetBinding
            {
                Target = _prefabSource.transform,
                EnabledFields = new List<string> { "localPosition", "localRotation", "localScale" },
            });

            SaveEntityPersistence.s_TemplateLoaderSync = FakeLoadTemplate;
            SaveEntityPersistence.s_TemplateLoaderAsync = (key, _) => UniTask.FromResult(FakeLoadTemplate(key));

            _handler = new PlainSaveBackend();
            SaveService.Internal_UseHandler(_handler);
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= CaptureLog;
            EventBus.Unsubscribe<SaveEntityRestoredEvent>(OnEntityRestoredBusBridge);
            foreach (GameObject gameObject in _objects)
            {
                if (gameObject != null)
                {
                    UObject.DestroyImmediate(gameObject);
                }
            }

            _objects.Clear();
            if (_prefabSource != null)
            {
                UObject.DestroyImmediate(_prefabSource);
                _prefabSource = null;
            }

            SaveService.Internal_UseHandler(null);
            _handler = null;
            SaveEntityPersistence.ResetForTests();
            SaveEntityRegistry.ResetTables();
        }

        private void CaptureLog(ELogLevel level, string message, Exception exception)
        {
            _capturedLogs.Add((level, message));
        }

        private void OnEntityRestored(SaveEntityRestoredEvent evt)
        {
            _restoredEvents.Add(evt);
        }

        /// <summary>
        /// 假模板加载：仅识别 <see cref="ENEMY_KEY"/>，克隆模板源到 staging 下（未激活）；未登记键仿默认加载器记错误日志。
        /// </summary>
        private GameObject FakeLoadTemplate(string prefabKey)
        {
            if (prefabKey != ENEMY_KEY)
            {
                LogUtility.Error("[SaveService] Prefab key '{0}' is not registered (fake loader).", prefabKey);
                return null;
            }

            return UObject.Instantiate(_prefabSource, SaveEntityPersistence.EnsureStaging().transform);
        }

        /// <summary>
        /// 条目列表转块字典（模拟档内读取结果）。
        /// </summary>
        private static Dictionary<string, byte[]> ToBlockDict(List<SaveBlockEntry> entries)
        {
            var blocks = new Dictionary<string, byte[]>(entries.Count);
            foreach (SaveBlockEntry entry in entries)
            {
                blocks[entry.Key] = entry.Bytes;
            }

            return blocks;
        }

        [Test]
        public void InstantiatePersistent_InjectsIdentityAndRegistersSpawn()
        {
            GameObject entity = GameApp.Save.InstantiatePersistent(ENEMY_KEY, new Vector3(5f, 1f, 0f), Quaternion.Euler(0f, 90f, 0f));
            _objects.Add(entity);

            Assert.NotNull(entity);
            Assert.IsTrue(entity.activeSelf, "生成即激活");
            Assert.AreEqual("entity-src-enemy", entity.name, "克隆名应去 (Clone) 后缀");
            Assert.AreEqual(new Vector3(5f, 1f, 0f), entity.transform.position);

            SaveObjectIdentity identity = SaveObjectIdentity.Resolve(entity);
            Assert.NotNull(identity);
            Assert.IsFalse(string.IsNullOrEmpty(identity.Id), "生成注入稳定 ID");
            Assert.IsTrue(SaveEntityRegistry.TryFind(identity.Id, out SaveObjectIdentity found));
            Assert.AreSame(identity, found);

            SaveComponent saveComponent = entity.GetComponent<SaveComponent>();
            Assert.AreEqual(SaveEntityPersistence.BuildEntityBlockKey(identity.Id), saveComponent.ResolvedBlockKey, "块键应派生为 entity:{id}");
        }
        [UnityTest]
        public IEnumerator SpawnCaptureDestroyRestore_RoundTripsEntityState() => WaitForTask(async () =>
        {
            GameObject entity = GameApp.Save.InstantiatePersistent(ENEMY_KEY, new Vector3(5f, 1f, 0f), Quaternion.Euler(0f, 90f, 0f));
            _objects.Add(entity);
            string entityId = SaveObjectIdentity.Resolve(entity).Id;
            entity.GetComponent<SaveEntityPersistenceTests.EntityTestComponent>().Hp = 42;

            List<SaveBlockEntry> entries = SaveEntityPersistence.CaptureEntityEntries("slot1", "Save");
            Dictionary<string, byte[]> blocks = ToBlockDict(entries);

            GameApp.Save.DestroyPersistent(entity);
            Assert.IsTrue(entity == null, "实体已销毁");

            await SaveEntityPersistence.RestoreFromBlocksAsync(blocks, "slot1", "Save", default).AsTask();

            Assert.IsTrue(SaveEntityRegistry.TryFind(entityId, out SaveObjectIdentity restored), "原 ID 恢复");
            _objects.Add(restored.gameObject);
            var kv = restored.GetComponent<SaveEntityPersistenceTests.EntityTestComponent>();
            Assert.AreEqual(42, kv.Hp, "差分字段恢复");
            Assert.AreEqual("goblin", kv.PlayerName, "未变动字段保持模板默认");
            Assert.AreEqual(new Vector3(5f, 1f, 0f), restored.transform.localPosition, "变换差分恢复");
            Assert.AreEqual(90f, restored.transform.localEulerAngles.y, 0.01f);

            Assert.AreEqual(1, _restoredEvents.Count, "SaveEntityRestoredEvent 事件应逐实体触发");
            Assert.AreEqual(entityId, _restoredEvents[0].EntityId);
            Assert.AreEqual(ENEMY_KEY, _restoredEvents[0].PrefabKey);
            Assert.AreSame(restored.gameObject, _restoredEvents[0].Instance);
        });

        [UnityTest]
        public IEnumerator RestoreEntities_WiresParentChildInSecondPass() => WaitForTask(async () =>
        {
            GameObject parent = GameApp.Save.InstantiatePersistent(ENEMY_KEY, Vector3.zero, Quaternion.identity);
            _objects.Add(parent);
            string parentId = SaveObjectIdentity.Resolve(parent).Id;
            GameObject child = GameApp.Save.InstantiatePersistent(ENEMY_KEY, new Vector3(1f, 0f, 0f), Quaternion.identity, parent.transform);
            _objects.Add(child);
            string childId = SaveObjectIdentity.Resolve(child).Id;
            child.GetComponent<SaveEntityPersistenceTests.EntityTestComponent>().Hp = 7;

            List<SaveBlockEntry> entries = SaveEntityPersistence.CaptureEntityEntries("slot1", "Save");
            SaveEntityTable.Read(entries[entries.Count - 1].Bytes, out List<SaveSpawnRecord> spawns, out _);
            Assert.AreEqual(2, spawns.Count);
            Assert.AreEqual(parentId, spawns[1].ParentId, "子实体记录父级 ID");

            Dictionary<string, byte[]> blocks = ToBlockDict(entries);
            GameApp.Save.DestroyPersistent(child);
            GameApp.Save.DestroyPersistent(parent);

            await SaveEntityPersistence.RestoreFromBlocksAsync(blocks, "slot1", "Save", default).AsTask();

            Assert.IsTrue(SaveEntityRegistry.TryFind(parentId, out SaveObjectIdentity restoredParent));
            Assert.IsTrue(SaveEntityRegistry.TryFind(childId, out SaveObjectIdentity restoredChild));
            _objects.Add(restoredParent.gameObject);
            _objects.Add(restoredChild.gameObject);
            Assert.AreSame(restoredParent.transform, restoredChild.transform.parent, "父子关系第二轮接线");
            Assert.AreEqual(7, restoredChild.GetComponent<SaveEntityPersistenceTests.EntityTestComponent>().Hp);
            Assert.AreEqual(new Vector3(1f, 0f, 0f), restoredChild.transform.localPosition, "父级下的局部坐标恢复");
        });
        /// <summary>
        /// EditMode 无 SynchronizationContext：UniTask/Task 续体落线程池必败（NUnit 报 non-void return value 或主线程违例）。
        /// 统一经 <c>[UnityTest]</c> 协程泵 <c>UniTask.ToCoroutine</c> 执行 async 主体；断言异常原样上抛。
        /// </summary>
        private static IEnumerator WaitForTask(Func<UniTask> body) => UniTask.ToCoroutine(async () => await body());

        private void OnEntityRestoredBusBridge(in SaveEntityRestoredEvent e) => OnEntityRestored(e);
    }
}
