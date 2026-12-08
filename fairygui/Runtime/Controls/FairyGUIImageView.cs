using FairyGUI;
using Moirai.Atropos.UI.Controls;
using UnityEngine;

namespace Moirai.Plugin.FairyGUI.Controls
{
    /// <summary>
    /// FairyGUI 图片控件：封装 <see cref="GLoader"/>。
    /// </summary>
    public sealed class FairyGUIImageView : IImageView
    {
        /// <summary>目标装载组件。</summary>
        private readonly GLoader _loader;

        /// <summary>当前精灵生成的纹理。</summary>
        private NTexture _texture;

        /// <summary>
        /// 构造图片控件。
        /// </summary>
        /// <param name="loader">目标装载组件。</param>
        public FairyGUIImageView(GLoader loader)
        {
            _loader = loader;
        }

        /// <summary>获取目标装载组件。</summary>
        public GLoader Target => _loader;

        /// <inheritdoc />
        public void SetSprite(Sprite sprite)
        {
            if (_loader == null)
            {
                return;
            }

            if (sprite == null || sprite.texture == null)
            {
                _loader.texture = null;
                _texture = null;
                return;
            }

            _texture = new NTexture(sprite.texture, sprite.textureRect);
            _loader.texture = _texture;
        }

        /// <inheritdoc />
        public void SetColor(Color color)
        {
            if (_loader != null)
            {
                _loader.color = color;
            }
        }
    }
}
