using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Tests.EditorMode.Window;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Navigation
{
    /// <remarks>
    /// 计划样例的 <c>[Test] async UniTask</c> 在本工具链不成立（NUnit 视 UniTask 为结果返回值），
    /// 统一改为仓库约定 <c>[UnityTest] IEnumerator</c> + <see cref="UniTask.ToCoroutine"/> 包装。
    /// </remarks>
    public sealed class UINavigationServiceTests
    {
        [SetUp]
        public void SetUp()
        {
            _opener = new FakeOpener();
            _navigation = new UINavigationService(_opener);
        }

        private FakeOpener _opener;

        private UINavigationService _navigation;

        [UnityTest]
        public IEnumerator Push_被后续Push取代_返回Cancelled且历史不变() => UniTask.ToCoroutine(async () =>
        {
            var firstGate = _opener.Gate(nameof(FirstPage));
            var first = _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            var second = _navigation.PushAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);

            var secondResult = await second;
            firstGate.TrySetResult(new UIOpenResult(EUIErrorCode.None, CreateWindow(nameof(FirstPage))));
            var firstResult = await first;

            Assert.AreEqual(EUINavigationStatus.Cancelled, firstResult.Status);
            Assert.AreEqual(EUINavigationStatus.Success, secondResult.Status);
            Assert.AreEqual(1, _navigation.Depth);
        });

        [UnityTest]
        public IEnumerator Push_空历史_成功且深度为一() => UniTask.ToCoroutine(async () =>
        {
            var result = await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreEqual(1, _navigation.Depth);
        });

        [UnityTest]
        public IEnumerator Push_顺序两次_深度递增() => UniTask.ToCoroutine(async () =>
        {
            await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            var result = await _navigation.PushAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreEqual(2, _navigation.Depth);
        });

        [UnityTest]
        public IEnumerator BackAsync_关闭当前页并回到上一页() => UniTask.ToCoroutine(async () =>
        {
            var first = await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            await _navigation.PushAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);

            var back = await _navigation.BackAsync(CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, back.Status);
            Assert.AreEqual(first.Window.Handle, back.WindowHandle);
            Assert.AreEqual(1, _navigation.Depth);
            Assert.Contains(nameof(SecondPage), _opener.CloseOrder);
        });

        [UnityTest]
        public IEnumerator BackAsync_空历史_返回NotFound() => UniTask.ToCoroutine(async () =>
        {
            var back = await _navigation.BackAsync(CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.NotFound, back.Status);
            Assert.AreEqual(0, _navigation.Depth);
        });

        [UnityTest]
        public IEnumerator ReplaceAsync_替换当前页_深度不变() => UniTask.ToCoroutine(async () =>
        {
            await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);

            var result = await _navigation.ReplaceAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreEqual(1, _navigation.Depth);
            Assert.Contains(nameof(FirstPage), _opener.CloseOrder);
        });

        [UnityTest]
        public IEnumerator BackAsync_目标已销毁_经历史重开返回新实例() => UniTask.ToCoroutine(async () =>
        {
            var first = await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            await _navigation.PushAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);
            first.Window.Runtime.TransitionTo(EUIWindowState.Destroyed);

            var result = await _navigation.BackAsync(CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreNotSame(first.Window, result.Window, "目标已销毁必须重开新实例。");
            Assert.AreEqual(1, _navigation.Depth);
            Assert.Contains(nameof(FirstPage), _opener.OpenOrder, "重开必须再次调用开窗缝。");
        });

        [UnityTest]
        public IEnumerator BackAsync_目标已停放_重开成功() => UniTask.ToCoroutine(async () =>
        {
            var first = await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            await _navigation.PushAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);
            first.Window.Runtime.TransitionTo(EUIWindowState.Ready);
            first.Window.Runtime.TransitionTo(EUIWindowState.Opening);
            first.Window.Runtime.TransitionTo(EUIWindowState.Opened);
            first.Window.Runtime.TransitionTo(EUIWindowState.Closing);
            first.Window.Runtime.TransitionTo(EUIWindowState.Parked);

            var result = await _navigation.BackAsync(CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreNotSame(first.Window, result.Window);
            Assert.AreEqual(1, _navigation.Depth);
        });

        [UnityTest]
        public IEnumerator ReplaceAsync_目标打开失败_保留原页与历史() => UniTask.ToCoroutine(async () =>
        {
            await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            _opener.FailNext = EUIErrorCode.ViewAssetMissing;

            var result = await _navigation.ReplaceAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.OpenFailed, result.Status);
            Assert.AreEqual(1, _navigation.Depth, "目标页打开失败时历史深度不变。");
            CollectionAssert.DoesNotContain(_opener.CloseOrder, nameof(FirstPage), "目标页提交前不得关闭原页。");
        });

        [UnityTest]
        public IEnumerator ResetAsync_清空历史并打开根页() => UniTask.ToCoroutine(async () =>
        {
            await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            await _navigation.PushAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);

            var result = await _navigation.ResetAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreEqual(1, _navigation.Depth);
            Assert.AreEqual(2, _opener.CloseOrder.Count);
        });

        [UnityTest]
        public IEnumerator Push_打开失败_返回OpenFailed且不入历史() => UniTask.ToCoroutine(async () =>
        {
            _opener.FailNext = EUIErrorCode.ViewAssetMissing;

            var result = await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.OpenFailed, result.Status);
            Assert.AreEqual(0, _navigation.Depth);
        });

        [UnityTest]
        public IEnumerator Push_令牌已取消_返回Cancelled() => UniTask.ToCoroutine(async () =>
        {
            var cts = new CancellationTokenSource();
            cts.Cancel();

            var result = await _navigation.PushAsync<FirstPage, EmptyArgs>(default, cts.Token);

            Assert.AreEqual(EUINavigationStatus.Cancelled, result.Status);
            Assert.AreEqual(0, _navigation.Depth);
        });

        [UnityTest]
        public IEnumerator PushRoute_typed参数_送达Opener且成功() => UniTask.ToCoroutine(async () =>
        {
            var args = new RouteArgs(42);
            var result = await _navigation.PushAsync("route-settings", args, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreEqual(args, _opener.LastRouteArgs);
            Assert.AreEqual(1, _navigation.Depth);
        });

        [UnityTest]
        public IEnumerator PushRoute_守卫拒绝_返回GuardRejected且不开窗() => UniTask.ToCoroutine(async () =>
        {
            var guarded = new UINavigationService(_opener, routeId => routeId == "allowed");
            var result = await guarded.PushAsync("blocked", CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.GuardRejected, result.Status);
            Assert.AreEqual(0, _opener.OpenOrder.Count);
            Assert.AreEqual(0, guarded.Depth);
        });

        [UnityTest]
        public IEnumerator 回滚关窗失败_计数暴露且对外仍Cancelled() => UniTask.ToCoroutine(async () =>
        {
            var gate = _opener.Gate(nameof(FirstPage));
            var first = _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            _opener.CloseFailNext = true;
            await _navigation.PushAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);
            gate.TrySetResult(new UIOpenResult(EUIErrorCode.None, CreateWindow(nameof(FirstPage))));

            var result = await first;

            Assert.AreEqual(EUINavigationStatus.Cancelled, result.Status);
            Assert.AreEqual(1, _navigation.RollbackFailureCount);
        });

        /// <summary>
        /// 构造一个已初始化身份的窗口实例。
        /// </summary>
        private static UIWindow CreateWindow(string windowId)
        {
            var window = new ProbeWindow(windowId, false);
            return window;
        }

        /// <summary>
        /// 导航开窗缝：按窗口标识放行、挂起或失败。
        /// </summary>
        private sealed class FakeOpener : IUINavigationOpener
        {
            /// <summary>打开顺序记录。</summary>
            public readonly List<string> OpenOrder = new List<string>();

            /// <summary>关闭顺序记录。</summary>
            public readonly List<string> CloseOrder = new List<string>();

            /// <summary>下一次打开强制失败的错误码；None 表示成功。</summary>
            public EUIErrorCode FailNext = EUIErrorCode.None;

            /// <summary>按窗口标识挂起的完成源。</summary>
            private readonly Dictionary<string, UniTaskCompletionSource<UIOpenResult>> _gates =
                new Dictionary<string, UniTaskCompletionSource<UIOpenResult>>();

            /// <summary>句柄编号到窗口标识的映射，用于把关闭记录还原成窗口标识。</summary>
            private readonly Dictionary<int, string> _windowIds = new Dictionary<int, string>();

            /// <summary>最近一次 typed 路由导航收到的参数对象（装箱后比对）。</summary>
            public object LastRouteArgs { get; private set; }

            /// <summary>下一次关窗是否失败；用于验证回滚失败计数。</summary>
            public bool CloseFailNext { get; set; }

            public UniTask<UIOpenResult> OpenAsync<TWindow, TArgs>(string windowId, TArgs args,
                CancellationToken ct) where TWindow : UIWindow, new()
            {
                OpenOrder.Add(windowId);
                if (FailNext != EUIErrorCode.None)
                {
                    return UniTask.FromResult(new UIOpenResult(FailNext, null));
                }

                if (_gates.TryGetValue(windowId, out var gate))
                {
                    return gate.Task;
                }

                var window = CreateWindow(windowId);
                _windowIds[window.Handle.Id] = windowId;
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.None, window));
            }

            public UniTask<UIOpenResult> OpenRouteAsync(string routeId, CancellationToken ct)
            {
                OpenOrder.Add(routeId);
                if (FailNext != EUIErrorCode.None)
                {
                    return UniTask.FromResult(new UIOpenResult(FailNext, null));
                }

                var window = CreateWindow(routeId);
                _windowIds[window.Handle.Id] = routeId;
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.None, window));
            }

            public UniTask<UIOpenResult> OpenRouteAsync<TArgs>(string routeId, TArgs args, CancellationToken ct)
                where TArgs : IUIParameterSet
            {
                LastRouteArgs = args;
                return OpenRouteAsync(routeId, ct);
            }

            public UniTask<bool> CloseAsync(UIWindowHandle handle, CancellationToken ct)
            {
                CloseOrder.Add(_windowIds.TryGetValue(handle.Id, out var windowId) ? windowId : handle.Id.ToString());
                return UniTask.FromResult(!CloseFailNext);
            }

            /// <summary>
            /// 为指定窗口标识挂起打开，返回由测试控制的完成源。
            /// </summary>
            public UniTaskCompletionSource<UIOpenResult> Gate(string windowId)
            {
                var gate = new UniTaskCompletionSource<UIOpenResult>();
                _gates[windowId] = gate;
                return gate;
            }

            /// <summary>
            /// 构造已初始化身份的探针窗口。
            /// </summary>
            private UIWindow CreateWindow(string windowId)
            {
                var window = new ProbeWindow(windowId, false);
                return window;
            }
        }

        private sealed class FirstPage : UIWindow
        {
        }

        private sealed class SecondPage : UIWindow
        {
        }

        /// <summary>
        /// 空参数占位。
        /// </summary>
        private readonly struct EmptyArgs
        {
        }

        /// <summary>
        /// typed 路由参数样例。
        /// </summary>
        private readonly struct RouteArgs : IUIParameterSet
        {
            public RouteArgs(int value) { Value = value; }
            public int Value { get; }
        }
    }
}
