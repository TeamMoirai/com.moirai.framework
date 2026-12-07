using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.UGUI;

namespace Moirai.GameLogic.UI
{
    /// <summary>
    /// UGUI · MVVM 示例：角色状态窗。
    /// </summary>
    /// <remarks>
    /// MVVM 的最佳场景是"多路数据频繁联动"的状态面板：属性与控件一一对应、
    /// 输入需要写回 ViewModel。生成器只产出原始组件引用；绑定成员按
    /// <see cref="BindAttribute"/>/<see cref="CommandAttribute"/> 声明在本 partial 上，
    /// 由 UIBindingCodegen 编译期产出 BindProperties/BindCommands 入口。
    /// </remarks>
    [Window(EUILayer.UI, fullScreen: false, cacheTimeToDestroy: -1f)]
    [ViewModel(typeof(PlayerStatusViewModel))]
    public sealed partial class PlayerStatusWindow : UIWindow, IUIWindowBinding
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

        /// <summary>视图 Binder；视图就绪后经预制体根节点取回。</summary>
        private PlayerStatusWindowBinder _binder;

        /// <summary>角色状态 ViewModel。</summary>
        private PlayerStatusViewModel _viewModel;

        /// <inheritdoc />
        protected override void OnViewReady(IUIView view)
        {
            var root = (view as UGUIView)?.Root;
            _binder = root != null ? root.GetComponent<PlayerStatusWindowBinder>() : null;
            if (_binder == null)
            {
                // Binder 缺失属装载失败：抛结构化异常，让开窗协调器回滚并返回 UIOpenResult(LoadFailed)。
                throw new UIException(EUIErrorCode.LoadFailed,
                    $"UIOPEN: 根物体 {(root != null ? root.name : "null")} 缺少组件 PlayerStatusWindowBinder。");
            }

            NicknameInput = _binder.InputNicknameInput;
            HpText = _binder.TextHpLabel;
            LevelText = _binder.TextLevelLabel;
            NameText = _binder.TextNameLabel;
            FeedbackText = _binder.TextFeedbackLabel;
            HealButton = _binder.BtnHealButton;
            LevelUpButton = _binder.BtnLevelUpButton;
            _viewModel = new PlayerStatusViewModel();
        }

        /// <inheritdoc />
        /// <remarks>绑定作用域随窗口打开创建、关闭/停放成对解绑，这里只负责接上生成入口。</remarks>
        public void BindView(IUIView view, IBindingScope scope)
        {
            if (_viewModel == null || scope is not BindingContext context)
            {
                return;
            }

            BindProperties(context, _viewModel);
            BindCommands(context, _viewModel);
        }

        /// <inheritdoc />
        /// <remarks>停放复用保留 ViewModel 状态，仅重新激活。</remarks>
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
            _binder = null;
        }

        /// <inheritdoc />
        protected override void OnOpenFailed()
        {
            _viewModel?.Dispose();
            _viewModel = null;
            _binder = null;
        }
    }
}
