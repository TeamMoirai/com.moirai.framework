using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.FairyGUI.Controls;
using UnityEngine;
using UIBindingContext = Moirai.Atropos.UI.Binding.BindingContext;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// FairyGUI · MVVM 示例：角色状态窗。
    /// </summary>
    /// <remarks>
    /// 与 UGUI MVVM 示例共用 <see cref="PlayerStatusViewModel"/>，只替换视图适配器；
    /// 绑定字段仍按 <see cref="BindAttribute"/>/<see cref="CommandAttribute"/> 声明，
    /// 由 UIBindingCodegen 编译期产出绑定入口。这是"同一 ViewModel 服务多后端"的示例。
    /// </remarks>
    [Window(EUILayer.Popup, fromResources: true, cacheTimeToDestroy: -1f)]
    [ViewModel(typeof(PlayerStatusViewModel))]
    public sealed partial class FairyGUIPlayerStatusWindow : FairyGUISampleWindow
    {
        /// <summary>选手昵称输入（双向写回）。</summary>
        [Bind("Nickname", BindingMode.TwoWay)]
        public IInputView NicknameInput;

        /// <summary>生命值文本。</summary>
        [Bind("Hp", converterType: typeof(IntToHpTextConverter))]
        public ITextView HpText;

        /// <summary>等级文本。</summary>
        [Bind("Level", converterType: typeof(IntToLevelTextConverter))]
        public ITextView LevelText;

        /// <summary>角色名文本。</summary>
        [Bind("Name")]
        public ITextView NameText;

        /// <summary>反馈消息文本。</summary>
        [Bind("Feedback")]
        public ITextView FeedbackText;

        /// <summary>治疗按钮。</summary>
        [Command("Heal")]
        public IButtonView HealButton;

        /// <summary>升级按钮。</summary>
        [Command("LevelUp")]
        public IButtonView LevelUpButton;

        /// <summary>角色状态 ViewModel。</summary>
        private PlayerStatusViewModel _viewModel;

        /// <inheritdoc />
        protected override string SampleTitle => "FairyGUI · MVVM 角色状态";

        /// <inheritdoc />
        protected override void BuildContent()
        {
            NameText = new FairyGUITextView(AddLabel("勇者", 24f, 70f, 18));
            LevelText = new FairyGUITextView(AddLabel("Lv.1", 300f, 72f, 16));
            HpText = new FairyGUITextView(AddLabel("HP 80/100", 24f, 110f, 16));
            AddLabel("昵称", 24f, 162f);
            NicknameInput = new FairyGUIInputView(AddInput("未命名", 130f, 158f));
            FeedbackText = new FairyGUITextView(AddLabel("祝武运昌隆。", 24f, 214f, 14,
                new Color(0.70f, 0.80f, 0.92f)));
            HealButton = new FairyGUIButtonView(AddButton("治疗", 24f, 262f));
            LevelUpButton = new FairyGUIButtonView(AddButton("升级", 130f, 262f));

            _viewModel = new PlayerStatusViewModel();
        }

        /// <inheritdoc />
        public override void BindView(IUIView view, IBindingScope scope)
        {
            if (_viewModel == null || scope is not UIBindingContext context)
            {
                return;
            }

            BindProperties(context, _viewModel);
            BindCommands(context, _viewModel);
        }

        /// <inheritdoc />
        /// <remarks>停放复用保留 ViewModel 状态，仅重新激活。</remarks>
        public override void OnOpened()
        {
            _viewModel?.Activate();
        }

        /// <inheritdoc />
        public override void OnParked()
        {
            _viewModel?.Deactivate();
        }

        /// <inheritdoc />
        public override void OnDestroyed()
        {
            _viewModel?.Dispose();
            _viewModel = null;
            NicknameInput = null;
            HpText = null;
            LevelText = null;
            NameText = null;
            FeedbackText = null;
            HealButton = null;
            LevelUpButton = null;
            base.OnDestroyed();
        }

        /// <inheritdoc />
        public override void OnOpenFailed()
        {
            _viewModel?.Dispose();
            _viewModel = null;
            base.OnOpenFailed();
        }
    }
}
