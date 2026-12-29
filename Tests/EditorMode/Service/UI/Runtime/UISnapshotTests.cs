using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// 诊断快照契约：窗口/停放/导航/Loading 字段、最近错误、有界事件环与清缓存操作。
    /// </summary>
    public sealed class UISnapshotTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            UIWindowRegistry.ResetForTests();
        }

        /// <summary>
        /// 原名：快照_开窗后_窗口条目与栈顶一致
        /// </summary>
        [UnityTest]
        public IEnumerator Snapshot_AfterOpen_WindowRowMatchesTopWindow() => UniTask.ToCoroutine(async () =>
        {
            Register(typeof(ProbeSnapshotWindow), () => new ProbeSnapshotWindow(), -1f);
            var service = NewService();

            var open = await service.OpenAsync<ProbeSnapshotWindow, EmptyArgs>("probe", default, default,
                CancellationToken.None);
            var snapshot = service.CaptureSnapshot();

            Assert.AreEqual(1, snapshot.Windows.Length);
            var row = snapshot.Windows[0];
            Assert.AreEqual("probe", row.WindowId);
            Assert.AreEqual(open.Window.Handle.Id, row.HandleId);
            Assert.AreEqual(EUIWindowState.Opened, row.State);
            Assert.IsTrue(row.Visible);
            Assert.IsTrue(row.Interactable);
            Assert.IsFalse(row.IsParked);
            Assert.IsFalse(row.InNavigation);
            Assert.AreEqual((int)EUILayer.UI, row.Layer);
            Assert.AreEqual("probe", snapshot.TopWindowId);
            Assert.AreEqual(1, snapshot.Diagnostics.OpenWindowCount);
            Assert.AreEqual(0, snapshot.LoadingActiveCount);
            Assert.IsFalse(snapshot.LoadingShowing);
        });

        /// <summary>
        /// 原名：清缓存_销毁停放窗口且常驻豁免
        /// </summary>
        [UnityTest]
        public IEnumerator TrimCache_DestroysParkedAndExemptsPersistent() => UniTask.ToCoroutine(async () =>
        {
            Register(typeof(ProbeSnapshotWindow), () => new ProbeSnapshotWindow(), -1f);
            Register(typeof(PersistentSnapshotWindow), () => new PersistentSnapshotWindow(), -1f);
            var service = NewService();

            var probe = await service.OpenAsync<ProbeSnapshotWindow, EmptyArgs>("probe", default, default,
                CancellationToken.None);
            var persistent = await service.OpenAsync<PersistentSnapshotWindow, EmptyArgs>("persistent", default,
                default, CancellationToken.None);
            await service.CloseAsync(probe.WindowHandle);
            await service.CloseAsync(persistent.WindowHandle);

            service.TrimCache();

            Assert.AreEqual(EUIWindowState.Destroyed, probe.Window.Runtime.State, "清缓存必须销毁停放窗口。");
            Assert.AreEqual(EUIWindowState.Parked, persistent.Window.Runtime.State, "常驻窗口必须豁免清缓存。");
            var snapshot = service.CaptureSnapshot();
            Assert.AreEqual(1, snapshot.Windows.Length);
            Assert.AreEqual("persistent", snapshot.Windows[0].WindowId);
        });

        /// <summary>
        /// 构造默认假后端服务。
        /// </summary>
        /// <returns>未初始化服务。</returns>
        private static DefaultUIBackend NewService()
        {
            return new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
        }

        /// <summary>
        /// 按标识取窗口快照。
        /// </summary>
        /// <param name="snapshot">快照。</param>
        /// <param name="windowId">窗口标识。</param>
        /// <returns>窗口快照。</returns>
        /// <summary>
        /// 按停放档注册测试窗口。
        /// </summary>
        /// <param name="type">窗口类型。</param>
        /// <param name="factory">窗口工厂。</param>
        /// <param name="cacheTimeToDestroy">停放档。</param>
        private static void Register(System.Type type, System.Func<UIWindow> factory, float cacheTimeToDestroy)
        {
            UIWindowRegistry.Register(type,
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit,
                    cacheTimeToDestroy),
                factory);
        }

        /// <summary>
        /// 常规探针窗口。
        /// </summary>
        private sealed class ProbeSnapshotWindow : UIWindow
        {
        }

        /// <summary>
        /// 常驻探针窗口（清缓存豁免）。
        /// </summary>
        private sealed class PersistentSnapshotWindow : UIWindow
        {
            /// <inheritdoc />
            public override bool IsPersistent => true;
        }

        /// <summary>
        /// 空参数占位。
        /// </summary>
        private readonly struct EmptyArgs
        {
        }
    }
}
