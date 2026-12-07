using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.UITK;
using Moirai.Atropos.UI.UITK.Controls;
using UnityEngine.UIElements;
using UIBindingContext = Moirai.Atropos.UI.Binding.BindingContext;

namespace Moirai.GameLogic.UI
{
    /// <summary>
    /// UITK · MVVM 示例：设置面板。
    /// </summary>
    /// <remarks>
    /// UITK 的最佳实践与 UGUI MVVM 同构：ViewModel 与后端无关，视图只负责把
    /// UXML 命名元素适配成控件契约，绑定入口仍由 UIBindingCodegen 在编译期产出。
    /// </remarks>
    [Window(EUILayer.Popup, cacheTimeToDestroy: -1f)]
    [ViewModel(typeof(SettingsViewModel))]
    public sealed partial class SettingsWindow : UIWindow, IUIWindowBinding
    {
        /// <summary>昵称输入（双向写回）。</summary>
        [Bind("Nickname", Moirai.Atropos.UI.Binding.BindingMode.TwoWay)]
        public IInputView NicknameInput;

        /// <summary>状态信息文本。</summary>
        [Bind("Info")]
        public ITextView InfoText;

        /// <summary>保存按钮。</summary>
        [Command("Apply")]
        public IButtonView ApplyButton;

        /// <summary>取消按钮。</summary>
        [Command("Cancel")]
        public IButtonView CancelButton;

        /// <summary>设置面板 ViewModel。</summary>
        private SettingsViewModel _viewModel;

        /// <inheritdoc />
        protected override void OnViewReady(IUIView view)
        {
            var root = (view as UITKView)?.Root;
            if (root == null)
            {
                throw new UIException(EUIErrorCode.LoadFailed, "UIOPEN: UITK 视图根缺失。");
            }

            var nicknameField = root.Q<TextField>("NicknameInput");
            var infoLabel = root.Q<Label>("InfoLabel");
            var applyButton = root.Q<Button>("ApplyButton");
            var cancelButton = root.Q<Button>("CancelButton");
            if (nicknameField == null || infoLabel == null || applyButton == null || cancelButton == null)
            {
                throw new UIException(EUIErrorCode.LoadFailed,
                    "UIOPEN: SettingsWindow.uxml 缺少命名元素"
                    + "（NicknameInput/InfoLabel/ApplyButton/CancelButton）。");
            }

            NicknameInput = new UITKInputView(nicknameField);
            InfoText = new UITKTextView(infoLabel);
            ApplyButton = new UITKButtonView(applyButton);
            CancelButton = new UITKButtonView(cancelButton);
            _viewModel = new SettingsViewModel(CloseSelf);
        }

        /// <inheritdoc />
        public void BindView(IUIView view, IBindingScope scope)
        {
            if (_viewModel == null || scope is not UIBindingContext context)
            {
                return;
            }

            BindProperties(context, _viewModel);
            BindCommands(context, _viewModel);
        }

        /// <inheritdoc />
        protected override void OnOpened()
        {
            _viewModel?.Activate();
        }

        /// <inheritdoc />
        /// <inheritdoc />
        protected override void OnParked()
        {
            _viewModel?.Deactivate();
        }

        /// <inheritdoc />
        protected override void OnDestroyed()
        {
            _viewModel?.Dispose();
            _viewModel = null;
        }

        /// <inheritdoc />
        protected override void OnOpenFailed()
        {
            _viewModel?.Dispose();
            _viewModel = null;
        }

        /// <summary>
        /// 取消命令的回调：按句柄异步关窗。
        /// </summary>
        private void CloseSelf()
        {
            this.CloseSelfAsync().Forget();
        }
    }
}
