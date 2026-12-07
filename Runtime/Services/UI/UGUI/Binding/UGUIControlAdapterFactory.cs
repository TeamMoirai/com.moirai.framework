using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Controls;
using UnityEngine;
using UnityEngine.UI;
using Moirai.Atropos.UI.UGUI.Controls;

namespace Moirai.Atropos.UI.UGUI.Binding
{
    /// <summary>
    /// UGUI 控件适配器工厂：按强类型契约创建适配器。
    /// </summary>
    public sealed class UGUIControlAdapterFactory : IUIControlAdapterFactory
    {
        /// <inheritdoc />
        public bool TryCreate<TControl>(TControl target, out IUIControlAdapter adapter) where TControl : class
        {
            adapter = null;
            if (target is Text text)
            {
                adapter = new UIControlAdapter<ITextView>(new UGUITextView(text));
                return true;
            }

            if (target is Image image)
            {
                adapter = new UIControlAdapter<IImageView>(new UGUIImageView(image));
                return true;
            }

            if (target is Button button)
            {
                adapter = new UIControlAdapter<IButtonView>(new UGUIButtonView(button));
                return true;
            }

            if (target is InputField inputField)
            {
                adapter = new UIControlAdapter<IInputView>(new UGUIInputView(inputField));
                return true;
            }

            if (target is UGUIListView listView)
            {
                adapter = new UIControlAdapter<IListView>(listView);
                return true;
            }

            if (target is UGUITextView textView)
            {
                adapter = new UIControlAdapter<ITextView>(textView);
                return true;
            }

            if (target is UGUIImageView imageView)
            {
                adapter = new UIControlAdapter<IImageView>(imageView);
                return true;
            }

            if (target is UGUIButtonView buttonView)
            {
                adapter = new UIControlAdapter<IButtonView>(buttonView);
                return true;
            }

            if (target is UGUIInputView inputView)
            {
                adapter = new UIControlAdapter<IInputView>(inputView);
                return true;
            }

            return false;
        }
    }
}
