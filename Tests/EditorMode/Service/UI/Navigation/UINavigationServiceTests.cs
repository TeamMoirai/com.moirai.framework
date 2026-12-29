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

        /// <summary>
        /// 原名：Push_空历史_成功且深度为一
        /// </summary>
        [UnityTest]
        public IEnumerator Push_EmptyHistory_SucceedsWithDepthOne() => UniTask.ToCoroutine(async () =>
        {
            var result = await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreEqual(1, _navigation.Depth);
        });

        /// <summary>
        /// 原名：BackAsync_关闭当前页并回到上一页
        /// </summary>
        [UnityTest]
        public IEnumerator Back_WithTwoPages_ClosesCurrentAndReturnsPrevious() => UniTask.ToCoroutine(async () =>
        {
            var first = await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            await _navigation.PushAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);

            var back = await _navigation.BackAsync(CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, back.Status);
            Assert.AreEqual(first.Window.Handle, back.WindowHandle);
            Assert.AreEqual(1, _navigation.Depth);
            Assert.Contains(nameof(SecondPage), _opener.CloseOrder);
        });

        /// <summary>
        /// 原名：ReplaceAsync_替换当前页_深度不变
        /// </summary>
        [UnityTest]
        public IEnumerator Replace_CurrentPage_KeepsDepth() => UniTask.ToCoroutine(async () =>
        {
            await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);

            var result = await _navigation.ReplaceAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreEqual(1, _navigation.Depth);
            Assert.Contains(nameof(FirstPage), _opener.CloseOrder);
        });

        /// <summary>
        /// 原名：ResetAsync_清空历史并打开根页
        /// </summary>
        [UnityTest]
        public IEnumerator Reset_WithHistory_ClearsAndOpensRoot() => UniTask.ToCoroutine(async () =>
        {
            await _navigation.PushAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);
            await _navigation.PushAsync<SecondPage, EmptyArgs>(default, CancellationToken.None);

            var result = await _navigation.ResetAsync<FirstPage, EmptyArgs>(default, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreEqual(1, _navigation.Depth);
            Assert.AreEqual(2, _opener.CloseOrder.Count);
        });

        /// <summary>
        /// 原名：PushRoute_typed参数_送达Opener且成功
        /// </summary>
        [UnityTest]
        public IEnumerator PushRoute_TypedArgs_DeliveredToOpener() => UniTask.ToCoroutine(async () =>
        {
            var args = new RouteArgs(42);
            var result = await _navigation.PushAsync("route-settings", args, CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.Success, result.Status);
            Assert.AreEqual(args, _opener.LastRouteArgs);
            Assert.AreEqual(1, _navigation.Depth);
        });

        /// <summary>
        /// 原名：PushRoute_守卫拒绝_返回GuardRejected且不开窗
        /// </summary>
        [UnityTest]
        public IEnumerator PushRoute_GuardRejects_ReturnsGuardRejectedWithoutOpening() => UniTask.ToCoroutine(async () =>
        {
            var guarded = new UINavigationService(_opener, routeId => routeId == "allowed");
            var result = await guarded.PushAsync("blocked", CancellationToken.None);

            Assert.AreEqual(EUINavigationStatus.GuardRejected, result.Status);
            Assert.AreEqual(0, _opener.OpenOrder.Count);
            Assert.AreEqual(0, guarded.Depth);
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
