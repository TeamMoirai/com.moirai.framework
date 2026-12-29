using System;
using System.Threading;
using Moirai.Atropos;
using NUnit.Framework;

namespace Kernel.FrameworkSettings
{
    /// <summary>
    /// 探针契约：仅继承 <see cref="FrameworkHandler"/>，不关联任何生产处理器契约。
    /// </summary>
    /// <remarks>
    /// 下拉候选按 <c>[ProviderDropdown]</c> 字段声明的类型收非抽象派生类，而本包没有一处以 <see cref="FrameworkHandler"/> 为基类 <br />
    /// （字段基座分两档：具体家族基座与服务契约接口，见 <c>Runtime/Kernel/GameApp/GameAppSettings.cs</c>）； <br />
    /// 本类型自身抽象，另有 <c>ProviderCatalogIndex.CompiledCandidates</c> 按装配名排除测试装配这一层筛选项。
    /// </remarks>
    internal abstract class ProbeHandler : FrameworkHandler
    {
        internal Action InitAction { get; set; }
        internal Action ShutdownAction { get; set; }
        internal int InitCount { get; private set; }
        internal int ShutdownCount { get; private set; }

        /// <inheritdoc />
        protected override void OnInit()
        {
            InitCount++;
            InitAction?.Invoke();
        }

        /// <inheritdoc />
        protected override void OnShutdown()
        {
            ShutdownCount++;
            ShutdownAction?.Invoke();
        }
    }

    /// <summary>
    /// 声明默认的探针实现。
    /// </summary>
    internal sealed class ProbeDeclaredDefaultHandler : ProbeHandler
    {
    }

    /// <summary>
    /// 探针宿主：声明默认 + settings 来源回空，复刻「settings 优先 / 声明默认兜底」生产形状。
    /// </summary>
    [ProviderHandlerHost(typeof(ProbeHandler), typeof(ProbeDeclaredDefaultHandler))]
    internal static partial class ProbeHost
    {
        internal static Func<ProbeHandler> SettingsFactory { get; set; }

        private static ProbeHandler GetHandlerFromSettings() => SettingsFactory?.Invoke();

        internal static ProbeHandler RequireReadyHandler() => RequireHandler();
    }

    /// <summary>
    /// 仅 settings 来源的探针宿主，用于验证不带默认工厂的初始化路径。
    /// </summary>
    [ProviderHandlerHost(typeof(ProbeHandler))]
    internal static partial class ProbeSettingsOnlyHost
    {
        internal static Func<ProbeHandler> SettingsFactory { get; set; }

        private static ProbeHandler GetHandlerFromSettings() => SettingsFactory?.Invoke();
    }

    /// <summary>
    /// ProviderHandlerHost 声明默认处理器的行为契约：生成器生成的 <c>CreateDefaultHandler</c> 实例化声明类型，且懒加载在 settings 空档时回退到它。
    /// </summary>
    /// <remarks>探针宿主住测试程序集，生成的工厂与接缝同程序集可见，无需 InternalsVisibleTo。</remarks>
    [TestFixture]
    public sealed class ProviderHandlerHostDefaultFactoryTests
    {
        private const int WAIT_TIMEOUT_MS = 5000;

        /// <summary>
        /// 断言探针槽与工厂没有跨用例残留。
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            Assert.IsNull(ProbeHost.Internal_PeekHandler(), "上个用例未还原探针槽");
            Assert.IsNull(ProbeHost.SettingsFactory, "上个用例未还原工厂");
            Assert.IsNull(ProbeSettingsOnlyHost.Internal_PeekHandler());
            Assert.IsNull(ProbeSettingsOnlyHost.SettingsFactory);
        }

        /// <summary>
        /// 关闭探针并无条件还原静态槽与工厂。
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            try
            {
                try
                {
                    ProbeHost.Internal_PeekHandler()?.Internal_Shutdown();
                }
                finally
                {
                    ProbeSettingsOnlyHost.Internal_PeekHandler()?.Internal_Shutdown();
                }
            }
            finally
            {
                ProbeHost.Internal_UseHandler(null);
                ProbeHost.SettingsFactory = null;
                ProbeSettingsOnlyHost.Internal_UseHandler(null);
                ProbeSettingsOnlyHost.SettingsFactory = null;
            }
        }

        /// <summary>
        /// 生成的兜底工厂必须实例化声明默认类型。
        /// </summary>
        [Test]
        public void CreateDefaultHandler_DeclaredDefault_InstantiatesDeclaredType()
        {
            ProbeHandler created = ProbeHost.CreateDefaultHandler();

            Assert.IsInstanceOf<ProbeDeclaredDefaultHandler>(created, "兜底工厂应实例化 [ProviderHandlerHost] 声明的默认处理器");
            Assert.IsFalse(created.IsInitialized, "工厂只创建不初始化，初始化由懒加载链路负责");
        }

        /// <summary>
        /// settings 来源返回 null 时懒加载回退到声明默认，初始化成功后就位。
        /// </summary>
        [Test]
        public void Handler_SettingsSourceNull_FallsBackToDeclaredDefault()
        {
            ProbeHandler resolved = ProbeHost.Handler;

            Assert.IsInstanceOf<ProbeDeclaredDefaultHandler>(resolved, "settings 空档应回退到声明默认");
            Assert.IsTrue(ProbeHost.IsValid);
            Assert.IsTrue(resolved.IsInitialized, "懒加载返回时应完成 Internal_Init");
            Assert.AreSame(resolved, ProbeHost.Handler, "已就位处理器应稳定复用，不重复实例化");
        }










        private static void AssertFailure<T>(TestDelegate action, string message) where T : Exception
        {
            Exception caught = Assert.Catch(action);
            while (caught != null)
            {
                if (caught is T && caught.Message.Contains(message)) return;
                caught = caught.InnerException;
            }
            Assert.Fail($"应抛出包含 '{message}' 的 {typeof(T).Name}");
        }
    }
}
