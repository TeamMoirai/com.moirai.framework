namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 后端接收服务级 UI 层：所有 UI 宿主对象与视图预制体统一到该层。
    /// </summary>
    /// <remarks>
    /// 由 <c>UIServiceSettings.UILayer</c> 统一配置，服务在后端 <c>Initialize</c> 前下发。<br />
    /// 该层须被 UI 相机 <c>cullingMask</c> 包含，否则界面不渲染。
    /// </remarks>
    public interface IUILayerAware
    {
        /// <summary>
        /// 设置 UI 层（0-31）；须在 Initialize 前调用。
        /// </summary>
        /// <param name="layer">层索引。</param>
        void SetUILayer(int layer);
    }
}
