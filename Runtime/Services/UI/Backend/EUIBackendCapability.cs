using System;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// UI 后端能力位。
    /// </summary>
    [Flags]
    public enum EUIBackendCapability : uint
    {
        /// <summary>无能力。</summary>
        None = 0,
        /// <summary>窗口能力。</summary>
        Window = 1 << 0,
        /// <summary>文本能力。</summary>
        Text = 1 << 1,
        /// <summary>图片能力。</summary>
        Image = 1 << 2,
        /// <summary>按钮能力。</summary>
        Button = 1 << 3,
        /// <summary>输入能力。</summary>
        Input = 1 << 4,
        /// <summary>列表能力。</summary>
        List = 1 << 5,
        /// <summary>拖放能力。</summary>
        DragDrop = 1 << 6,
        /// <summary>提示能力。</summary>
        Tooltip = 1 << 7,
        /// <summary>键盘导航能力。</summary>
        KeyboardNavigation = 1 << 8,
        /// <summary>手柄导航能力。</summary>
        GamepadNavigation = 1 << 9,
        /// <summary>安全区能力。</summary>
        SafeArea = 1 << 10,
        /// <summary>转场能力。</summary>
        Transition = 1 << 11,
        /// <summary>池化能力。</summary>
        Pooling = 1 << 12,
        /// <summary>诊断能力。</summary>
        Diagnostics = 1 << 13,
        /// <summary>子视图（Widget）能力：可按模板创建窗口内子视图。</summary>
        Widget = 1 << 14
    }
}
