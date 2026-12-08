using Moirai.Atropos.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.UGUI.Controls
{
    /// <summary>
    /// UGUI 图片控件：封装 <see cref="Image"/>。
    /// </summary>
    public sealed class UGUIImageView : IImageView
    {
        /// <summary>目标图片组件。</summary>
        private readonly Image _image;

        /// <summary>
        /// 构造 UGUI 图片控件。
        /// </summary>
        /// <param name="image">目标图片组件。</param>
        public UGUIImageView(Image image)
        {
            _image = image;
        }

        /// <summary>获取目标图片组件。</summary>
        public Image Target => _image;

        /// <inheritdoc />
        public void SetSprite(Sprite sprite)
        {
            if (_image != null)
            {
                _image.sprite = sprite;
            }
        }

        /// <inheritdoc />
        public void SetColor(Color color)
        {
            if (_image != null)
            {
                _image.color = color;
            }
        }
    }
}
