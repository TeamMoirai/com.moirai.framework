using System;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Widgets
{
    /// <summary>
    /// 子视图基类：框架唯一的“窗口内子视图”概念——进窗口栈的是窗口，其余一律是 Widget。
    /// </summary>
    /// <remarks>
    /// 生命周期：创建（<see cref="OnCreated"/>）→ 激活/停用（<see cref="OnActivated"/>/<see cref="OnDeactivated"/>）→ 销毁（ <br />
    /// <see cref="OnDisposed"/>）。 <br />
    /// 不进窗口栈、不自持 Canvas、不参与深度合成与导航；父级销毁即级联取消并释放全部子 Widget。 <br />
    /// 实例进池/复用属后续列表数据层范围，本层只保证销毁幂等与异步操作的寿命令牌。
    /// </remarks>
    public abstract class UIWidget : IDisposable
    {
        /// <summary>子 Widget 树；首次访问时按本 Widget 的视图根与寿命令牌创建。</summary>
        private UIWidgetTree _children;

        /// <summary>获取模板标识（装载时由所属树注入）。</summary>
        public string TemplateId { get; private set; }

        /// <summary>获取后端视图句柄；未挂接时为 <c>null</c>。</summary>
        public IUIWidgetView View { get; private set; }

        /// <summary>获取子视图上下文；未挂接时为 <c>null</c>。</summary>
        public UIWidgetContext Context { get; private set; }

        /// <summary>获取是否处于激活态；停用不等于销毁。</summary>
        public bool IsActive { get; private set; }

        /// <summary>获取是否已销毁。</summary>
        public bool IsDisposed { get; private set; }

        /// <summary>获取子 Widget 树：挂在视图根下，寿命令牌随本 Widget 上下文；销毁本 Widget 时级联释放。</summary>
        /// <exception cref="InvalidOperationException">未挂接后端视图即访问。</exception>
        public UIWidgetTree Children
        {
            get
            {
                if (_children != null)
                {
                    return _children;
                }

                if (Context == null)
                {
                    throw new InvalidOperationException("UIWIDGET: 未挂接的 Widget 不能创建子视图树。");
                }

                _children = new UIWidgetTree(Context.Host, View?.Root, Context.UI, Context.LifetimeToken,
                    this);
                return _children;
            }
        }

        /// <summary>
        /// 挂接后端视图与上下文；由所属树在创建成功后调用一次。
        /// </summary>
        /// <param name="context">子视图上下文。</param>
        /// <param name="view">后端视图。</param>
        /// <param name="templateId">模板标识。</param>
        internal void Attach(UIWidgetContext context, IUIWidgetView view, string templateId)
        {
            if (Context != null)
            {
                throw new InvalidOperationException("UIWIDGET: Widget 已挂接，不能重复挂接。");
            }

            Context = context ?? throw new ArgumentNullException(nameof(context));
            View = view ?? throw new ArgumentNullException(nameof(view));
            TemplateId = templateId;
            OnCreated();
        }

        /// <summary>
        /// 激活子视图：显示并回调 <see cref="OnActivated"/>；已销毁时为空操作。
        /// </summary>
        public void Activate()
        {
            if (IsDisposed)
            {
                return;
            }

            View?.SetActive(true);
            if (IsActive)
            {
                return;
            }

            IsActive = true;
            OnActivated();
        }

        /// <summary>
        /// 停用子视图：隐藏并回调 <see cref="OnDeactivated"/>；已销毁时为空操作。
        /// </summary>
        public void Deactivate()
        {
            if (IsDisposed)
            {
                return;
            }

            View?.SetActive(false);
            if (!IsActive)
            {
                return;
            }

            IsActive = false;
            OnDeactivated();
        }

        /// <summary>
        /// 销毁子视图：先级联释放子 Widget，再销毁视图并回调 <see cref="OnDisposed"/>；幂等。
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;
            IsActive = false;
            _children?.Dispose();
            _children = null;
            View?.Destroy();
            View = null;
            OnDisposed();
        }

        /// <summary>
        /// 视图创建完成、尚未激活时调用。
        /// </summary>
        protected virtual void OnCreated()
        {
        }

        /// <summary>
        /// 子视图由停用转激活时调用。
        /// </summary>
        protected virtual void OnActivated()
        {
        }

        /// <summary>
        /// 子视图由激活转停用时调用。
        /// </summary>
        protected virtual void OnDeactivated()
        {
        }

        /// <summary>
        /// 视图销毁前（子 Widget 已释放）调用；用于解绑与清理业务订阅。
        /// </summary>
        protected virtual void OnDisposed()
        {
        }
    }
}
