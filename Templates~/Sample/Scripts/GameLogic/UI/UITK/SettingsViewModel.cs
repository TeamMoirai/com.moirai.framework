using System;
using Moirai.Atropos.UI.Binding;

namespace Moirai.GameLogic.UI
{
    /// <summary>
    /// UITK · MVVM 示例 · ViewModel：设置面板。
    /// </summary>
    /// <remarks>
    /// 与 UGUI MVVM 示例同一套绑定基建（<see cref="ObservableProperty{T}"/> + <see cref="UICommand"/>），
    /// 印证"VM 与后端无关"：同一 ViewModel 可同时服务 UGUI 与 UITK 视图。
    /// </remarks>
    public sealed class SettingsViewModel : ViewModelBase
    {
        /// <summary>默认昵称；初始态与空态同值时保存按钮保持禁用。</summary>
        private const string DEFAULT_NICKNAME = "旅行者";

        /// <summary>昵称（双向输入：文本框写入，保存后写回视图）。</summary>
        public ObservableProperty<string> Nickname = new ObservableProperty<string>(DEFAULT_NICKNAME);

        /// <summary>状态信息（昵称变化联动刷新）。</summary>
        public ObservableProperty<string> Info = new ObservableProperty<string>("当前昵称：旅行者");

        /// <summary>保存命令：昵称非空且已修改时可执行。</summary>
        public UICommand Apply;

        /// <summary>取消命令：关窗由视图层回调完成。</summary>
        public UICommand Cancel;

        /// <summary>取消回调（由窗口注入）。</summary>
        private readonly Action _onCancel;

        /// <summary>
        /// 构造设置 ViewModel 并接线命令与联动。
        /// </summary>
        /// <param name="onCancel">取消回调。</param>
        public SettingsViewModel(Action onCancel)
        {
            _onCancel = onCancel;
            Apply = new UICommand(DoApply, CanApply);
            Cancel = new UICommand(() => _onCancel?.Invoke());
            Nickname.Subscribe(_ => OnNicknameChanged());
        }

        /// <summary>
        /// 昵称联动：刷新信息文本并重估保存门卫。
        /// </summary>
        private void OnNicknameChanged()
        {
            Info.Value = $"当前昵称：{Nickname.Value}";
            Apply.RaiseCanExecuteChanged();
        }

        /// <summary>
        /// 保存门卫：昵称非空且与默认值不同。
        /// </summary>
        /// <returns>是否可执行。</returns>
        private bool CanApply()
        {
            return !string.IsNullOrWhiteSpace(Nickname.Value)
                && !string.Equals(Nickname.Value, DEFAULT_NICKNAME, StringComparison.Ordinal);
        }

        /// <summary>
        /// 保存执行：写状态反馈。
        /// </summary>
        private void DoApply()
        {
            Info.Value = $"已保存：{Nickname.Value}";
        }
    }
}
