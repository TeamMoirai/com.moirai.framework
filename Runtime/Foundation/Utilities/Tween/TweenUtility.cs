using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Moirai.Atropos
{
    /// <summary>
    /// 缓动动画统一外观（Facade）。
    /// </summary>
    /// <remarks>所有缓动参数类型为 <see cref="TweenEase"/>，支持隐式转换。</remarks>
    /// <example>
    /// <code lang="csharp">
    /// TweenUtility.Position(t, end, 0.3f);                              // 默认 Linear
    /// TweenUtility.Position(t, end, 0.3f, TweenUtility.EEase.OutQuad);  // 枚举缓动
    /// TweenUtility.Position(t, end, 0.3f, myAnimationCurve);            // 曲线缓动
    /// </code>
    /// </example>
    [ProviderHandlerHost(typeof(TweenEngine), typeof(DefaultTweenEngine))]
    public static partial class TweenUtility
    {
        #region 处理器 [HANDLER]

        private static TweenEngine GetHandlerFromSettings() => GameAppSettings.TweenEngine;

        #endregion

        #region 公共 API [PUBLIC API]

        // ReSharper disable once IdentifierTypo
        public static bool IsTweening(object onTarget)
        {
            return Handler.IsTweening(onTarget);
        }

        public static int GetTweenCount(object onTarget)
        {
            return Handler.GetTweenCount(onTarget);
        }

        public static bool IsAlive(long tweenId)
        {
            return Handler.IsAlive(tweenId);
        }

        public static void Stop(long tweenId)
        {
            Handler.Stop(tweenId);
        }

        public static void Complete(long tweenId)
        {
            Handler.Complete(tweenId);
        }

        public static int StopAll(object onTarget = null)
        {
            return Handler.StopAll(onTarget);
        }

        public static int CompleteAll(object onTarget = null)
        {
            return Handler.CompleteAll(onTarget);
        }

        /// <summary>
        /// 暂停指定 tween（冻结时间推进，含延迟倒计时）。
        /// </summary>
        public static void Pause(long tweenId)
        {
            Handler.Pause(tweenId);
        }

        /// <summary>
        /// 恢复指定 tween。
        /// </summary>
        public static void Resume(long tweenId)
        {
            Handler.Resume(tweenId);
        }

        /// <summary>
        /// 等待 tween 结束（UniTask）。
        /// </summary>
        /// <remarks>任何结束原因（自然完成/Complete/Stop/目标销毁/清理）均正常返回，不区分死因； <br />
        /// 仅外部 CancellationToken 取消抛 <see cref="OperationCanceledException"/>（放弃等待，tween 不被停止）。</remarks>
        public static UniTask WaitAsync(long tweenId, CancellationToken cancellationToken = default)
        {
            return Handler.WaitAsync(tweenId, cancellationToken);
        }

        public static long Delay(float duration, Action onComplete = null, bool useUnscaledTime = false, bool warnIfTargetDestroyed = true)
        {
            return Handler.Delay(duration, onComplete, useUnscaledTime, warnIfTargetDestroyed);
        }

        public static long Delay(object target, float duration, Action onComplete = null, bool useUnscaledTime = false, bool warnIfTargetDestroyed = true)
        {
            return Handler.Delay(target, duration, onComplete, useUnscaledTime, warnIfTargetDestroyed);
        }

        public static long LocalRotation(Transform target, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalRotation(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long LocalRotation(Transform target, Vector3 startValue, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalRotation(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long Scale(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Scale(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Scale(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Scale(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Rotation(Transform target, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Rotation(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Rotation(Transform target, Vector3 startValue, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Rotation(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long Position(Transform target, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Position(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Position(Transform target, Vector3 startValue, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Position(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long PositionX(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.PositionX(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long PositionX(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.PositionX(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long PositionY(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.PositionY(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long PositionY(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.PositionY(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long PositionZ(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.PositionZ(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long PositionZ(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.PositionZ(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long LocalPosition(Transform target, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalPosition(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long LocalPosition(Transform target, Vector3 startValue, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalPosition(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long LocalPositionX(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalPositionX(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long LocalPositionX(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalPositionX(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long LocalPositionY(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalPositionY(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long LocalPositionY(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalPositionY(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long LocalPositionZ(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalPositionZ(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long LocalPositionZ(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalPositionZ(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long Rotation(Transform target, Quaternion endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Rotation(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Rotation(Transform target, Quaternion startValue, Quaternion endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Rotation(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long LocalRotation(Transform target, Quaternion endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalRotation(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long LocalRotation(Transform target, Quaternion startValue, Quaternion endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.LocalRotation(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long Scale(Transform target, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Scale(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Scale(Transform target, Vector3 startValue, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Scale(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long ScaleX(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.ScaleX(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long ScaleX(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.ScaleX(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long ScaleY(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.ScaleY(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long ScaleY(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.ScaleY(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long ScaleZ(Transform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.ScaleZ(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long ScaleZ(Transform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.ScaleZ(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long Color(SpriteRenderer target, Color endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Color(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Color(SpriteRenderer target, Color startValue, Color endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Color(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Alpha(SpriteRenderer target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Alpha(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Alpha(SpriteRenderer target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Alpha(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long UISliderValue(Slider target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UISliderValue(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UISliderValue(Slider target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UISliderValue(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long UINormalizedPosition(ScrollRect target, Vector2 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UINormalizedPosition(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UINormalizedPosition(ScrollRect target, Vector2 startValue, Vector2 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UINormalizedPosition(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long UIHorizontalNormalizedPosition(ScrollRect target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIHorizontalNormalizedPosition(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UIHorizontalNormalizedPosition(ScrollRect target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIHorizontalNormalizedPosition(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long UIAnchoredPosition(RectTransform target, Vector2 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIAnchoredPosition(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UIAnchoredPosition(RectTransform target, Vector2 startValue, Vector2 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIAnchoredPosition(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UIAnchoredPositionX(RectTransform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIAnchoredPositionX(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UIAnchoredPositionX(RectTransform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIAnchoredPositionX(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long UIAnchoredPositionY(RectTransform target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIAnchoredPositionY(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UIAnchoredPositionY(RectTransform target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIAnchoredPositionY(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long UIVerticalNormalizedPosition(ScrollRect target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIVerticalNormalizedPosition(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UIVerticalNormalizedPosition(ScrollRect target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIVerticalNormalizedPosition(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long UIAnchoredPosition3D(RectTransform target, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIAnchoredPosition3D(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UIAnchoredPosition3D(RectTransform target, Vector3 startValue, Vector3 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIAnchoredPosition3D(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long UISizeDelta(RectTransform target, Vector2 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UISizeDelta(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UISizeDelta(RectTransform target, Vector2 startValue, Vector2 endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UISizeDelta(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long Color(Graphic target, Color endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Color(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Color(Graphic target, Color startValue, Color endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Color(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long Alpha(CanvasGroup target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Alpha(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Alpha(CanvasGroup target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Alpha(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long Alpha(Graphic target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Alpha(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Alpha(Graphic target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Alpha(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }


        public static long UIFillAmount(Image target, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIFillAmount(target, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long UIFillAmount(Image target, float startValue, float endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.UIFillAmount(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long MaterialColor(Material target, Color startValue, Color endValue, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.MaterialColor(target, startValue, endValue, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long MoveBezierPath(Transform target, Vector3[] path, float duration, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.MoveBezierPath(target, path, duration, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Custom<T>(T target, Vector3 startValue, Vector3 endValue, float duration, Action<T, Vector3> onValueChange, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
            where T : class
        {
            return Handler.Custom(target, startValue, endValue, duration, onValueChange, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Custom<T>(T target, long startValue, long endValue, float duration, Action<T, long> onValueChange, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
            where T : class
        {
            return Handler.Custom(target, startValue, endValue, duration, onValueChange, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Custom<T>(T target, int startValue, int endValue, float duration, Action<T, int> onValueChange, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
            where T : class
        {
            return Handler.Custom(target, startValue, endValue, duration, onValueChange, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        public static long Custom<T>(T target, float startValue, float endValue, float duration, Action<T, float> onValueChange, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
            where T : class
        {
            return Handler.Custom(target, startValue, endValue, duration, onValueChange, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        /// <summary>
        /// 零分配 Custom：回调直接持有 object 目标。
        /// </summary>
        /// <remarks>调用侧使用 static lambda / 方法组（不捕获局部变量）时无闭包分配，适合高频调用。</remarks>
        /// <example>
        /// <code lang="csharp">
        /// TweenUtility.Custom(hud, 0f, 1f, 0.3f, static (t, v) => ((HudView)t).Fill(v));
        /// </code>
        /// </example>
        public static long Custom(object target, float startValue, float endValue, float duration, Action<object, float> onValueChange, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Custom(target, startValue, endValue, duration, onValueChange, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        /// <summary>
        /// 零分配 Custom（Vector3）：回调直接持有 object 目标，无闭包分配。
        /// </summary>
        public static long Custom(object target, Vector3 startValue, Vector3 endValue, float duration, Action<object, Vector3> onValueChange, TweenEase ease = default,
            int cycles = 1, ECycleMode cycleMode = ECycleMode.Restart, float startDelay = 0, bool useUnscaledTime = false, Action onComplete = null)
        {
            return Handler.Custom(target, startValue, endValue, duration, onValueChange, ease, cycles, cycleMode, startDelay, useUnscaledTime, onComplete);
        }

        #endregion

        #region 序列与寻址 [SEQUENCE & SEEK]

        /// <summary>
        /// 创建补间序列构建器。
        /// </summary>
        /// <example>
        /// <code lang="csharp">
        /// var sequence = TweenUtility.Sequence();
        /// sequence.Append(TweenUtility.Position(panel, target, 0.3f, TweenUtility.EEase.OutQuad));
        /// sequence.Join(TweenUtility.Alpha(canvasGroup, 1f, 0.3f));
        /// long sequenceId = sequence.Run();
        /// </code>
        /// </example>
        public static TweenSequenceBuilder Sequence()
        {
            return new TweenSequenceBuilder(Handler);
        }

        /// <summary>
        /// 把补间（含序列）拨到创建后第 <paramref name="time"/> 秒并重新求值，前后拨动均可。
        /// </summary>
        /// <remarks>
        /// 拨到结尾：运行中即完成，暂停中停在终帧并保持存活。 <br />
        /// 往回拨动不收回已触发的回调。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Seek(long tweenId, float time)
        {
            Handler.Seek(tweenId, time);
        }

        /// <summary>
        /// 补间（含序列）的总时长（秒）：起始延迟加全部循环；句柄已失效时为 0。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetTotalDuration(long tweenId)
        {
            return Handler.GetTotalDuration(tweenId);
        }

        #endregion
    }
}