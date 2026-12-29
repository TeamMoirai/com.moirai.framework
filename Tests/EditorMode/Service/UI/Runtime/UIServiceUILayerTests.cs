using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos;
using Moirai.Atropos.Debugger;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// 服务级 UI 层：在后端 Initialize 前下发。
    /// </summary>
    public sealed class UIServiceUILayerTests
    {
        [SetUp]
        public void SetUp() => CleanupUiDebugWindow();

        [TearDown]
        public void TearDown() => CleanupUiDebugWindow();

        private static void CleanupUiDebugWindow()
        {
            if (GameApp.TryGet<IDebuggerService>(out IDebuggerService debugger)) debugger.UnregisterDebuggerWindow("Profiler/UI");
        }

        /// <summary>
        /// 原名：WithUILayer_后端Initialize前收到层
        /// </summary>
        [Test]
        public void WithUILayer_BackendReceivesLayerBeforeInitialize()
        {
            var backend = new LayerProbeBackend();
            var service = new UIServiceBuilder()
                .WithBackend(new LayerProbeFactory(backend))
                .WithUILayer(7)
                .Build();
            try
            {
                ((IServiceLifecycle)service).Initialize();
                Assert.AreEqual(7, backend.LayerAtInitialize);
            }
            finally
            {
                service.ShutdownForTests();
            }
        }

        private sealed class LayerProbeBackend : IUIBackend, IUILayerAware
        {
            public int LayerAtInitialize { get; private set; } = -1;

            private int _layer;

            public IUIBackendDescriptor Descriptor { get; } =
                new UIBackendDescriptor("probe", "Probe", EUIBackendCapability.Window, 0, 0);

            public void SetUILayer(int layer) => _layer = layer;

            public EUIErrorCode Initialize()
            {
                LayerAtInitialize = _layer;
                return EUIErrorCode.None;
            }

            public IUIHost CreateHost() => null;

            public UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct) =>
                throw new NotSupportedException();

            public void SetInteractionBlocked(bool isBlocked)
            {
            }

            public void Shutdown()
            {
            }
        }

        private sealed class LayerProbeFactory : IUIBackendFactory
        {
            private readonly IUIBackend _backend;

            public LayerProbeFactory(IUIBackend backend) => _backend = backend;

            public IUIBackend Create() => _backend;
        }
    }
}
