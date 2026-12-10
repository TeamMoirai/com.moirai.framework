using UnityEngine;

namespace Moirai.Samples.UITransition
{
    /// <summary>
    /// 过渡外观快照：位置偏移、缩放、透明度。与具体 UI 后端无关。
    /// </summary>
    /// <remarks>
    /// UGUI 映射到 <c>RectTransform.anchoredPosition</c> / <c>localScale</c> / <c>CanvasGroup.alpha</c>； <br />
    /// UITK 映射到 <c>style.translate</c> / <c>style.scale</c> / <c>style.opacity</c>。 <br />
    /// 本结构只承载数值，写入由各后端自己的 <c>IUITransition</c> 实现完成。
    /// </remarks>
    public readonly struct UITransitionVisualState
    {
        /// <summary>相对原始位置的偏移量。</summary>
        public readonly Vector2 Offset;

        /// <summary>相对原始缩放的倍率。</summary>
        public readonly Vector3 Scale;

        /// <summary>透明度（0–1）。</summary>
        public readonly float Alpha;

        /// <summary>构造外观快照。</summary>
        public UITransitionVisualState(Vector2 offset, Vector3 scale, float alpha)
        {
            Offset = offset;
            Scale = scale;
            Alpha = alpha;
        }

        /// <summary>原始外观：无偏移、单位缩放、完全不透明。</summary>
        public static UITransitionVisualState Rest => new UITransitionVisualState(Vector2.zero, Vector3.one, 1f);
    }

    /// <summary>
    /// 预设档的纯计算：给定档位与基准外观，算出关闭态，并在两个外观之间按缓动插值。
    /// </summary>
    /// <remarks>
    /// 提取成后端无关的纯函数，是为了让 UITK / FairyGUI 等后端复用同一套档位语义， <br />
    /// 只各自实现「把外观写进自己的渲染层」这一步，而不必复制一份档位定义。 <br />
    /// 已应用的过渡被中途接管时，起点取**当前实时外观**而非固定起点，避免跳变——这由调用方负责采样后传入 <c>from</c>。
    /// </remarks>
    public static class UITransitionPresetMath
    {
        /// <summary>提示条档的默认上浮距离（像素）。</summary>
        public const float TOAST_OFFSET = 32f;

        /// <summary>
        /// 按档位求「关闭态」外观。
        /// </summary>
        /// <param name="preset">档位。</param>
        /// <param name="scaleFrom">缩放档的起始比例。</param>
        /// <param name="slideX">水平滑入档的位移（像素）；传 0 时由调用方按自身宽度折算后传入。</param>
        /// <param name="slideY">垂直滑入档的位移（像素）。</param>
        /// <returns>关闭态外观；<see cref="EUITransitionPreset.None"/> 返回原始外观。</returns>
        public static UITransitionVisualState Hidden(EUITransitionPreset preset, float scaleFrom, float slideX, float slideY)
        {
            switch (preset)
            {
                case EUITransitionPreset.Fade:
                    return new UITransitionVisualState(Vector2.zero, Vector3.one, 0f);

                case EUITransitionPreset.Scale:
                    return new UITransitionVisualState(Vector2.zero, Vector3.one * scaleFrom, 1f);

                case EUITransitionPreset.FadeScale:
                    return new UITransitionVisualState(Vector2.zero, Vector3.one * scaleFrom, 0f);

                case EUITransitionPreset.SlideFromBottom:
                    return new UITransitionVisualState(new Vector2(0f, -slideY), Vector3.one, 1f);

                case EUITransitionPreset.SlideFromTop:
                    return new UITransitionVisualState(new Vector2(0f, slideY), Vector3.one, 1f);

                case EUITransitionPreset.SlideFromLeft:
                    return new UITransitionVisualState(new Vector2(-slideX, 0f), Vector3.one, 1f);

                case EUITransitionPreset.SlideFromRight:
                    return new UITransitionVisualState(new Vector2(slideX, 0f), Vector3.one, 1f);

                case EUITransitionPreset.Toast:
                    return new UITransitionVisualState(new Vector2(0f, -TOAST_OFFSET), Vector3.one * scaleFrom, 0f);

                default:
                    return UITransitionVisualState.Rest;
            }
        }

        /// <summary>
        /// 在两个外观之间插值；透明度钳到 0–1（<c>OutBack</c> 一类过冲曲线不得把 alpha 推出范围）。
        /// </summary>
        /// <param name="from">起点外观（通常为当前实时外观）。</param>
        /// <param name="to">终点外观。</param>
        /// <param name="eased">缓动后的进度。</param>
        public static UITransitionVisualState Lerp(in UITransitionVisualState from, in UITransitionVisualState to,
            float eased)
        {
            return new UITransitionVisualState(
                Vector2.LerpUnclamped(from.Offset, to.Offset, eased),
                Vector3.LerpUnclamped(from.Scale, to.Scale, eased),
                Mathf.Clamp01(Mathf.LerpUnclamped(from.Alpha, to.Alpha, eased)));
        }

        /// <summary>
        /// 该档位是否需要透明度通道（后端据此决定是否补 CanvasGroup / 设置 opacity）。
        /// </summary>
        public static bool NeedsAlpha(EUITransitionPreset preset)
        {
            return preset == EUITransitionPreset.Fade
                   || preset == EUITransitionPreset.FadeScale
                   || preset == EUITransitionPreset.Toast;
        }
    }
}
