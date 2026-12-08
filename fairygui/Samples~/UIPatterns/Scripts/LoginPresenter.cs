using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// MVP · Presenter：把视图事件转成模型调用、把模型结果写回视图。
    /// </summary>
    /// <remarks>
    /// 只依赖框架控件契约接口（<see cref="IInputView"/>/<see cref="IButtonView"/>/<see cref="ITextView"/>），
    /// 不触碰 Unity 组件类型；测试时注入假控件即可驱动全流程。
    /// </remarks>
    public sealed class LoginPresenter : IDisposable
    {
        private readonly LoginModel _model;
        private readonly IInputView _accountInput;
        private readonly IInputView _passwordInput;
        private readonly IButtonView _submitButton;
        private readonly ITextView _messageLabel;
        private readonly Action _onLoginSuccess;
        private readonly CancellationTokenSource _cancellation = new();
        private readonly Action _onClick;
        private bool _isSubmitting;
        private bool _isDisposed;

        /// <summary>
        /// 构造登录 Presenter 并接线提交按钮。
        /// </summary>
        /// <param name="model">登录模型。</param>
        /// <param name="accountInput">账号输入控件。</param>
        /// <param name="passwordInput">密码输入控件。</param>
        /// <param name="submitButton">提交按钮。</param>
        /// <param name="messageLabel">状态消息文本。</param>
        /// <param name="onLoginSuccess">登录成功回调（由视图层决定后续跳转）。</param>
        public LoginPresenter(LoginModel model, IInputView accountInput, IInputView passwordInput,
            IButtonView submitButton, ITextView messageLabel, Action onLoginSuccess)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _accountInput = accountInput ?? throw new ArgumentNullException(nameof(accountInput));
            _passwordInput = passwordInput ?? throw new ArgumentNullException(nameof(passwordInput));
            _submitButton = submitButton ?? throw new ArgumentNullException(nameof(submitButton));
            _messageLabel = messageLabel ?? throw new ArgumentNullException(nameof(messageLabel));
            _onLoginSuccess = onLoginSuccess;
            _onClick = OnSubmitClicked;
            _submitButton.AddClickListener(_onClick);
        }

        /// <summary>
        /// 解除按钮订阅并取消在途认证。
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _submitButton.RemoveClickListener(_onClick);
            _cancellation.Cancel();
            _cancellation.Dispose();
        }

        /// <summary>
        /// 提交入口：本地校验 → 异步认证 → 结果写回视图。
        /// </summary>
        private void OnSubmitClicked()
        {
            if (_isSubmitting || _isDisposed)
            {
                return;
            }

            var account = _accountInput.Value;
            var password = _passwordInput.Value;
            var validateResult = _model.Validate(account, password);
            if (validateResult != ELoginResult.Success)
            {
                _messageLabel.SetText(GetValidateMessage(validateResult));
                return;
            }

            SubmitAsync(account, password).Forget();
        }

        /// <summary>
        /// 执行认证并防重入：按钮置灰、提示进行中，结束后恢复。
        /// </summary>
        /// <param name="account">账号。</param>
        /// <param name="password">密码。</param>
        private async UniTaskVoid SubmitAsync(string account, string password)
        {
            _isSubmitting = true;
            _submitButton.IsInteractable = false;
            _messageLabel.SetText("登录中…");
            try
            {
                var result = await _model.AuthAsync(account, password, _cancellation.Token);
                if (_isDisposed)
                {
                    return;
                }

                if (result == ELoginResult.Success)
                {
                    _messageLabel.SetText("登录成功！");
                    _onLoginSuccess?.Invoke();
                    return;
                }

                _messageLabel.SetText(result == ELoginResult.AuthFailed ? "账号或密码错误。" : "登录已取消。");
            }
            finally
            {
                _isSubmitting = false;
                if (!_isDisposed)
                {
                    _submitButton.IsInteractable = true;
                }
            }
        }

        /// <summary>
        /// 取校验失败的提示文案。
        /// </summary>
        /// <param name="result">校验结果。</param>
        /// <returns>提示文案。</returns>
        private static string GetValidateMessage(ELoginResult result)
        {
            return result switch
            {
                ELoginResult.InvalidAccount => "账号至少 4 个字符。",
                ELoginResult.InvalidPassword => "密码至少 6 个字符。",
                _ => string.Empty,
            };
        }
    }
}
