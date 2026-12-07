namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 子视图（Widget）后端视图句柄：只承载挂载根、显隐与销毁，深度与安全区由父窗口负责。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="IUIView"/> 的区别：Widget 不进窗口栈、不参与深度合成、不自持 Canvas 与转场；
    /// 根对象类型由后端决定（UGUI 为 <c>GameObject</c>，UITK 为 <c>VisualElement</c>），Core 只按 <c>object</c> 传递。
    /// </remarks>
    public interface IUIWidgetView
    {
        /// <summary>获取挂载根对象；子 Widget 默认挂到它下面。</summary>
        object Root { get; }

        /// <summary>
        /// 设置显隐：激活/停用整棵子树。
        /// </summary>
        /// <param name="active">是否激活。</param>
        void SetActive(bool active);

        /// <summary>
        /// 销毁视图并释放后端实例；幂等。
        /// </summary>
        void Destroy();
    }
}
