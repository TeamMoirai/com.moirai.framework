using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UObject = UnityEngine.Object;
using static Moirai.Atropos.LogSink;

namespace Service.Save
{
    /// <summary>
    /// 实体增量保存闭环测试：零变化零 IO 跳过、字段变化仅写脏块、销毁清理陈旧块、外部改写守卫失效走全量、恢复后基准失效走全量。
    /// </summary>
    /// <remarks>
    /// 独立夹具：执行模型统一为 <c>[UnityTest]</c> 协程 + <c>WaitForTask</c>，避免与 <c>async Task</c> 用例混跑的线程归属与事件派发串扰。 <br />
    /// 模板加载器注入假实现（绕开 AssetService/EditMode 限制）；全流程真实文件 IO（<c>s_OverrideBasePath</c> 指向临时目录）； <br />
    /// 外观处理器经 <see cref="SetFacadeHandler"/> 反射注入（生成的 Handler 属性 setter 拒绝 null）。
    /// </remarks>
    public class SaveEntityIncrementalTests
    {
        /// <summary>注册键：测试模板。</summary>
        private const string ENEMY_KEY = "enemy";

        private readonly List<GameObject> _objects = new List<GameObject>();
        private GameObject _prefabSource;
        private List<(ELogLevel Level, string Message)> _capturedLogs;
        private List<SaveBlockChangedEvent> _blockSavedEvents;
        private List<SaveSlotChangedEvent> _slotChangedEvents;
        private PlainSaveBackend _handler;
        private string _rootPath;

        [SetUp]
        public void SetUp()
        {
            _capturedLogs = new List<(ELogLevel, string)>();
            _blockSavedEvents = new List<SaveBlockChangedEvent>();
            _slotChangedEvents = new List<SaveSlotChangedEvent>();
            LogUtility.onMessageLogged += CaptureLog;
            EventBus.Subscribe<SaveBlockChangedEvent>(OnBlockSavedBusBridge);
            EventBus.Subscribe<SaveSlotChangedEvent>(OnSlotChangedBusBridge);
            SaveEntityRegistry.ResetTables();
            SaveEntityPersistence.ResetForTests();
            SaveBuiltInCapturers.RegisterBuiltIns();

            Assert.IsTrue(SaveCapturerRegistry.TryGet(typeof(SaveEntityPersistenceTests.EntityTestComponent), out _),
                "测试组件捕获器应已由 SaveServiceCodegen 生成并注册");

            // 模板源：未激活（Awake 不跑——克隆捕获与生成均不染指注册表）
            _prefabSource = new GameObject("entity-incr-src-enemy");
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
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-entity-incr-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_rootPath);
            SaveBackend.s_OverrideBasePath = _rootPath;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= CaptureLog;
            EventBus.Unsubscribe<SaveBlockChangedEvent>(OnBlockSavedBusBridge);
            EventBus.Unsubscribe<SaveSlotChangedEvent>(OnSlotChangedBusBridge);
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

            SetFacadeHandler(null);
            SaveBackend.s_OverrideBasePath = null;
            try
            {
                if (Directory.Exists(_rootPath))
                {
                    Directory.Delete(_rootPath, true);
                }
            }
            catch (IOException)
            {
                // 临时目录清理失败不影响测试结论
            }

            SaveEntityPersistence.ResetForTests();
            SaveEntityRegistry.ResetTables();
        }

        private void CaptureLog(ELogLevel level, string message, Exception exception)
        {
            _capturedLogs.Add((level, message));
        }

        private void OnBlockSaved(in SaveBlockChangedEvent evt)
        {
            _blockSavedEvents.Add(evt);
        }

        private void OnSlotChanged(SaveSlotChangedEvent evt)
        {
            _slotChangedEvents.Add(evt);
        }

        /// <summary>
        /// 假模板加载：仅识别 <see cref="ENEMY_KEY"/>，克隆模板源到 staging 下（未激活）。
        /// </summary>
        private GameObject FakeLoadTemplate(string prefabKey)
        {
            if (prefabKey != ENEMY_KEY)
            {
                LogUtility.Error("[SaveService] Prefab key '{0}' is not registered (fake loader).", prefabKey);
                return null;
            }

            GameObject clone = UObject.Instantiate(_prefabSource, SaveEntityPersistence.EnsureStaging().transform);
            return clone;
        }

        /// <summary>
        /// 直设外观处理器（生成的 Handler 属性 setter 拒绝 null，降级注入走 <c>Internal_UseBackend</c>）。
        /// </summary>
        private static void SetFacadeHandler(SaveBackend handler) => SaveService.Internal_UseBackend(handler);

        /// <summary>
        /// 主线程等待异步任务完成（逐帧 yield 保持编辑器泵）。
        /// </summary>
        /// <remarks>
        /// 工作线程入队的事件/日志在主线程派发窗口内到达，协程用例的线程归属与派发时序确定性依赖本模式。 <br />
        /// 禁止改用 <c>async Task</c> + <c>AsTask</c> await：EditMode 无 SyncContext，续体落线程池会触发 Unity API 主线程违例。
        /// </remarks>
        private static IEnumerator WaitForTask(Task task)
        {
            while (!task.IsCompleted)
            {
                yield return null;
            }

            // 再等一帧：merge/恢复的工作线程事件（SaveBlockChangedEvent/SaveSlotChangedEvent/Error 日志）入队后在主线程下一帧派发——确保落入本用例窗口
            yield return null;

            if (task.IsFaulted && task.Exception != null)
            {
                throw task.Exception.InnerException ?? task.Exception;
            }
        }

        [UnityTest]
        public IEnumerator SaveEntities_UnchangedSecondSave_SkipsWriteEntirely()
        {
            SetFacadeHandler(_handler);
            GameObject entity = GameApp.Save.InstantiatePersistent(ENEMY_KEY, Vector3.zero, Quaternion.identity);
            _objects.Add(entity);

            yield return WaitForTask(GameApp.Save.SaveEntitiesAsync("slot-incr", "Save").AsTask());
            var paths = SavePathResolver.ResolveSavePaths("slot-incr", "Save");
            Assert.IsTrue(File.Exists(paths.SaveFilePath), "首次全量写回应落档");
            DateTime firstWriteTime = File.GetLastWriteTimeUtc(paths.SaveFilePath);
            _blockSavedEvents.Clear();
            _slotChangedEvents.Clear();

            yield return WaitForTask(GameApp.Save.SaveEntitiesAsync("slot-incr", "Save").AsTask());

            Assert.AreEqual(firstWriteTime, File.GetLastWriteTimeUtc(paths.SaveFilePath), "零变化保存应零 IO 跳过（档写入时间不变）");
            Assert.AreEqual(0, _blockSavedEvents.Count, "跳过保存不触发块保存事件");
            Assert.AreEqual(0, _slotChangedEvents.Count, "跳过保存不触发槽位事件");
        }

        [UnityTest]
        public IEnumerator SaveEntities_FieldChanged_WritesOnlyDirtyBlock()
        {
            SetFacadeHandler(_handler);
            GameObject entity = GameApp.Save.InstantiatePersistent(ENEMY_KEY, Vector3.zero, Quaternion.identity);
            _objects.Add(entity);
            string entityId = SaveObjectIdentity.Resolve(entity).Id;

            yield return WaitForTask(GameApp.Save.SaveEntitiesAsync("slot-incr", "Save").AsTask());
            _blockSavedEvents.Clear();

            entity.GetComponent<SaveEntityPersistenceTests.EntityTestComponent>().Hp = 42;
            yield return WaitForTask(GameApp.Save.SaveEntitiesAsync("slot-incr", "Save").AsTask());

            Assert.AreEqual(1, _blockSavedEvents.Count, "仅变化块触发 onBlockSaved（实体表未变）");
            Assert.AreEqual(SaveEntityPersistence.BuildEntityBlockKey(entityId), _blockSavedEvents[0].Key);

            // 恢复链路验证增量写回的内容正确（差分更新 Hp=42）
            GameApp.Save.DestroyPersistent(entity);
            yield return WaitForTask(GameApp.Save.RestoreEntitiesAsync("slot-incr", "Save").AsTask());
            Assert.IsTrue(SaveEntityRegistry.TryFind(entityId, out SaveObjectIdentity restored), "原 ID 恢复");
            _objects.Add(restored.gameObject);
            Assert.AreEqual(42, restored.GetComponent<SaveEntityPersistenceTests.EntityTestComponent>().Hp, "增量写回的差分应可恢复");
        }
	private void OnBlockSavedBusBridge(in SaveBlockChangedEvent e) => OnBlockSaved(e);

	private void OnSlotChangedBusBridge(in SaveSlotChangedEvent e) => OnSlotChanged(e);
    }
}
