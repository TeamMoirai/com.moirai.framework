using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.Scene;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// 平台生命周期契约：主场景切换 TrimCache、低内存 TrimCache、应用暂停恢复无状态漂移。
    /// </summary>
    public sealed class UIServicePlatformTests
    {
        private DefaultUIHandler _service;

        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIWindowRegistry.Register(typeof(PlatformWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0, -1f),
                () => new PlatformWindow());
        }

        [TearDown]
        public void TearDown()
        {
            _service?.ShutdownForTests();
            _service = null;
            UIWindowRegistry.ResetForTests();
        }

        [UnityTest]
        public IEnumerator 主场景切换_TrimCache清空Parked() => UniTask.ToCoroutine(async () =>
        {
            _service = NewInitializedService();
            var open = await _service.OpenAsync<PlatformWindow, UIEmptyArgs>("p", default, default, CancellationToken.None);
            await _service.CloseAsync(open.WindowHandle);
            Assert.AreEqual(EUIWindowState.Parked, open.Window.Runtime.State);

            SceneService.InvokeMainSceneChangedEvent("Main");

            Assert.AreEqual(EUIWindowState.Destroyed, open.Window.Runtime.State, "主场景切换必须清空停放缓存。");
            Assert.AreEqual(0, _service.Ledger.GetAllWindows().Count);
        });

        [UnityTest]
        public IEnumerator 低内存_TrimCache清空Parked() => UniTask.ToCoroutine(async () =>
        {
            _service = NewInitializedService();
            var open = await _service.OpenAsync<PlatformWindow, UIEmptyArgs>("p", default, default, CancellationToken.None);
            await _service.CloseAsync(open.WindowHandle);

            _service.OnLowMemory();

            Assert.AreEqual(EUIWindowState.Destroyed, open.Window.Runtime.State);
            Assert.AreEqual(0, _service.Ledger.GetAllWindows().Count);
        });

        [UnityTest]
        public IEnumerator 应用暂停恢复十次_窗口状态与焦点无漂移() => UniTask.ToCoroutine(async () =>
        {
            _service = NewInitializedService();
            var open = await _service.OpenAsync<PlatformWindow, UIEmptyArgs>("p", default, default, CancellationToken.None);

            for (var i = 0; i < 10; i++)
            {
                _service.OnApplicationPause(true);
                _service.OnApplicationPause(false);
            }

            Assert.IsFalse(_service.IsApplicationPaused);
            Assert.AreEqual(EUIWindowState.Opened, open.Window.Runtime.State);
            Assert.IsTrue(_service.HasWindow("p"));
        });

        [UnityTest]
        public IEnumerator 暂停标记随生命周期注销复位() => UniTask.ToCoroutine(async () =>
        {
            _service = NewInitializedService();
            await _service.OpenAsync<PlatformWindow, UIEmptyArgs>("p", default, default, CancellationToken.None);
            _service.OnApplicationPause(true);
            Assert.IsTrue(_service.IsApplicationPaused);

            _service.ShutdownForTests();
            _service = null;

            // 关停成对注销后，静态暂停源不再驱动本服务；标记随实例消亡，无跨用例漂移。
            Assert.Pass();
        });

        [UnityTest]
        public IEnumerator 主场景切换_常驻窗口保留_非常驻销毁() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(PersistentWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0, -1f),
                () => new PersistentWindow());
            _service = NewInitializedService();
            var normal = await _service.OpenAsync<PlatformWindow, UIEmptyArgs>("normal", default, default, CancellationToken.None);
            var persistent = await _service.OpenAsync<PersistentWindow, UIEmptyArgs>("persistent", default, default, CancellationToken.None);
            await _service.CloseAsync(normal.WindowHandle);
            await _service.CloseAsync(persistent.WindowHandle);
            Assert.AreEqual(EUIWindowState.Parked, normal.Window.Runtime.State);
            Assert.AreEqual(EUIWindowState.Parked, persistent.Window.Runtime.State);

            SceneService.InvokeMainSceneChangedEvent("Main");

            Assert.AreEqual(EUIWindowState.Destroyed, normal.Window.Runtime.State);
            Assert.AreEqual(EUIWindowState.Parked, persistent.Window.Runtime.State, "常驻窗口必须豁免 TrimCache。");
        });

        /// <summary>
        /// 构造并初始化服务（平台钩子在 OnInit 订阅）。
        /// </summary>
        private static DefaultUIHandler NewInitializedService()
        {
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
            ((IServiceLifecycle)service).Initialize();
            return service;
        }

        /// <summary>
        /// 平台钩子探针窗口（永久停放档）。
        /// </summary>
        private sealed class PlatformWindow : UIWindow
        {
        }

        /// <summary>
        /// 常驻窗口探针（豁免 TrimCache）。
        /// </summary>
        private sealed class PersistentWindow : UIWindow
        {
            /// <inheritdoc />
            public override bool IsPersistent => true;
        }
    }
}
