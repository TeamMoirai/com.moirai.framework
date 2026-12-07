using Moirai.Atropos;

namespace ExternalHost.Sample
{
    /// <summary>
    /// 外部 asmdef 宿主样例：模拟「游戏工程自定义服务」在无框架 InternalsVisibleTo 的程序集里使用 <c>[ProviderHandlerHost]</c>。
    /// </summary>
    /// <remarks>
    /// 本程序集不在框架 IVT 名单里——生成代码直呼的框架面（<c>AppServiceCache</c>、<c>GameServices.SetAppServiceForTests</c>、 <br />
    /// <c>EnsureFacadeAssemblyAllowed</c>、<c>HandlerBase.InitializationLock</c>、<c>FrameworkHandler.Internal_Init/Internal_Shutdown</c>） <br />
    /// 均为 public，生成装配面在本程序集正常工作；本样例常驻编译 + 行为用例是「外部宿主不依赖框架内编译」的门禁； <br />
    /// 服务契约（接口）与类契约（工具处理器）两族宿主各一枚，覆盖生成器两族发射形状。
    /// </remarks>
    public interface ISampleMagicService : IService
    {
        /// <summary>服务是否就绪（默认实现恒真）。</summary>
        bool IsActive { get; }
    }

    /// <summary>
    /// 样例默认服务后端：ServiceBase 派生，绑定即注册进容器。
    /// </summary>
    public sealed class SampleMagicDefaultHandler : ServiceBase, ISampleMagicService
    {
        /// <inheritdoc />
        public bool IsActive => true;
    }

    /// <summary>
    /// 样例服务契约宿主：接口契约 + 声明默认后端，走容器懒装配链。
    /// </summary>
    [ProviderHandlerHost(typeof(ISampleMagicService), typeof(SampleMagicDefaultHandler))]
    public static partial class SampleMagicService
    {
    }

    /// <summary>
    /// 样例工具处理器：FrameworkHandler 派生，直驱生命周期、不进容器。
    /// </summary>
    public sealed class SampleToolHandler : FrameworkHandler
    {
        /// <summary>OnInit 次数（直驱装配路径行为自证）。</summary>
        internal int InitCount { get; private set; }

        /// <summary>OnShutdown 次数（直驱关停路径行为自证）。</summary>
        internal int ShutdownCount { get; private set; }

        /// <inheritdoc />
        protected override void OnInit() => InitCount++;

        /// <inheritdoc />
        protected override void OnShutdown() => ShutdownCount++;
    }

    /// <summary>
    /// 样例类契约宿主：类契约 + 声明默认后端，走静态槽懒加载链。
    /// </summary>
    [ProviderHandlerHost(typeof(SampleToolHandler), typeof(SampleToolHandler))]
    public static partial class SampleToolHost
    {
    }
}
