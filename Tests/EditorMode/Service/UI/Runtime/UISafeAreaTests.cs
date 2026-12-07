using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// 安全区适配契约：首帧或快照变化推送各后端宿主，稳态不重复推送；宿主缺席安全。
    /// </summary>
    public sealed class UISafeAreaTests
    {
        [Test]
        public void Tick_首帧推送_稳态不重复_变化再推送()
        {
            var host = new ProbeHost();
            var service = new UIServiceBuilder().WithBackend(new FixedFactory(new HostedBackend(host))).Build();
            ((IServiceLifecycle)service).Initialize();
            var controller = service.SafeAreaController;
            var snapshot = new UISafeAreaSnapshot(1000, 800, new Rect(0f, 0f, 1000f, 800f));
            controller.SnapshotProvider = () => snapshot;

            controller.Tick();
            Assert.AreEqual(1, host.ApplyCount, "首帧必须落地一次安全区。");
            Assert.AreEqual(0f, host.LastLeft);
            Assert.AreEqual(0f, host.LastTop);
            Assert.AreEqual(0f, host.LastRight);
            Assert.AreEqual(0f, host.LastBottom);

            controller.Tick();
            Assert.AreEqual(1, host.ApplyCount, "快照未变化不得重复推送。");

            snapshot = new UISafeAreaSnapshot(1000, 800, new Rect(40f, 0f, 920f, 720f));
            controller.Tick();
            Assert.AreEqual(2, host.ApplyCount);
            Assert.AreEqual(40f, host.LastLeft);
            Assert.AreEqual(80f, host.LastTop, "顶部边距按屏幕高减去安全区上缘换算。");
            Assert.AreEqual(40f, host.LastRight);
            Assert.AreEqual(0f, host.LastBottom);
        }

        [Test]
        public void Tick_宿主缺席_不抛异常()
        {
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
            ((IServiceLifecycle)service).Initialize();
            var controller = service.SafeAreaController;
            controller.SnapshotProvider = () => new UISafeAreaSnapshot(100, 100, new Rect(0f, 0f, 100f, 100f));

            Assert.DoesNotThrow(() =>
            {
                controller.Tick();
                controller.Tick();
            });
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
        /// 带宿主的探针后端。
        /// </summary>
        private sealed class HostedBackend : IUIBackend, IUIHostProvider
        {
            private readonly IUIBackendDescriptor _descriptor =
                new UIBackendDescriptor("hosted", "Hosted", EUIBackendCapability.Window, 0, 0);

            private readonly ProbeHost _host;

            public HostedBackend(ProbeHost host)
            {
                _host = host;
            }

            public IUIBackendDescriptor Descriptor => _descriptor;

            public IUIHost Host => _host;

            public EUIErrorCode Initialize() => EUIErrorCode.None;

            public IUIHost CreateHost() => _host;

            public UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, System.Threading.CancellationToken ct) =>
                UniTask.FromResult<IUIView>(new UIFakeView());

            public bool IsInteractionBlocked { get; private set; }

            public void SetInteractionBlocked(bool isBlocked)
            {
                IsInteractionBlocked = isBlocked;
            }

            public void Shutdown()
            {
            }
        }

        /// <summary>
        /// 记录安全区下压的探针宿主。
        /// </summary>
        private sealed class ProbeHost : IUIHost
        {
            /// <summary>获取应用次数。</summary>
            public int ApplyCount { get; private set; }

            /// <summary>获取最近一次左侧边距。</summary>
            public float LastLeft { get; private set; }

            /// <summary>获取最近一次顶部边距。</summary>
            public float LastTop { get; private set; }

            /// <summary>获取最近一次右侧边距。</summary>
            public float LastRight { get; private set; }

            /// <summary>获取最近一次底部边距。</summary>
            public float LastBottom { get; private set; }

            /// <inheritdoc />
            public void ApplySafeArea(float left, float top, float right, float bottom)
            {
                ApplyCount++;
                LastLeft = left;
                LastTop = top;
                LastRight = right;
                LastBottom = bottom;
            }
        }
    }
}
