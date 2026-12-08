using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// MVVM 示例 · ViewModel：角色状态面板。
    /// </summary>
    /// <remarks>
    /// 全部状态用 <see cref="ObservableProperty{T}"/> 承载，命令用 <see cref="UICommand"/>/
    /// <see cref="AsyncUICommand"/> 表达；属性与命令门卫联动靠订阅重估，不含任何视图类型——
    /// 这是 MVVM 的核心收益：状态驱动视图，ViewModel 可独立单测。
    /// </remarks>
    public sealed class PlayerStatusViewModel : ViewModelBase
    {
        private const int MAX_HP = 100;
        private const int HEAL_AMOUNT = 20;
        private const int LEVEL_UP_DELAY_MS = 800;

        /// <summary>角色名（展示用，运行期不变）。</summary>
        public ObservableProperty<string> Name = new ObservableProperty<string>("勇者");

        /// <summary>等级。</summary>
        public ObservableProperty<int> Level = new ObservableProperty<int>(1);

        /// <summary>当前生命值。</summary>
        public ObservableProperty<int> Hp = new ObservableProperty<int>(80);

        /// <summary>玩家昵称（双向输入）。</summary>
        public ObservableProperty<string> Nickname = new ObservableProperty<string>("未命名");

        /// <summary>反馈消息。</summary>
        public ObservableProperty<string> Feedback = new ObservableProperty<string>("祝武运昌隆。");

        /// <summary>治疗命令：未满血时可执行。</summary>
        public UICommand Heal;

        /// <summary>升级命令：需要昵称，异步执行防重入。</summary>
        public AsyncUICommand LevelUp;

        /// <summary>
        /// 构造 ViewModel 并接线命令与门卫联动。
        /// </summary>
        public PlayerStatusViewModel()
        {
            Heal = new UICommand(DoHeal, CanHeal);
            LevelUp = new AsyncUICommand(DoLevelUpAsync, CanLevelUp);
            // 属性变化 → 相关命令门卫重估（生成器把 CanExecuteChanged 增量应用到按钮交互态）。
            Hp.Subscribe(_ => Heal.RaiseCanExecuteChanged());
            Nickname.Subscribe(_ => LevelUp.SetEnabled(!string.IsNullOrWhiteSpace(Nickname.Value)));
        }

        /// <summary>
        /// 治疗门卫：满血时禁用。
        /// </summary>
        /// <returns>是否可执行。</returns>
        private bool CanHeal()
        {
            return Hp.Value < MAX_HP;
        }

        /// <summary>
        /// 治疗执行：回血并写反馈。
        /// </summary>
        private void DoHeal()
        {
            Hp.Value = Math.Min(MAX_HP, Hp.Value + HEAL_AMOUNT);
            Feedback.Value = $"治疗完成，当前 {Hp.Value}/{MAX_HP}。";
        }

        /// <summary>
        /// 升级门卫：昵称非空才可升级（与昵称双向输入联动）。
        /// </summary>
        /// <returns>是否可执行。</returns>
        private bool CanLevelUp()
        {
            return !string.IsNullOrWhiteSpace(Nickname.Value);
        }

        /// <summary>
        /// 升级执行：模拟远端确认后升级并回满。
        /// </summary>
        /// <param name="cancellationToken">取消令牌。</param>
        private async UniTask DoLevelUpAsync(CancellationToken cancellationToken)
        {
            Feedback.Value = "升级确认中…";
            await UniTask.Delay(LEVEL_UP_DELAY_MS, DelayType.DeltaTime, PlayerLoopTiming.Update,
                cancellationToken);
            Level.Value += 1;
            Hp.Value = MAX_HP;
            Feedback.Value = $"{Nickname.Value} 升到了 Lv.{Level.Value}！";
        }
    }
}
