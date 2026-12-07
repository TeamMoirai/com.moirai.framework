using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// 资源绑定扩展方法，提供声明式资源绑定 API。
    /// </summary>
    public static partial class AssetBindingExtension
    {
        #region 私有方法 [PRIVATE METHODS]

        /// <summary>
        /// 取当前资源服务与其绑定登记。
        /// </summary>
        /// <remarks>门面读面自带版本化缓存与懒装配，世界未就绪时按同一口径判红。</remarks>
        /// <param name="handler">当前资源服务契约。</param>
        /// <param name="bindings">当前绑定登记；服务未绑定登记时为 <c>null</c>。</param>
        /// <returns>两者均可用返回 <c>true</c>。</returns>
        private static bool TryGetAssetService(out IAssetService handler, out IAssetBindingRegistry bindings)
        {
            handler = AssetService.Handler;
            bindings = handler != null ? handler.Bindings : null;
            return handler != null && bindings != null;
        }

        /// <summary>
        /// 发起即忘的绑定：不等待结果，但抛出必须落日志。
        /// </summary>
        /// <remarks>裸 <c>Forget()</c> 会静默吞掉异常（含后端不支持某条异步绑定时抛出的 <c>GameException</c>），使缺陷不可观测。</remarks>
        private static void FireAndForget(UniTask<EAssetBindStatus> bind)
        {
            bind.Forget(exception => LogUtility.Error(exception));
        }

        #endregion
    }
}
