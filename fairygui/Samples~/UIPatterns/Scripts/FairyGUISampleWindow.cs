using Cysharp.Threading.Tasks;
using FairyGUI;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.FairyGUI;
using UnityEngine;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// FairyGUI 示例窗口基类：把后端视图清理成示例画布，并提供常用的程序化控件构造。
    /// </summary>
    /// <remarks>
    /// 示例为了自包含，由样例后端 loader 直接创建空 <see cref="GComponent"/> 画布并在运行期搭控件；
    /// 生产界面应在 FairyGUI 编辑器中制作并导出包，窗口只做节点查找与绑定。
    /// </remarks>
    public abstract class FairyGUISampleWindow : UIWindow, IUIWindowLifecycle
    {
        /// <summary>示例画布宽度。</summary>
        protected virtual float PanelWidth => 640f;

        /// <summary>示例画布高度。</summary>
        protected virtual float PanelHeight => 420f;

        /// <summary>获取已清理的示例根组件；未就绪为 <c>null</c>。</summary>
        protected GComponent Root { get; private set; }

        /// <summary>获取示例标题。</summary>
        protected abstract string SampleTitle { get; }

        /// <inheritdoc />
        public void OnViewReady(IUIView view)
        {
            var content = (view as FairyGUIView)?.Content;
            Root = content?.asCom;
            if (Root == null)
            {
                throw new UIException(EUIErrorCode.LoadFailed,
                    "UIOPEN: FairyGUI 示例需要 GComponent 根节点。");
            }

            FairyGUISampleControls.EnsureDefaultFont();
            Root.RemoveChildren();
            Root.SetSize(PanelWidth, PanelHeight);
            Root.SetXY((GRoot.inst.width - PanelWidth) * 0.5f,
                (GRoot.inst.height - PanelHeight) * 0.5f);

            FairyGUISampleControls.AddBackground(Root, PanelWidth, PanelHeight);
            FairyGUISampleControls.AddLabel(Root, SampleTitle, 24f, 18f, 22,
                new Color(0.75f, 0.90f, 1f));
            FairyGUISampleControls.AddButton(Root, "关闭", PanelWidth - 104f, 16f, 96f, 30f,
                CloseSelf);

            BuildContent();
        }

        /// <summary>
        /// 在画布上搭建示例内容。
        /// </summary>
        protected abstract void BuildContent();

        /// <inheritdoc />
        public virtual void BindView(IUIView view, IBindingScope scope)
        {
        }

        /// <inheritdoc />
        public virtual void OnOpened()
        {
        }

        /// <inheritdoc />
        public virtual void OnClosing()
        {
        }

        /// <inheritdoc />
        public virtual void OnParked()
        {
        }

        /// <inheritdoc />
        public virtual void OnDestroyed()
        {
            Root = null;
        }

        /// <inheritdoc />
        public virtual void OnOpenFailed()
        {
            Root = null;
        }

        /// <summary>
        /// 添加一行文本；返回文本对象供适配器包装。
        /// </summary>
        protected GTextField AddLabel(string text, float x, float y, int fontSize = 14,
            Color? color = null)
        {
            return FairyGUISampleControls.AddLabel(Root, text, x, y, fontSize, color);
        }

        /// <summary>
        /// 添加一个带底板的单行输入框。
        /// </summary>
        protected GTextInput AddInput(string text, float x, float y, float width = 300f,
            float height = 32f)
        {
            var background = new GGraph();
            background.DrawRect(width, height, 1,
                new Color(0.35f, 0.55f, 0.85f, 1f),
                new Color(0.04f, 0.06f, 0.10f, 1f));
            background.SetXY(x, y);
            background.touchable = false;
            Root.AddChild(background);

            var input = new GTextInput { text = text };
            input.SetXY(x + 6f, y + 6f);
            input.SetSize(width - 12f, height - 12f);
            input.textFormat.size = 14;
            input.color = new Color(0.95f, 0.96f, 1f);
            Root.AddChild(input);
            return input;
        }

        /// <summary>
        /// 添加一个程序化可点击按钮。
        /// </summary>
        protected GButton AddButton(string title, float x, float y)
        {
            return FairyGUISampleControls.AddButton(Root, title, x, y);
        }

        /// <summary>
        /// 按句柄关闭当前窗口；由示例引导器注入的本地服务承接。
        /// </summary>
        protected void CloseSelf()
        {
            FairyGUISampleRuntime.Close(Handle);
        }
    }
}
