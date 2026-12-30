using System;
using System.Runtime.CompilerServices;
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
    /// 需要容错读取的边界代码使用 <see cref="TryGet{T}"/> 或 <see cref="IsAvailable{T}"/>。 <br />
    /// 例外：<see cref="Asset"/> 在编辑器非播放态且服务世界未关闭、但无 App 绑定时返回只读直读兜底实例，
    /// 使预览与编辑器工具可统一调用 <c>GameApp.Asset.TryLoadAsset*</c> 而无需判断播放态或写 <c>#if UNITY_EDITOR</c>；
    /// 其余服务与运行期仍保持 fail-fast。
    /// </remarks>
    public partial class GameApp
    {
        #region 服务访问 [SERVICE ACCESS]

        /// <summary>定时器服务。</summary>
        public static ITimerService Timer =>
            AppServiceCache<ITimerService>.GetOrNull() ?? ThrowUnavailable<ITimerService>();

        /// <summary>音频服务。</summary>
        public static IAudioService Audio =>
            AppServiceCache<IAudioService>.GetOrNull() ?? ThrowUnavailable<IAudioService>();

        /// <summary>
        /// 资源服务：编辑器非播放态未绑定时返回只读直读兜底，取用族经 <c>AssetServiceExtensions</c>
        /// 自动分流到 <c>AssetDatabase</c>；运行期与服务世界关闭中仍 fail-fast。
        /// </summary>
        public static IAssetService Asset =>
            AppServiceCache<IAssetService>.GetOrNull()
            ?? GetEditorAssetDirectReadFallback()
            ?? ThrowUnavailable<IAssetService>();

        /// <summary>UI 服务。</summary>
        public static IUIService UI =>
            AppServiceCache<IUIService>.GetOrNull() ?? ThrowUnavailable<IUIService>();

        /// <summary>场景服务。</summary>
        public static ISceneService Scene =>
            AppServiceCache<ISceneService>.GetOrNull() ?? ThrowUnavailable<ISceneService>();

        /// <summary>GameObject 对象池服务。</summary>
        public static IObjectPoolService ObjectPool =>
            AppServiceCache<IObjectPoolService>.GetOrNull() ?? ThrowUnavailable<IObjectPoolService>();

        /// <summary>流程服务。</summary>
        public static IProcedureService Procedure =>
            AppServiceCache<IProcedureService>.GetOrNull() ?? ThrowUnavailable<IProcedureService>();

        /// <summary>本地化服务。</summary>
        public static ILocalizationService Localization =>
            AppServiceCache<ILocalizationService>.GetOrNull() ?? ThrowUnavailable<ILocalizationService>();

        /// <summary>输入服务。</summary>
        public static IInputService Input =>
            AppServiceCache<IInputService>.GetOrNull() ?? ThrowUnavailable<IInputService>();

        /// <summary>存档服务。</summary>
        public static ISaveService Save =>
            AppServiceCache<ISaveService>.GetOrNull() ?? ThrowUnavailable<ISaveService>();

        /// <summary>配置表服务。</summary>
        public static IConfigTableService ConfigTable =>
            AppServiceCache<IConfigTableService>.GetOrNull() ?? ThrowUnavailable<IConfigTableService>();

        /// <summary>调试器服务。</summary>
        public static IDebuggerService Debugger =>
            AppServiceCache<IDebuggerService>.GetOrNull() ?? ThrowUnavailable<IDebuggerService>();

        /// <summary>
        /// 取当前绑定的服务；未注册、世界未初始化或关闭中抛 <see cref="InvalidOperationException"/>。
        /// </summary>
        /// <typeparam name="T">服务契约类型。</typeparam>
        /// <returns>当前绑定的服务实例。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T Get<T>() where T : class =>
            AppServiceCache<T>.GetOrNull() ?? ThrowUnavailable<T>();

        /// <summary>
        /// 尝试取当前绑定的服务；未就绪时返回 <c>false</c> 且不抛异常。
        /// </summary>
        /// <typeparam name="T">服务契约类型。</typeparam>
        /// <param name="service">取到的服务；未就绪时为 <c>null</c>。</param>
        /// <returns>服务可用返回 <c>true</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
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
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsAvailable<T>() where T : class => AppServiceCache<T>.GetOrNull() != null;

        /// <summary>
        /// 编辑态直读兜底：仅在非播放态、服务世界未关闭且无 App 绑定时启用。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static IAssetService GetEditorAssetDirectReadFallback()
        {
#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable && !GameServices.IsDefaultWorldShuttingDown)
            {
                return EditorAssetDirectReadFallback.Instance;
            }
#endif
            return null;
        }

        /// <summary>
        /// 未就绪抛错（冷路径）：独立方法避免异常构造与字符串插值撑大热路径内联体。
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static T ThrowUnavailable<T>() where T : class =>
            throw new InvalidOperationException(
                $"GameApp: service '{typeof(T).FullName}' is not available. " +
                "The service world is not booted, is shutting down, or the service was not registered by the composition root.");

        #endregion
    }
}
