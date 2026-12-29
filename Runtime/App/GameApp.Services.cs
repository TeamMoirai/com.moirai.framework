using System;
using Moirai.Atropos.Asset;
using Moirai.Atropos.Audio;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Debugger;
using Moirai.Atropos.Input;
using Moirai.Atropos.Localization;
using Moirai.Atropos.ObjectPool;
using Moirai.Atropos.Procedure;
using Moirai.Atropos.Save;
using Moirai.Atropos.Scene;
using Moirai.Atropos.Timer;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos
{
    /// <summary>
    /// 用户面服务入口：返回契约接口的薄访问器，缓存由 <see cref="AppServiceCache{T}"/> 按容器绑定版本维护。
    /// </summary>
    /// <remarks>
    /// 本文件位于应用层，是框架内唯一引用全部服务契约的位置；Kernel 不感知 Services。 <br />
    /// 访问器只读已绑定服务，不触发懒装配：服务由组合根在启动期统一装配并校验依赖图。 <br />
    /// 未注册、世界未初始化或世界关闭中时 <see cref="Get{T}"/> 抛 <see cref="InvalidOperationException"/>； <br />
    /// 需要容错读取的边界代码使用 <see cref="TryGet{T}"/> 或 <see cref="IsAvailable{T}"/>。
    /// </remarks>
    public partial class GameApp
    {
        #region 服务访问 [SERVICE ACCESS]

        /// <summary>定时器服务。</summary>
        public static ITimerService Timer => Get<ITimerService>();

        /// <summary>音频服务。</summary>
        public static IAudioService Audio => Get<IAudioService>();

        /// <summary>资源服务。</summary>
        public static IAssetService Asset => Get<IAssetService>();

        /// <summary>UI 服务。</summary>
        public static IUIService UI => Get<IUIService>();

        /// <summary>场景服务。</summary>
        public static ISceneService Scene => Get<ISceneService>();

        /// <summary>GameObject 对象池服务。</summary>
        public static IObjectPoolService ObjectPool => Get<IObjectPoolService>();

        /// <summary>流程服务。</summary>
        public static IProcedureService Procedure => Get<IProcedureService>();

        /// <summary>本地化服务。</summary>
        public static ILocalizationService Localization => Get<ILocalizationService>();

        /// <summary>输入服务。</summary>
        public static IInputService Input => Get<IInputService>();

        /// <summary>存档服务。</summary>
        public static ISaveService Save => Get<ISaveService>();

        /// <summary>配置表服务。</summary>
        public static IConfigTableService ConfigTable => Get<IConfigTableService>();

        /// <summary>调试器服务。</summary>
        public static IDebuggerService Debugger => Get<IDebuggerService>();

        /// <summary>
        /// 取当前绑定的服务；未注册、世界未初始化或关闭中抛 <see cref="InvalidOperationException"/>。
        /// </summary>
        /// <typeparam name="T">服务契约类型。</typeparam>
        /// <returns>当前绑定的服务实例。</returns>
        public static T Get<T>() where T : class
        {
            T service = AppServiceCache<T>.GetOrNull();
            if (service != null) return service;

            throw new InvalidOperationException(
                $"GameApp: service '{typeof(T).FullName}' is not available. " +
                "The service world is not booted, is shutting down, or the service was not registered by the composition root.");
        }

        /// <summary>
        /// 尝试取当前绑定的服务；未就绪时返回 <c>false</c> 且不抛异常。
        /// </summary>
        /// <typeparam name="T">服务契约类型。</typeparam>
        /// <param name="service">取到的服务；未就绪时为 <c>null</c>。</param>
        /// <returns>服务可用返回 <c>true</c>。</returns>
        public static bool TryGet<T>(out T service) where T : class
        {
            service = AppServiceCache<T>.GetOrNull();
            return service != null;
        }

        /// <summary>
        /// 判断服务当前是否可用（只读缓存，不触发装配）。
        /// </summary>
        /// <typeparam name="T">服务契约类型。</typeparam>
        /// <returns>可用返回 <c>true</c>。</returns>
        public static bool IsAvailable<T>() where T : class => AppServiceCache<T>.GetOrNull() != null;

        #endregion
    }
}
