using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.FairyGUI.Controls;
using UnityEngine;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// FairyGUI · MVP 示例：登录窗。
    /// </summary>
    /// <remarks>
    /// 与 UGUI MVP 示例共用 <see cref="LoginModel"/> 与 <see cref="LoginPresenter"/>：
    /// 视图只把 FairyGUI 控件适配成框架控件契约，校验、防重入与模拟认证仍留在纯 C# Presenter。
    /// 这是 MVP 适合"表现逻辑复杂、需要脱离引擎单测"的典型场景。
    /// </remarks>
    [Window(EUILayer.Popup, fromResources: true, cacheTimeToDestroy: -1f)]
    public sealed class FairyGUILoginWindow : FairyGUISampleWindow
    {
        /// <summary>账号输入适配器。</summary>
        private IInputView _accountInput;

        /// <summary>密码输入适配器。</summary>
        private IInputView _passwordInput;

        /// <summary>提交按钮适配器。</summary>
        private IButtonView _submitButton;

        /// <summary>消息文本适配器。</summary>
        private ITextView _messageLabel;

        /// <summary>登录 Presenter；窗口停放与销毁时释放。</summary>
        private LoginPresenter _presenter;

        /// <inheritdoc />
        protected override string SampleTitle => "FairyGUI · MVP 登录";

        /// <inheritdoc />
        protected override void BuildContent()
        {
            AddLabel("账号", 24f, 82f);
            _accountInput = new FairyGUIInputView(AddInput(string.Empty, 130f, 78f));

            AddLabel("密码", 24f, 134f);
            _passwordInput = new FairyGUIInputView(AddInput(string.Empty, 130f, 130f));

            _submitButton = new FairyGUIButtonView(AddButton("登录", 130f, 178f));
            _messageLabel = new FairyGUITextView(AddLabel("请输入账号密码。", 24f, 240f));
            AddLabel("模拟账号 moirai / 密码 123456", 130f, 278f, 12,
                new Color(0.55f, 0.62f, 0.72f));
        }

        /// <inheritdoc />
        /// <remarks>MVP 不消费绑定作用域：Presenter 自管订阅生命周期。</remarks>
        public override void BindView(IUIView view, IBindingScope scope)
        {
        }

        /// <inheritdoc />
        /// <remarks>开窗与停放复用都会进入本钩子；Presenter 随每次开启重建。</remarks>
        public override void OnOpened()
        {
            _presenter ??= new LoginPresenter(new LoginModel(),
                _accountInput, _passwordInput, _submitButton, _messageLabel, CloseSelf);
        }

        /// <inheritdoc />
        public override void OnParked()
        {
            ReleasePresenter();
        }

        /// <inheritdoc />
        public override void OnDestroyed()
        {
            ReleasePresenter();
            _accountInput = null;
            _passwordInput = null;
            _submitButton = null;
            _messageLabel = null;
            base.OnDestroyed();
        }

        /// <inheritdoc />
        public override void OnOpenFailed()
        {
            ReleasePresenter();
            base.OnOpenFailed();
        }

        /// <summary>
        /// 释放 Presenter 并置空。
        /// </summary>
        private void ReleasePresenter()
        {
            _presenter?.Dispose();
            _presenter = null;
        }
    }
}
