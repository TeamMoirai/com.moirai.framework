using System;
using FairyGUI;
using UnityEngine;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// 示例控件工厂：用程序化 FairyGUI 对象搭出可点击按钮、文本与底板。
    /// </summary>
    internal static class FairyGUISampleControls
    {
        /// <summary>
        /// 为示例文本补一个可显示中文的默认字体。
        /// </summary>
        public static void EnsureDefaultFont()
        {
            if (string.IsNullOrEmpty(UIConfig.defaultFont))
            {
                UIConfig.defaultFont = "Microsoft YaHei";
            }
        }

        /// <summary>
        /// 添加一个不拦截点击的矩形底板。
        /// </summary>
        public static GGraph AddBackground(GComponent root, float width, float height)
        {
            var background = new GGraph();
            background.DrawRect(width, height, 1,
                new Color(0.25f, 0.45f, 0.80f, 1f),
                new Color(0.08f, 0.10f, 0.14f, 1f));
            background.touchable = false;
            root.AddChild(background);
            return background;
        }

        /// <summary>
        /// 添加一行文本。
        /// </summary>
        public static GTextField AddLabel(GComponent root, string text, float x, float y,
            int fontSize = 14, Color? color = null)
        {
            var label = new GTextField { text = text };
            label.SetXY(x, y);
            label.textFormat.size = fontSize;
            label.color = color ?? new Color(0.88f, 0.91f, 0.96f);
            label.touchable = false;
            root.AddChild(label);
            return label;
        }

        /// <summary>
        /// 添加一个程序化可点击按钮。
        /// </summary>
        public static GButton AddButton(GComponent root, string title, float x, float y,
            float width = 96f, float height = 30f, Action onClick = null)
        {
            var button = new GButton { opaque = true };
            button.SetSize(width, height);

            var background = new GGraph();
            background.DrawRect(width, height, 1,
                new Color(0.35f, 0.55f, 0.85f, 1f),
                new Color(0.13f, 0.18f, 0.26f, 1f));
            background.touchable = false;
            button.AddChild(background);

            var label = new GTextField { text = title };
            label.SetXY(12f, 6f);
            label.textFormat.size = 14;
            label.color = new Color(0.92f, 0.95f, 1f);
            label.touchable = false;
            button.AddChild(label);

            button.SetXY(x, y);
            root.AddChild(button);

            if (onClick != null)
            {
                button.onClick.Add(() => onClick());
            }

            return button;
        }
    }
}
