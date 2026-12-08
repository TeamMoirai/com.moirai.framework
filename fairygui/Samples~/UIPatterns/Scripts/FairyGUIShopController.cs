using System;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// FairyGUI · MVC 示例 · Controller：改模型后让视图全量重绘。
    /// </summary>
    /// <remarks>
    /// 与 UGUI MVC 示例同构，但只依赖框架控件契约；MVC 适合状态少、低频刷新的界面，
    /// 不需要观察者或增量绑定，数据流保持"输入 → 模型 → 重绘"三步。
    /// </remarks>
    public sealed class FairyGUIShopController : IDisposable
    {
        private readonly ShopModel _model;
        private readonly FairyGUIShopWindow _view;
        private readonly Action[] _onClicks;
        private IButtonView[] _attachedButtons;
        private bool _isDisposed;

        /// <summary>
        /// 构造商店 Controller 并预生成各商品的点击回调。
        /// </summary>
        /// <param name="model">商店模型。</param>
        /// <param name="view">商店视图。</param>
        public FairyGUIShopController(ShopModel model, FairyGUIShopWindow view)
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
        /// 订阅视图购买按钮；由视图在控件就绪后调用。
        /// </summary>
        /// <param name="buyButtons">购买按钮数组（按商品序号排列）。</param>
        public void Attach(IButtonView[] buyButtons)
        {
            if (buyButtons == null || buyButtons.Length < _onClicks.Length)
            {
                throw new ArgumentException(
                    $"FairyGUIShopController 接线失败：按钮数量 {buyButtons?.Length ?? 0} 少于商品数 {_onClicks.Length}。",
                    nameof(buyButtons));
            }

            _attachedButtons = buyButtons;
            for (var i = 0; i < _onClicks.Length; i++)
            {
                buyButtons[i]?.AddClickListener(_onClicks[i]);
            }
        }

        /// <inheritdoc />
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
        /// 购买入口：模型变更后让视图全量重绘。
        /// </summary>
        /// <param name="index">商品序号。</param>
        private void OnBuyClicked(int index)
        {
            _view.Render(_model, _model.TryBuy(index));
        }
    }
}
