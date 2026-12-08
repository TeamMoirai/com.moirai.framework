using System;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// 购买结果。
    /// </summary>
    public enum EShopBuyResult
    {
        /// <summary>购买成功。</summary>
        Success,

        /// <summary>金币不足。</summary>
        InsufficientGold,

        /// <summary>库存不足。</summary>
        OutOfStock,

        /// <summary>商品序号非法。</summary>
        InvalidIndex,
    }

    /// <summary>
    /// 商店商品条目。
    /// </summary>
    public sealed class ShopItem
    {
        /// <summary>商品名。</summary>
        public string Name { get; }

        /// <summary>单价。</summary>
        public int Price { get; }

        /// <summary>当前库存。</summary>
        public int Stock { get; private set; }

        /// <summary>
        /// 构造商品条目。
        /// </summary>
        /// <param name="name">商品名。</param>
        /// <param name="price">单价。</param>
        /// <param name="stock">初始库存。</param>
        public ShopItem(string name, int price, int stock)
        {
            Name = name;
            Price = price;
            Stock = stock;
        }

        /// <summary>
        /// 扣减一件库存。
        /// </summary>
        public void DecreaseStock()
        {
            Stock = Math.Max(0, Stock - 1);
        }
    }

    /// <summary>
    /// MVC · Model：商店金币与商品数据；所有状态变更收敛在 <see cref="TryBuy"/>。
    /// </summary>
    /// <remarks>
    /// 纯 C# 数据 + 规则，不感知视图；MVC 简单场景下 Model 不派发变更通知，
    /// 由 Controller 在操作完成后主动让视图重绘。
    /// </remarks>
    public sealed class ShopModel
    {
        /// <summary>当前金币。</summary>
        public int Gold { get; private set; }

        /// <summary>在售商品列表。</summary>
        public ShopItem[] Items { get; }

        /// <summary>
        /// 构造商店模型。
        /// </summary>
        /// <param name="gold">初始金币。</param>
        /// <param name="items">在售商品。</param>
        public ShopModel(int gold, params ShopItem[] items)
        {
            Gold = gold;
            Items = items ?? Array.Empty<ShopItem>();
        }

        /// <summary>
        /// 按序号购买一件商品；成功时同步扣金币与库存。
        /// </summary>
        /// <param name="index">商品序号。</param>
        /// <returns>购买结果。</returns>
        public EShopBuyResult TryBuy(int index)
        {
            if (index < 0 || index >= Items.Length)
            {
                return EShopBuyResult.InvalidIndex;
            }

            var item = Items[index];
            if (item.Stock <= 0)
            {
                return EShopBuyResult.OutOfStock;
            }

            if (Gold < item.Price)
            {
                return EShopBuyResult.InsufficientGold;
            }

            Gold -= item.Price;
            item.DecreaseStock();
            return EShopBuyResult.Success;
        }
    }
}
