using NUnit.Framework;
using UnityEngine.SceneManagement;
using Res = Moirai.Atropos.Asset;
using Scn = Moirai.Atropos.Scene;

namespace Service.Scene
{
    /// <summary>
    /// 场景登记簿回归测试：加载/卸载门禁、登记迁移、短名反向索引与关闭排空的纯决策矩阵。
    /// </summary>
    public sealed class SceneRegistryTests
    {
        #region 测试替身 [TEST DOUBLES]

        /// <summary>
        /// 最小场景句柄替身——仅承载身份与释放计数，不触碰引擎与资源后端。
        /// </summary>
        private sealed class FakeSceneHandle : Res.AssetSceneHandle
        {
            internal int ReleaseCount;

            public override bool IsDone => true;
            public override float Progress => 1f;
            public override string Error => null;
            public override UnityEngine.SceneManagement.Scene SceneObject => default;
            public override bool UnSuspend() => true;
            public override bool ActivateScene() => true;
            public override Res.IAssetOperation UnloadAsync() => null;
            public override void Release() => ReleaseCount++;
        }

        private const string MAIN_LOCATION = "Assets/Scenes/main.unity";
        private const string MAIN_NAME = "main";
        private const string SUB_A = "Assets/Scenes/chunk_a.unity";
        private const string SUB_B = "Assets/Scenes/chunk_b.unity";
        private const string NAME_A = "chunk_a";

        private Scn.SceneRegistry _registry;

        [SetUp]
        public void SetUp()
        {
            _registry = new Scn.SceneRegistry();
        }

        /// <summary>
        /// 登记一个 Loaded 子场景（在途标记 → 前置登记 → 完成迁移的合法路径）。
        /// </summary>
        private Scn.SceneRegistry.SubSceneEntry RegisterLoadedSub(string location, string sceneName)
        {
            var handle = new FakeSceneHandle();
            _registry.TryMarkOperation(location);
            _registry.RegisterSubInFlight(location, handle);
            _registry.UnmarkOperation(location);
            _registry.CompleteSubLoad(location, sceneName);
            return new Scn.SceneRegistry.SubSceneEntry(handle, sceneName, Scn.SceneRegistry.ESubSceneState.Loaded);
        }

        #endregion

        #region 加载门禁 [LOAD GATING]

        [Test]
        public void CheckBeginLoad_OperationInFlight_Rejects()
        {
            _registry.TryMarkOperation(SUB_A);

            Assert.AreEqual(Scn.SceneRegistry.ELoadGate.InFlight, _registry.CheckBeginLoad(SUB_A, LoadSceneMode.Additive));
            Assert.AreEqual(Scn.SceneRegistry.ELoadGate.InFlight, _registry.CheckBeginLoad(SUB_A, LoadSceneMode.Single));
        }

        #endregion

        #region 登记迁移 [REGISTRATION TRANSITIONS]

        [Test]
        public void CompleteSubLoad_TransitionsToLoaded_AndResolvesByName()
        {
            var handle = new FakeSceneHandle();
            _registry.RegisterSubInFlight(SUB_A, handle);

            var overwritten = _registry.CompleteSubLoad(SUB_A, NAME_A);

            Assert.IsNull(overwritten);
            Assert.IsTrue(_registry.TryGetSubScene(SUB_A, out var entry));
            Assert.AreEqual(Scn.SceneRegistry.ESubSceneState.Loaded, entry.State);
            Assert.AreSame(handle, entry.Handle);
            Assert.AreEqual(NAME_A, entry.SceneName);
            Assert.AreEqual(SUB_A, _registry.ResolveSubSceneLocation(NAME_A));
        }

        [Test]
        public void CompleteMainLoad_SetsFieldsAndReturnsPreviousHandle()
        {
            var first = new FakeSceneHandle();
            _registry.RegisterMainInFlight(MAIN_LOCATION, first);
            var previous = _registry.CompleteMainLoad(MAIN_LOCATION, MAIN_NAME, first);
            Assert.IsNull(previous);
            Assert.AreEqual(MAIN_NAME, _registry.CurrentMainSceneName);
            Assert.AreEqual(MAIN_LOCATION, _registry.CurrentMainSceneLocation);

            var second = new FakeSceneHandle();
            const string nextLocation = "Assets/Scenes/level2.unity";
            _registry.RegisterMainInFlight(nextLocation, second);
            previous = _registry.CompleteMainLoad(nextLocation, "level2", second);

            Assert.AreSame(first, previous);
            Assert.AreEqual("level2", _registry.CurrentMainSceneName);
            Assert.IsNull(_registry.MainLoadingHandle);
        }

        #endregion

        #region 卸载门禁与完成 [UNLOAD GATING & COMPLETION]

        [Test]
        public void TryBeginUnload_ByShortName_ResolvesAndMarks()
        {
            var expected = RegisterLoadedSub(SUB_A, NAME_A);

            var gate = _registry.TryBeginUnload(NAME_A, out var pending);

            Assert.AreEqual(Scn.SceneRegistry.EUnloadGate.Allow, gate);
            Assert.AreEqual(SUB_A, pending.Location);
            Assert.AreEqual(NAME_A, pending.SceneName);
            Assert.AreSame(expected.Handle, pending.Handle);
            Assert.IsTrue(_registry.IsOperationMarked(SUB_A));
        }

        #endregion

        #region 查询与关闭 [QUERY & SHUTDOWN]

        [Test]
        public void Shutdown_DrainsEveryHandleOnceAndResets()
        {
            var loadedSub = new FakeSceneHandle();
            _registry.RegisterSubInFlight(SUB_A, loadedSub);
            _registry.CompleteSubLoad(SUB_A, NAME_A);

            var loadingSub = new FakeSceneHandle();
            _registry.RegisterSubInFlight(SUB_B, loadingSub);

            // 主场景已完成 + 另一主场景在途（CompleteMainLoad 会清在途，故在途登记须后于完成）
            var main = new FakeSceneHandle();
            _registry.RegisterMainInFlight(MAIN_LOCATION, main);
            _registry.CompleteMainLoad(MAIN_LOCATION, MAIN_NAME, main);

            var mainLoading = new FakeSceneHandle();
            _registry.RegisterMainInFlight("Assets/Scenes/next.unity", mainLoading);

            var drained = _registry.Shutdown(out var mainLoadingHandle, out var mainHandle);

            Assert.AreSame(mainLoading, mainLoadingHandle);
            Assert.AreSame(main, mainHandle);
            Assert.AreEqual(2, drained.Count);
            Assert.IsFalse(_registry.IsContainScene(SUB_A));
            Assert.IsFalse(_registry.IsContainScene(MAIN_LOCATION));
            Assert.IsNull(_registry.MainSceneHandle);
            Assert.IsNull(_registry.MainLoadingHandle);
            Assert.AreEqual(0, _registry.SnapshotLoadedSubScenes().Count);
        }

        [Test]
        public void MainLoadToken_MigratesToCompleted_AndInvalidatesOnReplacement()
        {
            var first = new FakeSceneHandle();
            var token = _registry.RegisterMainInFlight(MAIN_LOCATION, first);
            Assert.IsTrue(token.IsValid);
            Assert.IsTrue(_registry.TryResolve(token, out var slot));
            Assert.AreEqual(Scn.SceneRegistry.ESubSceneState.Loading, slot.State);

            _registry.CompleteMainLoad(MAIN_LOCATION, MAIN_NAME, first);
            Assert.IsTrue(_registry.TryResolve(token, out slot), "加载完成迁移应保持同一句柄与代次");
            Assert.AreEqual(Scn.SceneRegistry.ESubSceneState.Loaded, slot.State);
            Assert.AreEqual(MAIN_NAME, slot.SceneName);

            var second = new FakeSceneHandle();
            const string nextLocation = "Assets/Scenes/level2.unity";
            _registry.RegisterMainInFlight(nextLocation, second);
            _registry.CompleteMainLoad(nextLocation, "level2", second);

            Assert.IsFalse(_registry.TryResolve(token, out _), "被替换的主场景旧句柄必须失效");
            Assert.IsTrue(_registry.MainSceneToken.IsValid);
            Assert.AreNotEqual(token, _registry.MainSceneToken);
        }

        [Test]
        public void CompleteUnload_InvalidatesToken_AndReRegistrationGetsFreshGeneration()
        {
            var first = new FakeSceneHandle();
            var token = _registry.RegisterSubInFlight(SUB_A, first);
            _registry.CompleteSubLoad(SUB_A, NAME_A);
            Assert.AreEqual(Scn.SceneRegistry.EUnloadGate.Allow, _registry.TryBeginUnload(SUB_A, out var pending));
            Assert.AreEqual(token, pending.Token);

            _registry.CompleteUnload(SUB_A, NAME_A);
            Assert.IsFalse(_registry.TryResolve(token, out _), "卸载完成后旧句柄必须失效");

            var second = new FakeSceneHandle();
            var fresh = _registry.RegisterSubInFlight(SUB_A, second);
            Assert.IsTrue(fresh.IsValid);
            Assert.AreNotEqual(token, fresh, "同地址重新加载必须分配新代次，防止 ABA");
            Assert.IsTrue(_registry.TryResolve(fresh, out _));
            Assert.IsFalse(_registry.TryResolve(token, out _));
        }

        #endregion
    }
}
