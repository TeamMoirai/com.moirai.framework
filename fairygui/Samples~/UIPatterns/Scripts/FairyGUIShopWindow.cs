using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.FairyGUI.Controls;
using UnityEngine;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// FairyGUI · MVC 示例：简易商店窗（视图）。
    /// </summary>
    /// <remarks>
    /// 与 UGUI MVC 示例共用 <see cref="ShopModel"/>；视图负责把 FairyGUI 控件适配成契约并做全量重绘，
    /// <see cref="FairyGUIShopController"/> 只负责改模型后触发重绘。
    /// </remarks>
    [Window(EUILayer.Popup, fromResources: true, cacheTimeToDestroy: -1f)]
    public sealed class FairyGUIShopWindow : FairyGUISampleWindow
    {
        /// <summary>商品名。</summary>
        private static readonly string[] ITEM_NAMES = { "红药水", "蓝药水", "幸运币" };

        /// <summary>金币文本适配器。</summary>
        private ITextView _goldText;

        /// <summary>反馈文本适配器。</summary>
        private ITextView _feedbackText;

        /// <summary>价格文本（按商品序号排列）。</summary>
        private ITextView[] _priceLabels;

        /// <summary>库存文本（按商品序号排列）。</summary>
        private ITextView[] _stockLabels;

        /// <summary>购买按钮（按商品序号排列）。</summary>
        private IButtonView[] _buyButtons;

        /// <summary>商店模型。</summary>
        private ShopModel _model;

        /// <summary>商店控制器；窗口停放与销毁时释放。</summary>
        private FairyGUIShopController _controller;

        /// <inheritdoc />
        protected override string SampleTitle => "FairyGUI · MVC 商店";

        /// <inheritdoc />
        protected override void BuildContent()
        {
            _goldText = new FairyGUITextView(AddLabel("金币：--", 24f, 64f, 16));
            _feedbackText = new FairyGUITextView(AddLabel("欢迎光临。", 300f, 64f, 14,
                new Color(0.70f, 0.80f, 0.92f)));

            _priceLabels = new ITextView[ITEM_NAMES.Length];
            _stockLabels = new ITextView[ITEM_NAMES.Length];
            _buyButtons = new IButtonView[ITEM_NAMES.Length];
            for (var i = 0; i < ITEM_NAMES.Length; i++)
            {
                var y = 120f + i * 82f;
                AddLabel(ITEM_NAMES[i], 24f, y + 4f, 17);
                _priceLabels[i] = new FairyGUITextView(AddLabel("价格 --", 120f, y + 6f));
                _stockLabels[i] = new FairyGUITextView(AddLabel("库存 --", 280f, y + 6f));
                _buyButtons[i] = new FairyGUIButtonView(AddButton("购买", 470f, y));
            }
        }

        /// <inheritdoc />
        /// <remarks>MVC 不消费绑定作用域：控件读写由 Controller/Render 直接完成。</remarks>
        public override void BindView(IUIView view, IBindingScope scope)
        {
        }

        /// <inheritdoc />
        /// <remarks>开窗与停放复用都会进入本钩子；模型与控制器随每次开启重建。</remarks>
        public override void OnOpened()
        {
            ReleaseController();
            _model = new ShopModel(500,
                new ShopItem(ITEM_NAMES[0], 30, 5),
                new ShopItem(ITEM_NAMES[1], 45, 3),
                new ShopItem(ITEM_NAMES[2], 120, 2));
            _controller = new FairyGUIShopController(_model, this);
            _controller.Attach(_buyButtons);
            Render(_model);
        }

        /// <inheritdoc />
        public override void OnParked()
        {
            ReleaseController();
        }

        /// <inheritdoc />
        public override void OnDestroyed()
        {
            ReleaseController();
            _model = null;
            _goldText = null;
            _feedbackText = null;
            _priceLabels = null;
            _stockLabels = null;
            _buyButtons = null;
            base.OnDestroyed();
        }

        /// <inheritdoc />
        public override void OnOpenFailed()
        {
            ReleaseController();
            base.OnOpenFailed();
        }

        /// <summary>
        /// 按模型快照全量重绘。
        /// </summary>
        /// <param name="model">商店模型。</param>
        /// <param name="lastResult">最近一次购买结果；空表示刚开窗。</param>
        internal void Render(ShopModel model, EShopBuyResult? lastResult = null)
        {
            if (model == null || _goldText == null || _priceLabels == null)
            {
                return;
            }

            _goldText.SetText($"金币：{model.Gold}");
            _feedbackText?.SetText(lastResult switch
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
