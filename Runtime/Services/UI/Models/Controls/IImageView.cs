using UnityEngine;

namespace Moirai.Atropos.UI.Controls
{
    /// <summary>
    /// 图片控件契约：各后端的图片控件实现。
    /// </summary>
    public interface IImageView
    {
        /// <summary>
        /// 设置图片内容。
        /// </summary>
        /// <param name="sprite">图片精灵；可为空表示清空。</param>
        void SetSprite(Sprite sprite);

        /// <summary>
        /// 设置着色。
        /// </summary>
        /// <param name="color">颜色。</param>
        void SetColor(Color color);
    }
}
