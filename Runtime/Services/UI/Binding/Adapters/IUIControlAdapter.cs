namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 控件适配器：把具体后端控件接入绑定系统。
    /// </summary>
    /// <remarks>
    /// 适配器在绑定建立期创建；更新热路径经强类型泛型入口直写（见 <see cref="IUIControlAdapter{TControl}"/> 族与源生成访问器）。
    /// </remarks>
    public interface IUIControlAdapter
    {
    }

    /// <summary>
    /// 强类型控件适配器。
    /// </summary>
    /// <typeparam name="TControl">控件类型。</typeparam>
    public interface IUIControlAdapter<out TControl> : IUIControlAdapter where TControl : class
    {
        /// <summary>获取适配的控件实例。</summary>
        TControl Control { get; }
    }

    /// <summary>
    /// 控件适配器工厂：按目标控件创建适配器；适配器构造期创建，更新期无分配。
    /// </summary>
    public interface IUIControlAdapterFactory
    {
        /// <summary>
        /// 尝试为指定目标控件创建强类型适配器。
        /// </summary>
        /// <typeparam name="TControl">控件契约类型。</typeparam>
        /// <param name="target">目标控件。</param>
        /// <param name="adapter">创建的适配器；失败为 <c>null</c>。</param>
        /// <returns>创建成功时为真。</returns>
        bool TryCreate<TControl>(TControl target, out IUIControlAdapter adapter) where TControl : class;
    }
}
