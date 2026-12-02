using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    public sealed class UIWindowLifecycleTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIRouteRegistry.ResetForTests();
        }

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_强类型参数_按参数视图开启顺序调用() => UniTask.ToCoroutine(async () =>
        {
            var service = NewService();

            var result = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(7));

            Assert.IsTrue(result.IsSuccess);
            var window = (LifecycleWindow)result.Window;
            Assert.AreEqual(7, window.Received.Value);
            CollectionAssert.AreEqual(new[] { "args", "view", "bind", "opened" }, window.Events);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_默认作用域_注入生产本地化器() => UniTask.ToCoroutine(async () =>
        {
            var service = NewService();

            var result = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(7));

            Assert.IsTrue(result.IsSuccess);
            var window = (LifecycleWindow)result.Window;
            var context = (BindingContext)window.LastScope;
            Assert.IsNotNull(context.Localization, "生产 BindingContext 必须接入 Moirai 本地化服务。");
        });

        [UnityTest]
        public System.Collections.IEnumerator CloseAsync_销毁窗口_按关闭销毁顺序调用() => UniTask.ToCoroutine(async () =>
        {
            var service = NewService();
            var open = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(7));
            var window = (LifecycleWindow)open.Window;

            await service.CloseAsync(open.WindowHandle);

            CollectionAssert.AreEqual(new[] { "args", "view", "bind", "opened", "closing", "destroyed" }, window.Events);
            Assert.AreEqual(EUIWindowState.Destroyed, window.Runtime.State);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenClose_停放重开_刷新参数并重新激活() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, -1f),
                () => new LifecycleWindow());
            var service = NewService();
            var first = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(1));

            await service.CloseAsync(first.WindowHandle);
            var second = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(2));

            Assert.IsTrue(second.IsSuccess);
            Assert.AreSame(first.Window, second.Window);
            var window = (LifecycleWindow)second.Window;
            Assert.AreEqual(2, window.Received.Value);
            CollectionAssert.AreEqual(new[]
            {
                "args", "view", "bind", "opened", "closing", "parked", "args", "bind", "opened"
            }, window.Events);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenClose_停放重开_Core持有并释放绑定作用域() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, -1f),
                () => new LifecycleWindow());
            var created = new List<ProbeBindingScope>();
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window)
                .WithBindingScopeFactory(() =>
                {
                    var scope = new ProbeBindingScope();
                    created.Add(scope);
                    return scope;
                }).Build();

            var first = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(1));
            var window = (LifecycleWindow)first.Window;
            Assert.AreSame(created[0], window.BindingScope);
            Assert.AreSame(created[0], window.LastScope);
            Assert.AreEqual(1, window.BindViewCount);

            await service.CloseAsync(first.WindowHandle);
            Assert.IsTrue(created[0].IsDisposed);
            Assert.IsTrue(window.ScopeDisposedOnParked);
            Assert.IsNull(window.BindingScope);

            var second = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(2));
            Assert.AreSame(first.Window, second.Window);
            Assert.AreSame(created[1], window.BindingScope);
            Assert.AreEqual(2, window.BindViewCount);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_绑定失败_释放作用域并落Failed() => UniTask.ToCoroutine(async () =>
        {
            var window = new LifecycleWindow { ThrowOnBind = true };
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, 0f),
                () => window);
            ProbeBindingScope scope = null;
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window)
                .WithBindingScopeFactory(() => scope = new ProbeBindingScope()).Build();

            var result = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(7));

            Assert.AreEqual(EUIErrorCode.LoadFailed, result.ErrorCode);
            Assert.IsFalse(service.HasWindow("lifecycle"));
            Assert.IsNotNull(scope);
            Assert.IsTrue(scope.IsDisposed);
            Assert.IsTrue(window.ScopeDisposedOnFailed);
            Assert.IsNull(window.BindingScope);
            Assert.AreEqual(EUIWindowState.Failed, window.Runtime.State);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_停放能力不足_保留原实例与视图() => UniTask.ToCoroutine(async () =>
        {
            var window = new LifecycleWindow { Required = EUIBackendCapability.DragDrop };
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, -1f),
                () => window);
            var full = new ProbeBackend("full", EUIBackendCapability.Window | EUIBackendCapability.DragDrop);
            var limited = new ProbeBackend("limited", EUIBackendCapability.Window);
            var service = new UIServiceBuilder()
                .WithBackend(new ProbeBackendFactory(full))
                .WithBackend(new ProbeBackendFactory(limited))
                .Build();

            var first = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(1),
                new UIOpenOptions("full"));
            await service.CloseAsync(first.WindowHandle);

            var rejected = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(2),
                new UIOpenOptions("limited"));
            Assert.AreEqual(EUIErrorCode.BackendCapabilityMissing, rejected.ErrorCode);
            Assert.IsFalse(service.HasWindow("lifecycle"));

            var restored = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(3),
                new UIOpenOptions("full"));
            Assert.IsTrue(restored.IsSuccess);
            Assert.AreSame(first.Window, restored.Window);
            Assert.AreSame(first.Window.View, restored.Window.View);
        });

        [UnityTest]
        public System.Collections.IEnumerator CloseAsync_关闭钩子异常_仍释放作用域并停放() => UniTask.ToCoroutine(async () =>
        {
            var window = new LifecycleWindow { ThrowOnClosing = true, ThrowOnParked = true };
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, -1f),
                () => window);
            var service = NewService();
            var open = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(1));

            await service.CloseAsync(open.WindowHandle);

            Assert.IsFalse(service.HasWindow("lifecycle"));
            Assert.AreEqual(EUIWindowState.Parked, window.Runtime.State);
            Assert.IsTrue(window.LastScope.IsDisposed);
            Assert.AreEqual(2, service.Diagnostics.HookFailureCount);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_失败钩子异常_不遮蔽结构化失败() => UniTask.ToCoroutine(async () =>
        {
            var window = new LifecycleWindow { ThrowOnBind = true, ThrowOnFailed = true };
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, 0f),
                () => window);
            var service = NewService();

            var result = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(1));

            Assert.AreEqual(EUIErrorCode.LoadFailed, result.ErrorCode);
            Assert.IsFalse(service.HasWindow("lifecycle"));
            Assert.IsTrue(window.LastScope.IsDisposed);
            Assert.AreEqual(EUIWindowState.Failed, window.Runtime.State);
            Assert.AreEqual(1, service.Diagnostics.HookFailureCount);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_装载失败_清理参数窗口并落Failed() => UniTask.ToCoroutine(async () =>
        {
            var backend = new UIFakeBackend(new UIFakeBackendDescriptor(EUIBackendCapability.Window))
            {
                NextLoadError = EUIErrorCode.LoadFailed
            };
            var window = new LifecycleWindow();
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, 0f),
                () => window);
            var service = new UIServiceBuilder().WithBackend(new UIFakeBackendFactory(backend)).Build();

            var result = await service.OpenAsync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(7));

            Assert.AreEqual(EUIErrorCode.LoadFailed, result.ErrorCode);
            Assert.IsFalse(service.HasWindow("lifecycle"));
            CollectionAssert.AreEqual(new[] { "args", "failed" }, window.Events);
            Assert.AreEqual(EUIWindowState.Failed, window.Runtime.State);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_动态路由_透传强类型参数() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, 0f),
                () => new LifecycleWindow());
            UIRouteRegistry.Register("lifecycle-route", typeof(LifecycleWindow), null, typeof(TestArgs));
            var service = NewService();

            var result = await service.OpenAsync(new UIOpenRequest<TestArgs>(
                "lifecycle-route", null, new TestArgs(42)));

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(42, ((LifecycleWindow)result.Window).Received.Value);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_动态路由_停放重开_刷新参数() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, -1f),
                () => new LifecycleWindow());
            UIRouteRegistry.Register("lifecycle-route", typeof(LifecycleWindow), null, typeof(TestArgs));
            var service = NewService();

            var first = await service.OpenAsync(new UIOpenRequest<TestArgs>(
                "lifecycle-route", null, new TestArgs(1)));
            await service.CloseAsync(first.WindowHandle);

            var second = await service.OpenAsync(new UIOpenRequest<TestArgs>(
                "lifecycle-route", null, new TestArgs(2)));

            Assert.IsTrue(second.IsSuccess);
            Assert.AreSame(first.Window, second.Window);
            Assert.AreEqual(2, ((LifecycleWindow)second.Window).Received.Value);
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_动态路由_参数类型不匹配_拒绝开窗() => UniTask.ToCoroutine(async () =>
        {
            UIRouteRegistry.Register("lifecycle-route", typeof(LifecycleWindow), null, typeof(TestArgs));
            var service = NewService();

            var result = await service.OpenAsync(new UIOpenRequest<OtherArgs>(
                "lifecycle-route", null, new OtherArgs(42)));

            Assert.AreEqual(EUIErrorCode.InvalidRequest, result.ErrorCode);
            Assert.IsFalse(service.HasWindow("lifecycle-route"));
        });

        [UnityTest]
        public System.Collections.IEnumerator OpenAsync_动态路由_使用请求显式后端() => UniTask.ToCoroutine(async () =>
        {
            var window = new LifecycleWindow { Required = EUIBackendCapability.DragDrop };
            UIWindowRegistry.Register(typeof(LifecycleWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, 0f),
                () => window);
            UIRouteRegistry.Register("lifecycle-route", typeof(LifecycleWindow), null, typeof(TestArgs));
            var service = new UIServiceBuilder()
                .WithBackend(new ProbeBackendFactory(new ProbeBackend("limited", EUIBackendCapability.Window)))
                .WithBackend(new ProbeBackendFactory(new ProbeBackend("full",
                    EUIBackendCapability.Window | EUIBackendCapability.DragDrop)))
                .Build();

            var rejected = await service.OpenAsync(new UIOpenRequest<TestArgs>(
                "lifecycle-route", "limited", new TestArgs(1)));
            Assert.AreEqual(EUIErrorCode.BackendCapabilityMissing, rejected.ErrorCode);

            var opened = await service.OpenAsync(new UIOpenRequest<TestArgs>(
                "lifecycle-route", "full", new TestArgs(2)));
            Assert.IsTrue(opened.IsSuccess);
            Assert.AreEqual(2, window.Received.Value);
        });

        [Test]
        public void ShowUISync_同步开窗_参数透传()
        {
            var service = NewService();

            var handle = service.ShowUISync<LifecycleWindow, TestArgs>("lifecycle", new TestArgs(9));

            Assert.IsTrue(handle.IsValid);
            var window = (LifecycleWindow)service.GetWindow("lifecycle");
            Assert.AreEqual(9, window.Received.Value);
        }

        private static UIService NewService()
        {
            return new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
        }

        private readonly struct TestArgs : IUIParameterSet
        {
            public TestArgs(int value)
            {
                Value = value;
            }

            public int Value { get; }
        }

        private readonly struct OtherArgs : IUIParameterSet
        {
            public OtherArgs(int value)
            {
                Value = value;
            }

            public int Value { get; }
        }

        private sealed class ProbeBackend : IUIBackend
        {
            private readonly IUIBackendDescriptor _descriptor;

            public ProbeBackend(string id, EUIBackendCapability capabilities)
            {
                _descriptor = new UIBackendDescriptor(id, id, capabilities, 0, 0);
            }

            public IUIBackendDescriptor Descriptor => _descriptor;

            public EUIErrorCode Initialize() => EUIErrorCode.None;

            public IUIHost CreateHost() => null;

            public UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct)
            {
                return UniTask.FromResult<IUIView>(new UIFakeView());
            }

            public bool IsInteractionBlocked { get; private set; }

            public void SetInteractionBlocked(bool isBlocked) { IsInteractionBlocked = isBlocked; }

            public void Shutdown()
            {
            }
        }

        private sealed class ProbeBackendFactory : IUIBackendFactory
        {
            private readonly IUIBackend _backend;

            public ProbeBackendFactory(IUIBackend backend)
            {
                _backend = backend;
            }

            public IUIBackend Create() => _backend;
        }

        private sealed class ProbeBindingScope : IBindingScope
        {
            public bool IsDisposed { get; private set; }
            public int BindingCount { get; private set; }

            public void Register(IDisposable binding)
            {
                if (binding != null)
                {
                    BindingCount++;
                }
            }

            public void Dispose()
            {
                IsDisposed = true;
            }
        }

        private sealed class LifecycleWindow : UIWindow, IUIWindow<TestArgs>
        {
            public readonly List<string> Events = new List<string>();

            public TestArgs Received { get; private set; }
            public IBindingScope LastScope { get; private set; }
            public int BindViewCount { get; private set; }
            public bool ThrowOnBind { get; set; }
            public bool ScopeDisposedOnParked { get; private set; }
            public bool ScopeDisposedOnDestroyed { get; private set; }
            public bool ScopeDisposedOnFailed { get; private set; }
            public EUIBackendCapability Required { get; set; }
            public bool ThrowOnClosing { get; set; }
            public bool ThrowOnParked { get; set; }
            public bool ThrowOnDestroyed { get; set; }
            public bool ThrowOnFailed { get; set; }

            public override EUIBackendCapability RequiredCapabilities => Required;

            public void SetArgs(TestArgs args)
            {
                Received = args;
                Events.Add("args");
            }

            public void OnViewReady(IUIView view)
            {
                Assert.IsNotNull(view);
                Events.Add("view");
            }

            public void BindView(IUIView view, IBindingScope scope)
            {
                Assert.IsNotNull(view);
                Assert.IsNotNull(scope);
                LastScope = scope;
                BindViewCount++;
                Events.Add("bind");
                if (ThrowOnBind)
                {
                    throw new InvalidOperationException("bind failed");
                }
            }

            public void OnOpened()
            {
                Events.Add("opened");
            }

            public void OnClosing()
            {
                if (ThrowOnClosing)
                {
                    throw new InvalidOperationException("closing failed");
                }

                Events.Add("closing");
            }

            public void OnParked()
            {
                ScopeDisposedOnParked = LastScope != null && LastScope.IsDisposed;
                if (ThrowOnParked)
                {
                    throw new InvalidOperationException("park failed");
                }

                Events.Add("parked");
            }

            public void OnDestroyed()
            {
                ScopeDisposedOnDestroyed = LastScope != null && LastScope.IsDisposed;
                if (ThrowOnDestroyed)
                {
                    throw new InvalidOperationException("destroy failed");
                }

                Events.Add("destroyed");
            }

            public void OnOpenFailed()
            {
                ScopeDisposedOnFailed = LastScope != null && LastScope.IsDisposed;
                if (ThrowOnFailed)
                {
                    throw new InvalidOperationException("failure hook failed");
                }

                Events.Add("failed");
            }
        }
    }
}
