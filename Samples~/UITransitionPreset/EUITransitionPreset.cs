namespace Moirai.Samples.UITransition
{
    /// <summary>
    /// 窗口开/关预设过渡档：覆盖常见的淡入淡出、缩放与滑入滑出。
    /// </summary>
    /// <remarks>
    /// 档位只描述「关闭态长什么样」，开启态一律回到预制体作者摆放的原始外观—— <br />
    /// 这样一处配置同时定义进出两个方向，且中途打断时以当前外观为起点，不会跳变。
    /// </remarks>
    public enum EUITransitionPreset
    {
        /// <summary>瞬时：不做过渡（时长按 0 处理）。</summary>
        None = 0,

        /// <summary>淡入淡出：只改透明度。</summary>
        Fade = 1,

        /// <summary>缩放：以小比例进入/退出，透明度不变。</summary>
        Scale = 2,

        /// <summary>淡入 + 缩放。</summary>
        FadeScale = 3,

        /// <summary>自下向上滑入 / 向下滑出。</summary>
        SlideFromBottom = 4,

        /// <summary>自上向下滑入 / 向上滑出。</summary>
        SlideFromTop = 5,

        /// <summary>自左向右滑入 / 向左滑出。</summary>
        SlideFromLeft = 6,

        /// <summary>自右向左滑入 / 向右滑出。</summary>
        SlideFromRight = 7,

        /// <summary>提示条：淡入 + 轻微缩放 + 小幅上浮。</summary>
        Toast = 8,
    }
}
