using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.UGUI;

namespace Moirai.GameLogic.UI
{
    /// <summary>
    /// UGUI · MVC 示例：简易商店窗（视图）。
    /// </summary>
    /// <remarks>
    /// 视图只做两件事：把自身交给 <see cref="ShopController"/> 接线、按 <see cref="Render"/>
    /// 用模型快照全量重绘。MVC 简单场景下没有绑定层，控件直接由 Binder 契约字段暴露；
    /// 静态数据填充走 <see cref="OnDataFill"/>（与响应式绑定同批次、早于开窗过渡），不实现 IUIWindowBinding。
    /// </remarks>
    [Window(EUILayer.Popup, cacheTimeToDestroy: -1f)]
    public sealed class ShopWindow : UIWindow
    {
        /// <summary>视图 Binder；视图就绪后经预制体根节点取回。</summary>
        private ShopWindowBinder _binder;

        /// <summary>商店控制器；窗口停放与销毁时释放。</summary>
        private ShopController _controller;

        /// <summary>当前商店模型。</summary>
        private ShopModel _model;

        /// <summary>价格文本（按商品序号排列）。</summary>
        private ITextView[] _priceLabels;

        /// <summary>库存文本（按商品序号排列）。</summary>
        private ITextView[] _stockLabels;

        /// <summary>购买按钮（按商品序号排列）。</summary>
        private IButtonView[] _buyButtons;

        /// <inheritdoc />
        protected override void OnViewReady(IUIView view)
        {
            var root = (view as UGUIView)?.Root;
            _binder = root != null ? root.GetComponent<ShopWindowBinder>() : null;
            if (_binder == null)
            {
                // Binder 缺失属装载失败：抛结构化异常，让开窗协调器回滚并返回 UIOpenResult(LoadFailed)。
                throw new UIException(EUIErrorCode.LoadFailed,
                    $"UIOPEN: 根物体 {(root != null ? root.name : "null")} 缺少组件 ShopWindowBinder。");
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// MVC 示例的静态数据填充：开窗与停放复用都会进入本钩子，早于开窗过渡，
        /// 模型与控制器随每次开启重建。落在 OnDataFill 而非 OnOpened，避免过渡期间显示空白。
        /// </remarks>
        protected override void OnDataFill()
        {
            if (_binder == null)
            {
                return;
            }

            _model = new ShopModel(500,
                new ShopItem("红药水", 30, 5),
                new ShopItem("蓝药水", 45, 3),
                new ShopItem("幸运币", 120, 2));
            _priceLabels = new[] { _binder.TextPrice0Label, _binder.TextPrice1Label, _binder.TextPrice2Label };
            _stockLabels = new[] { _binder.TextStock0Label, _binder.TextStock1Label, _binder.TextStock2Label };
            _buyButtons = new[] { _binder.BtnBuy0Button, _binder.BtnBuy1Button, _binder.BtnBuy2Button };
            _controller = new ShopController(_model, this);
            _controller.Attach(_buyButtons);
            Render(_model);
        }

        /// <inheritdoc />
        protected override void OnParked()
        {
            ReleaseController();
        }

        /// <inheritdoc />
        protected override void OnDestroyed()
        {
            ReleaseController();
            _binder = null;
            _model = null;
            _priceLabels = null;
            _stockLabels = null;
            _buyButtons = null;
        }

        /// <inheritdoc />
        protected override void OnOpenFailed()
        {
            ReleaseController();
            _binder = null;
            _model = null;
            _priceLabels = null;
            _stockLabels = null;
            _buyButtons = null;
        }

        /// <summary>
        /// 按模型快照全量重绘；MVC 简单场景不做增量更新。
        /// </summary>
        /// <param name="model">商店模型。</param>
        /// <param name="lastResult">最近一次购买结果；空表示刚开窗、尚无购买。</param>
        internal void Render(ShopModel model, EShopBuyResult? lastResult = null)
        {
            if (_binder == null || model == null || _priceLabels == null)
            {
                return;
            }

            _binder.TextGoldLabel.SetText($"金币：{model.Gold}");
            _binder.TextFeedbackLabel.SetText(lastResult switch
            {
                null => "欢迎光临。",
                EShopBuyResult.Success => "购买成功！",
                EShopBuyResult.InsufficientGold => "金币不足！",
                EShopBuyResult.OutOfStock => "库存不足！",
                _ => string.Empty,
            });

            for (var i = 0; i < model.Items.Length && i < _priceLabels.Length
                && i < _stockLabels.Length && i < _buyButtons.Length; i++)
            {
                var item = model.Items[i];
                _priceLabels[i].SetText($"价格 {item.Price}");
                _stockLabels[i].SetText(item.Stock > 0 ? $"库存 {item.Stock}" : "已售罄");
                _buyButtons[i].IsInteractable = item.Stock > 0 && model.Gold >= item.Price;
            }
        }

        /// <summary>
        /// 释放控制器并置空。
        /// </summary>
        private void ReleaseController()
        {
            _controller?.Dispose();
            _controller = null;
        }
    }
}
