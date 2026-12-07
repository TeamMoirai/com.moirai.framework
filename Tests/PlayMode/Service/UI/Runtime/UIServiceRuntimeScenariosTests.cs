using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.PlayMode.Runtime
{
    /// <summary>
    /// UI 服务运行期场景：快速开关、系统返回逐层关闭、低内存清缓存与关停清理。
    /// </summary>
    public sealed class UIServiceRuntimeScenariosTests
    {
        private DefaultUIHandler _service;

        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            Register(typeof(RapidWindow), 0f);
            Register(typeof(PageWindow), 0f);
            Register(typeof(SecondPageWindow), 0f);
            Register(typeof(ParkedWindow), -1f);
            Register(typeof(PersistentWindow), -1f);
            _service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
        }

        [TearDown]
        public void TearDown()
        {
            if (_service != null)
            {
                _service.ShutdownForTests();
                _service = null;
            }

            UIWindowRegistry.ResetForTests();
        }

        [UnityTest]
        public IEnumerator 快速开关_五十轮_账本归零且计数一致() => UniTask.ToCoroutine(async () =>
        {
            const string windowId = "rapid";
            for (var i = 0; i < 50; i++)
            {
                var open = await _service.OpenAsync<RapidWindow, UIEmptyArgs>(windowId, default, default,
                    CancellationToken.None);
                Assert.IsTrue(open.IsSuccess);
                await _service.CloseAsync(open.WindowHandle);
            }

            Assert.AreEqual(0, _service.Ledger.GetAllWindows().Count, "不缓存的窗口关窗后不留账。");
            Assert.IsFalse(_service.HasWindow(windowId));
            Assert.AreEqual(50, _service.Diagnostics.OpenWindowCount);
            Assert.AreEqual(50, _service.Diagnostics.CloseWindowCount);
            await UniTask.Yield();
        });

        [UnityTest]
        public IEnumerator 系统返回_逐层关闭_空栈返回假() => UniTask.ToCoroutine(async () =>
        {
            await _service.Navigation.PushAsync<PageWindow, UIEmptyArgs>(default, CancellationToken.None);
            await _service.Navigation.PushAsync<SecondPageWindow, UIEmptyArgs>(default, CancellationToken.None);
            Assert.AreEqual(2, _service.Navigation.Depth);

            Assert.IsTrue(_service.HandleSystemBack(), "第一层页面应被系统返回关闭。");
            await UniTask.Yield();
            Assert.AreEqual(1, _service.Navigation.Depth);

            Assert.IsTrue(_service.HandleSystemBack(), "第二层页面应被系统返回关闭。");
            await UniTask.Yield();
            Assert.AreEqual(0, _service.Navigation.Depth);

            Assert.IsFalse(_service.HandleSystemBack(), "空栈返回假。");
            Assert.AreEqual(0, _service.Ledger.GetAllWindows().Count);
        });

        [UnityTest]
        public IEnumerator 低内存_清理停放且常驻保留() => UniTask.ToCoroutine(async () =>
        {
            var parked = await _service.OpenAsync<ParkedWindow, UIEmptyArgs>("parked", default, default,
                CancellationToken.None);
            var persistent = await _service.OpenAsync<PersistentWindow, UIEmptyArgs>("persistent", default, default,
                CancellationToken.None);
            await _service.CloseAsync(parked.WindowHandle);
            await _service.CloseAsync(persistent.WindowHandle);

            Assert.AreEqual(EUIWindowState.Parked, parked.Window.Runtime.State);
            Assert.AreEqual(EUIWindowState.Parked, persistent.Window.Runtime.State);

            _service.OnLowMemory();

            Assert.AreEqual(EUIWindowState.Destroyed, parked.Window.Runtime.State, "低内存必须清理停放缓存。");
            Assert.AreEqual(EUIWindowState.Parked, persistent.Window.Runtime.State, "常驻窗口豁免清理。");
            Assert.AreEqual(1, _service.Ledger.GetAllWindows().Count);
            await UniTask.Yield();
        });

        [UnityTest]
        public IEnumerator 关停_已开与停放并存_全部清理且拒绝再开() => UniTask.ToCoroutine(async () =>
        {
            var parked = await _service.OpenAsync<ParkedWindow, UIEmptyArgs>("parked", default, default,
                CancellationToken.None);
            await _service.CloseAsync(parked.WindowHandle);
            var opened = await _service.OpenAsync<PageWindow, UIEmptyArgs>("page", default, default,
                CancellationToken.None);
            Assert.IsTrue(opened.IsSuccess);

            _service.ShutdownForTests();
            await UniTask.Yield();

            Assert.AreEqual(0, _service.Ledger.GetAllWindows().Count, "关停必须清理已开与停放窗口。");
            var afterShutdown = await _service.OpenAsync<PageWindow, UIEmptyArgs>("page", default, default,
                CancellationToken.None);
            Assert.AreEqual(EUIErrorCode.BackendUnavailable, afterShutdown.ErrorCode, "关停后拒绝再开窗。");
        });

        /// <summary>
        /// 按停放档注册窗口。
        /// </summary>
        /// <param name="type">窗口类型。</param>
        /// <param name="cacheTimeToDestroy">停放档。</param>
        private static void Register(System.Type type, float cacheTimeToDestroy)
        {
            UIWindowRegistry.Register(type,
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0,
                    cacheTimeToDestroy),
                () => (UIWindow)System.Activator.CreateInstance(type, true));
        }

        /// <summary>
        /// 快速开关探针。
        /// </summary>
        private sealed class RapidWindow : UIWindow
        {
        }

        /// <summary>
        /// 导航首页。
        /// </summary>
        private sealed class PageWindow : UIWindow
        {
        }

        /// <summary>
        /// 导航次页。
        /// </summary>
        private sealed class SecondPageWindow : UIWindow
        {
        }

        /// <summary>
        /// 停放探针。
        /// </summary>
        private sealed class ParkedWindow : UIWindow
        {
        }

        /// <summary>
        /// 常驻探针。
        /// </summary>
        private sealed class PersistentWindow : UIWindow
        {
            /// <inheritdoc />
            public override bool IsPersistent => true;
        }
    }
}
