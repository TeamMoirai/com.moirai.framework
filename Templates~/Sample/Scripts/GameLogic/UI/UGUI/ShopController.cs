using System;
using Moirai.Atropos.UI.Controls;

namespace Moirai.GameLogic.UI
{
    /// <summary>
    /// MVC · Controller：响应用户输入，操作模型后让视图重绘。
    /// </summary>
    /// <remarks>
    /// MVC 的最佳场景是"状态少、低频刷新"的简单界面：无需观察者与增量绑定开销，
    /// Controller 改完模型直接调 <see cref="ShopWindow.Render"/> 全量重绘，数据流一目了然。
    /// </remarks>
    public sealed class ShopController : IDisposable
    {
        private readonly ShopModel _model;
        private readonly ShopWindow _view;
        private readonly Action[] _onClicks;
        private IButtonView[] _attachedButtons;
        private bool _isDisposed;

        /// <summary>
        /// 构造商店 Controller 并接线购买按钮。
        /// </summary>
        /// <param name="model">商店模型。</param>
        /// <param name="view">商店视图。</param>
        public ShopController(ShopModel model, ShopWindow view)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _onClicks = new Action[_model.Items.Length];
            for (var i = 0; i < _model.Items.Length; i++)
            {
                var index = i;
                _onClicks[i] = () => OnBuyClicked(index);
            }
        }

        /// <summary>
        /// 订阅视图按钮；由视图在控件就绪后调用。
        /// </summary>
        /// <param name="buyButtons">购买按钮数组（按商品序号排列）。</param>
        public void Attach(IButtonView[] buyButtons)
        {
            if (buyButtons == null || buyButtons.Length < _onClicks.Length)
            {
                // 接线缺失属装配错误：立即失败，让开窗走结构化回滚，而不是静默跳过留下假可用的界面。
                throw new ArgumentException(
                    $"ShopController 接线失败：按钮数量 {buyButtons?.Length ?? 0} 少于商品数 {_onClicks.Length}。",
                    nameof(buyButtons));
            }

            _attachedButtons = buyButtons;
            for (var i = 0; i < _onClicks.Length; i++)
            {
                buyButtons[i]?.AddClickListener(_onClicks[i]);
            }
        }

        /// <summary>
        /// 解除按钮订阅。
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            if (_attachedButtons == null)
            {
                return;
            }

            for (var i = 0; i < _onClicks.Length && i < _attachedButtons.Length; i++)
            {
                _attachedButtons[i]?.RemoveClickListener(_onClicks[i]);
            }
        }

        /// <summary>
        /// 购买入口：改模型 → 全量重绘视图。
        /// </summary>
        /// <param name="index">商品序号。</param>
        private void OnBuyClicked(int index)
        {
            var result = _model.TryBuy(index);
            _view.Render(_model, result);
        }
    }
}
