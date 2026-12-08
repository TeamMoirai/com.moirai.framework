namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 后端窗口宿主，承载视图挂载与安全区、屏幕适配。
    /// </summary>
    public interface IUIHost
    {
        /// <summary>
        /// 应用宿主级安全区边距。
        /// </summary>
        /// <param name="left">左侧安全边距。</param>
        /// <param name="top">顶部安全边距。</param>
        /// <param name="right">右侧安全边距。</param>
        /// <param name="bottom">底部安全边距。</param>
        void ApplySafeArea(float left, float top, float right, float bottom);
    }
}
