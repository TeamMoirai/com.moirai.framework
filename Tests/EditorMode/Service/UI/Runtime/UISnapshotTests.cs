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

        [UnityTest]
        public IEnumerator 快照_开窗后_窗口条目与栈顶一致() => UniTask.ToCoroutine(async () =>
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

        [UnityTest]
        public IEnumerator 快照_导航页面_深度与当前页一致() => UniTask.ToCoroutine(async () =>
        {
            Register(typeof(ProbeSnapshotWindow), () => new ProbeSnapshotWindow(), -1f);
            var service = NewService();

            var result = await service.Navigation.PushAsync<ProbeSnapshotWindow, EmptyArgs>(default,
                CancellationToken.None);
            Assert.AreEqual(EUINavigationStatus.Success, result.Status);

            var snapshot = service.CaptureSnapshot();

            Assert.AreEqual(1, snapshot.NavigationDepth);
            Assert.AreEqual(typeof(ProbeSnapshotWindow).Name, snapshot.CurrentPageId);
            Assert.IsTrue(snapshot.Windows[0].InNavigation, "导航页面必须在快照中标记归属。");
        });

        [UnityTest]
        public IEnumerator 快照_停放窗口_剩余时间随Tick递减() => UniTask.ToCoroutine(async () =>
        {
            Register(typeof(ProbeSnapshotWindow), () => new ProbeSnapshotWindow(), 5f);
            Register(typeof(PermanentSnapshotWindow), () => new PermanentSnapshotWindow(), -1f);
            var service = NewService();

            var timed = await service.OpenAsync<ProbeSnapshotWindow, EmptyArgs>("timed", default, default,
                CancellationToken.None);
            var permanent = await service.OpenAsync<PermanentSnapshotWindow, EmptyArgs>("permanent", default, default,
                CancellationToken.None);
            await service.CloseAsync(timed.WindowHandle);
            await service.CloseAsync(permanent.WindowHandle);

            var before = FindWindow(service.CaptureSnapshot(), "timed");
            var permanentRow = FindWindow(service.CaptureSnapshot(), "permanent");

            Assert.IsTrue(before.IsParked);
            Assert.Greater(before.CacheRemainingSeconds, 0f);
            Assert.LessOrEqual(before.CacheRemainingSeconds, 5f);
            Assert.IsTrue(permanentRow.IsParked);
            Assert.AreEqual(-1f, permanentRow.CacheRemainingSeconds, "永久停放剩余时间标记为 -1。");

            service.Tick(0f, 2f);

            var after = FindWindow(service.CaptureSnapshot(), "timed");
            Assert.Less(after.CacheRemainingSeconds, before.CacheRemainingSeconds, "停放计时必须随 Tick 递减。");
        });

        [UnityTest]
        public IEnumerator 开窗失败_记录最近错误与事件() => UniTask.ToCoroutine(async () =>
        {
            Register(typeof(ProbeSnapshotWindow), () => new ProbeSnapshotWindow(), 0f);
            var backend = new UIFakeBackend(new UIFakeBackendDescriptor(EUIBackendCapability.Window))
            {
                NextLoadError = EUIErrorCode.LoadFailed
            };
            var service = new UIServiceBuilder().WithBackend(new UIFakeBackendFactory(backend)).Build();

            var result = await service.OpenAsync<ProbeSnapshotWindow, EmptyArgs>("probe", default, default,
                CancellationToken.None);
            var snapshot = service.CaptureSnapshot();

            Assert.AreEqual(EUIErrorCode.LoadFailed, result.ErrorCode);
            Assert.AreEqual(1, snapshot.Diagnostics.OpenFailureCount);
            Assert.AreEqual(EUIErrorCode.LoadFailed, snapshot.Diagnostics.LastErrorCode);
            Assert.AreEqual("probe", snapshot.Diagnostics.LastErrorWindowId);
            Assert.AreEqual(0, snapshot.Windows.Length);
            Assert.GreaterOrEqual(snapshot.Events.Length, 1);
            Assert.AreEqual(EUIDiagnosticEventKind.OpenFailed, snapshot.Events[0].Kind);
            Assert.AreEqual(EUIErrorCode.LoadFailed, snapshot.Events[0].ErrorCode);
        });

        [UnityTest]
        public IEnumerator 事件环_有界且新事件在前() => UniTask.ToCoroutine(async () =>
        {
            Register(typeof(ProbeSnapshotWindow), () => new ProbeSnapshotWindow(), 0f);
            var service = NewService();

            for (var i = 0; i < 40; i++)
            {
                var open = await service.OpenAsync<ProbeSnapshotWindow, EmptyArgs>("probe", default, default,
                    CancellationToken.None);
                await service.CloseAsync(open.WindowHandle);
            }

            var snapshot = service.CaptureSnapshot();

            Assert.AreEqual(UIDiagnostics.EVENT_CAPACITY, snapshot.Events.Length, "事件环必须有界。");
            Assert.AreEqual(EUIDiagnosticEventKind.Closed, snapshot.Events[0].Kind, "首项必须是最新事件。");
            Assert.Greater(snapshot.Events[0].Sequence, snapshot.Events[snapshot.Events.Length - 1].Sequence,
                "事件必须新在前后在后。");
        });

        [UnityTest]
        public IEnumerator 清缓存_销毁停放窗口且常驻豁免() => UniTask.ToCoroutine(async () =>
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
        private static UIWindowSnapshot FindWindow(UISnapshot snapshot, string windowId)
        {
            for (var i = 0; i < snapshot.Windows.Length; i++)
            {
                if (snapshot.Windows[i].WindowId == windowId)
                {
                    return snapshot.Windows[i];
                }
            }

            Assert.Fail($"快照中缺少窗口 '{windowId}'。");
            return default;
        }

        /// <summary>
        /// 按停放档注册测试窗口。
        /// </summary>
        /// <param name="type">窗口类型。</param>
        /// <param name="factory">窗口工厂。</param>
        /// <param name="cacheTimeToDestroy">停放档。</param>
        private static void Register(System.Type type, System.Func<UIWindow> factory, float cacheTimeToDestroy)
        {
            UIWindowRegistry.Register(type,
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0,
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
        /// 永久停放探针窗口。
        /// </summary>
        private sealed class PermanentSnapshotWindow : UIWindow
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
