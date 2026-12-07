using System;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 组件类型 → 控件契约类型：两个生成入口共用的映射口径。
    /// </summary>
    /// <remarks>按类型名逐级回溯基类匹配；未识别返回 <c>null</c>（只生成原始字段，不生成契约成员）。</remarks>
    public static class UIBinderContractResolver
    {
        /// <summary>
        /// 解析组件对应的控件契约类型。
        /// </summary>
        /// <param name="componentType">组件类型（数组按元素类型解析）。</param>
        /// <returns>契约类型；未识别为 <c>null</c>。</returns>
        public static Type Resolve(Type componentType)
        {
            if (componentType == null)
            {
                return null;
            }

            if (componentType.IsArray)
            {
                componentType = componentType.GetElementType();
            }

            var current = componentType;
            while (current != null && current != typeof(object))
            {
                switch (current.Name)
                {
                    case "Text":
                    case "TextMeshProUGUI":
                    case "UILabel":
                    case "UILabel_TMP":
                    case "UILabel_TMPBase":
                        return typeof(ITextView);
                    case "Button":
                    case "ButtonSuper":
                        return typeof(IButtonView);
                    case "InputField":
                    case "TMP_InputField":
                        return typeof(IInputView);
                }

                current = current.BaseType;
            }

            return null;
        }
    }
}
