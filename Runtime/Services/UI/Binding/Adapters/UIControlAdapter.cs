namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 强类型控件适配器默认包装：把契约实现接入适配器体系。
    /// </summary>
    /// <typeparam name="TControl">控件契约类型。</typeparam>
    public sealed class UIControlAdapter<TControl> : IUIControlAdapter<TControl> where TControl : class
    {
        /// <summary>适配的控件实例。</summary>
        private readonly TControl _control;

        /// <summary>
        /// 构造控件适配器包装。
        /// </summary>
        /// <param name="control">控件契约实现。</param>
        public UIControlAdapter(TControl control)
        {
            _control = control;
        }

        /// <inheritdoc />
        public TControl Control => _control;
    }
}
