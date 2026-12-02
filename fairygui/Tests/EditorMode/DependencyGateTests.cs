using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.FairyGUI.Tests.EditorMode
{
    /// <summary>
    /// 依赖门禁测试：FairyGUI 官方运行库不随包分发；探测不可用时后端必须返回结构化失败，且不引用 UGUI。
    /// </summary>
    public sealed class DependencyGateTests
    {
        [SetUp]
        public void SetUp()
        {
            FairyGUIBackend.ResetForTests();
        }

        [Test]
        public void FairyGUI_读取程序集引用_不含UGUI()
        {
            var references = typeof(FairyGUIBackend).Assembly.GetReferencedAssemblies();
            var names = new System.Collections.Generic.List<string>();
            foreach (var reference in references)
            {
                names.Add(reference.Name);
            }

            Assert.IsFalse(names.Contains("UnityEngine.UI"), "Moirai.Atropos.UI.FairyGUI 不得引用 UGUI 程序集。");
        }

        [Test]
        public void Initialize_探测不可用_返回BackendUnavailable()
        {
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor(), new UnavailableProbe());
            var errorCode = backend.Initialize();

            Assert.AreEqual(EUIErrorCode.BackendUnavailable, errorCode);
        }

        [Test]
        public void Initialize_探测可用_宿主未实现仍返回BackendUnavailable()
        {
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor(), new AvailableProbe());
            var errorCode = backend.Initialize();

            Assert.AreEqual(EUIErrorCode.BackendUnavailable, errorCode);
        }

        [Test]
        public void Descriptor_宿主未实现_不声明能力()
        {
            var descriptor = new FairyGUIBackendDescriptor();

            Assert.AreEqual(EUIBackendCapability.None, descriptor.Capabilities);
        }

        [Test]
        public void 探测结果_缓存不进每帧路径()
        {
            var probe = new CountingProbe();
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor(), probe);

            backend.Initialize();
            backend.Initialize();
            backend.Initialize();

            Assert.LessOrEqual(probe.QueryCount, 1, "探测结果应缓存，不重复查询。");
        }

        [Test]
        public void CreateHost_未初始化_返回BackendUnavailable失败()
        {
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor(), new UnavailableProbe());
            var host = backend.CreateHost();

            Assert.IsNull(host, "探测不可用时不得创建宿主。");
        }

        [Test]
        public void CreateHost_探测可用_宿主未实现仍返回空()
        {
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor(), new AvailableProbe());

            var host = backend.CreateHost();

            Assert.IsNull(host);
        }

        [Test]
        public void LoadView_探测可用_返回结构化失败()
        {
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor(), new AvailableProbe());

            var error = Assert.Throws<UIException>(() => backend.LoadViewAsync(
                new UIViewLoadRequest("window", "fairygui", "view"), default));

            Assert.AreEqual(EUIErrorCode.BackendUnavailable, error.ErrorCode);
        }

        /// <summary>不可用探针。</summary>
        private sealed class UnavailableProbe : IFairyGUIRuntimeProbe
        {
            public bool IsAvailable => false;
        }

        /// <summary>可用探针。</summary>
        private sealed class AvailableProbe : IFairyGUIRuntimeProbe
        {
            public bool IsAvailable => true;
        }

        /// <summary>计数探针。</summary>
        private sealed class CountingProbe : IFairyGUIRuntimeProbe
        {
            /// <summary>查询计数。</summary>
            public int QueryCount { get; private set; }

            public bool IsAvailable
            {
                get
                {
                    QueryCount++;
                    return true;
                }
            }
        }
    }
}
