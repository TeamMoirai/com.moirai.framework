using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// UI 并发/关窗用例共享支撑：可控延迟装载的假后端、记录钩子的窗口与可控关窗转场。
    /// </summary>
    internal static class UIConcurrencyTestSupport
    {
        /// <summary>
        /// 用单一后端构造隔离的 UI 服务。
        /// </summary>
        /// <param name="backend">后端实例。</param>
        /// <param name="loadTimeoutSeconds">装载超时秒数；NaN 表示沿用设置。</param>
        /// <returns>未初始化的 UI 服务（首次开窗时惰性初始化后端）。</returns>
        public static DefaultUIBackend Build(IUIBackend backend, float loadTimeoutSeconds = float.NaN)
        {
            var builder = new UIServiceBuilder().WithBackend(new FixedFactory(backend));
            if (!float.IsNaN(loadTimeoutSeconds))
            {
                builder.WithLoadTimeoutSeconds(loadTimeoutSeconds);
            }

            return builder.Build();
        }

        /// <summary>
        /// 固定返回同一实例的后端工厂。
        /// </summary>
        private sealed class FixedFactory : IUIBackendFactory
        {
            private readonly IUIBackend _backend;

            public FixedFactory(IUIBackend backend)
            {
                _backend = backend;
            }

            public IUIBackend Create() => _backend;
        }

        /// <summary>
        /// 强类型开窗参数。
        /// </summary>
        public readonly struct TestArgs
        {
            public TestArgs(int value)
            {
                Value = value;
            }

            public int Value { get; }
        }

        /// <summary>
        /// 与 <see cref="TestArgs"/> 不兼容的另一组参数，用于类型不匹配用例。
        /// </summary>
        public readonly struct OtherArgs
        {
            public OtherArgs(int value)
            {
                Value = value;
            }

            public int Value { get; }
        }

        /// <summary>
        /// 延迟装载后端：装载挂起直到 <see cref="Release"/> 或取消令牌触发；记录装载次数。
        /// </summary>
        public sealed class GatedBackend : IUIBackend
        {
            private readonly IUIBackendDescriptor _descriptor =
                new UIBackendDescriptor("gated", "Gated", EUIBackendCapability.Window, 0, 0);

            private UniTaskCompletionSource<bool> _gate;

            /// <summary>获取装载次数。</summary>
            public int LoadCount { get; private set; }

            /// <summary>下一次装载是否挂起直到 <see cref="Release"/> 或取消令牌触发；默认为真，取用后自动复位。</summary>
            public bool HoldNextLoad { get; set; } = true;

            /// <inheritdoc />
            public IUIBackendDescriptor Descriptor => _descriptor;

            /// <inheritdoc />
            public bool IsInteractionBlocked { get; private set; }

            /// <summary>
            /// 放行当前挂起的装载。
            /// </summary>
            public void Release()
            {
                _gate.TrySetResult(true);
            }

            /// <inheritdoc />
            public EUIErrorCode Initialize() => EUIErrorCode.None;

            /// <inheritdoc />
            public IUIHost CreateHost() => null;

            /// <inheritdoc />
            public async UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct)
            {
                LoadCount++;
                if (!HoldNextLoad)
                {
                    return new UIFakeView();
                }

                HoldNextLoad = false;
                var gate = _gate = new UniTaskCompletionSource<bool>();
                using var registration = ct.Register(() => gate.TrySetResult(false));
                await gate.Task;
                return new UIFakeView();
            }

            /// <inheritdoc />
            public void SetInteractionBlocked(bool isBlocked)
            {
                IsInteractionBlocked = isBlocked;
            }

            /// <inheritdoc />
            public void Shutdown()
            {
            }
        }

        /// <summary>
        /// 不实现任何参数契约的窗口，用于参数类型不匹配用例。
        /// </summary>
        public sealed class PlainWindow : UIWindow
        {
        }

        /// <summary>
        /// 记录生命周期钩子次数与最近参数的窗口；可选挂接关窗转场。
        /// </summary>
        public sealed class RecordingWindow : UIWindow, IUIWindow<TestArgs>, IUITransitionProvider
        {
            /// <summary>获取最近一次写入的参数值。</summary>
            public int Received { get; private set; }

            /// <summary>获取 <c>OnOpened</c> 调用次数。</summary>
            public int OpenedCount { get; private set; }

            /// <summary>获取 <c>OnClosing</c> 调用次数。</summary>
            public int ClosingCount { get; private set; }

            /// <summary>获取 <c>OnParked</c> 调用次数。</summary>
            public int ParkedCount { get; private set; }

            /// <summary>获取 <c>OnDestroyed</c> 调用次数。</summary>
            public int DestroyedCount { get; private set; }

            /// <summary>获取 <c>OnOpenFailed</c> 调用次数。</summary>
            public int OpenFailedCount { get; private set; }

            /// <inheritdoc />
            public IUITransition Transition { get; set; }

            /// <inheritdoc />
            public void SetArgs(TestArgs args)
            {
                Received = args.Value;
            }

            /// <inheritdoc />
            protected override void OnOpened()
            {
                OpenedCount++;
            }

            /// <inheritdoc />
            protected override void OnClosing()
            {
                ClosingCount++;
            }

            /// <inheritdoc />
            protected override void OnParked()
            {
                ParkedCount++;
            }

            /// <inheritdoc />
            protected override void OnDestroyed()
            {
                DestroyedCount++;
            }

            /// <inheritdoc />
            protected override void OnOpenFailed()
            {
                OpenFailedCount++;
            }
        }

        /// <summary>
        /// 可控转场：开窗即时完成，关窗挂起直到 <see cref="FinishClose"/>。
        /// </summary>
        public sealed class ProbeTransition : IUITransition
        {
            private UniTaskCompletionSource<bool> _closeGate = new UniTaskCompletionSource<bool>();

            /// <summary>获取关窗过渡播放次数。</summary>
            public int ClosePlayCount { get; private set; }

            /// <summary>获取 <c>Snap</c> 调用次数。</summary>
            public int SnapCount { get; private set; }

            /// <inheritdoc />
            public UniTask Play(bool open, CancellationToken ct)
            {
                if (open)
                {
                    return UniTask.CompletedTask;
                }

                ClosePlayCount++;
                return _closeGate.Task;
            }

            /// <inheritdoc />
            public void Snap(bool open)
            {
                SnapCount++;
            }

            /// <summary>
            /// 放行挂起的关窗过渡。
            /// </summary>
            public void FinishClose()
            {
                _closeGate.TrySetResult(true);
            }
        }
    }
}
