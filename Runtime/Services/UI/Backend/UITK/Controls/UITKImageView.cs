using Moirai.Atropos.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK.Controls
{
    /// <summary>
    /// UITK 图片控件：封装携带背景纹理的元素（Image 或带背景的 VisualElement）。
    /// </summary>
    public sealed class UITKImageView : IImageView
    {
        /// <summary>目标元素。</summary>
        private readonly VisualElement _element;

        /// <summary>
        /// 构造 UITK 图片控件。
        /// </summary>
        /// <param name="element">目标元素（Image 或带背景样式的 VisualElement）。</param>
        public UITKImageView(VisualElement element)
        {
            _element = element;
        }

        /// <summary>获取目标元素。</summary>
        public VisualElement Target => _element;

        /// <summary>获取目标元素是否为原生 Image。</summary>
        public bool IsNativeImage => _element is Image;

        /// <inheritdoc />
        public void SetSprite(Sprite sprite)
        {
            if (_element == null)
            {
                return;
            }

            if (_element is Image image)
            {
                image.image = sprite != null ? sprite.texture : null;
                return;
            }

            _element.style.backgroundImage = sprite != null
                ? new StyleBackground(Background.FromSprite(sprite))
                : StyleKeyword.None;
        }

        /// <inheritdoc />
        public void SetColor(Color color)
        {
            if (_element != null)
            {
                _element.style.unityBackgroundImageTintColor = color;
            }
        }
    }
}
