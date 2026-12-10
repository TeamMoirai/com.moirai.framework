using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.UI.Core;
using UnityEngine;

namespace Moirai.Samples.UITransition
{
    /// <summary>
    /// 预设过渡组件：挂在窗口预制体根节点上，把开关窗动画配置化，无需为每个窗口写代码。
    /// </summary>
    /// <remarks>
    /// <para><b>接入方式</b>：窗口类实现 <see cref="IUITransitionProvider"/>，在 <c>OnViewReady</c> 里从视图根取本组件返回即可
    /// （见 <see cref="UIPresetTransitionExtensions.GetPresetTransition"/>）；不实现则保持瞬时档，行为与未加本组件时一致。</para>
    /// <para><b>语义</b>：档位只描述「关闭态」，开启态一律回到预制体作者的原始外观，因此进出方向由同一份配置决定。
    /// 播放起点取当前实时外观而非固定起点——被重开或新一轮过渡接管时不会跳变。</para>
    /// <para><b>驱动</b>：逐帧经 <see cref="UniTask"/> 的 Update 时点推进，不占用 MonoBehaviour.Update，
    /// 与框架帧驱动同源；取消令牌由开/关窗协调器按窗口代次给出。</para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class UGUIPresetTransitionBehaviour : MonoBehaviour, IUITransition
    {
        /// <summary>逐帧推进的帧数上限：防止时间被外部冻结（timeScale=0 且用缩放时间）时永不结束。</summary>
        private const int MAX_FRAMES = 600;

        /// <summary>提示条的默认上浮距离（像素）。</summary>
        private const float TOAST_OFFSET = 32f;

        [Header("档位")]
        [Tooltip("开窗档位：只描述关闭态外观，开启态回到预制体原始外观")]
        [SerializeField] private EUITransitionPreset m_OpenPreset = EUITransitionPreset.Fade;

        [Tooltip("关窗档位")]
        [SerializeField] private EUITransitionPreset m_ClosePreset = EUITransitionPreset.Fade;

        [Header("时长与曲线")]
        [Tooltip("开窗时长（秒）；不大于 0 表示瞬时")]
        [SerializeField, Min(0f)] private float m_OpenDuration = 0.18f;

        [Tooltip("关窗时长（秒）；不大于 0 表示瞬时")]
        [SerializeField, Min(0f)] private float m_CloseDuration = 0.12f;

        [Tooltip("缓动曲线")]
        [SerializeField] private TweenUtility.EEase m_Ease = TweenUtility.EEase.OutCubic;

        [Tooltip("勾选后不吃 Time.timeScale：UI 过渡通常在暂停时仍要播完")]
        [SerializeField] private bool m_UseUnscaledTime = true;

        [Header("档位参数")]
        [Tooltip("缩放档的起始比例")]
        [SerializeField, Range(0.5f, 1f)] private float m_ScaleFrom = 0.92f;

        [Tooltip("滑入档的位移像素；0 表示按自身宽/高自动取")]
        [SerializeField, Min(0f)] private float m_SlideDistance = 0f;

        private RectTransform _rect;
        private CanvasGroup _canvasGroup;
        private bool _isBound;
        private bool _isMissingRect;
        private VisualState _rest;

        /// <summary>外观三通道快照：位置、缩放、透明度。</summary>
        private struct VisualState
        {
            internal Vector2 AnchoredPosition;
            internal Vector3 LocalScale;
            internal float Alpha;

            internal static VisualState Lerp(in VisualState from, in VisualState to, float eased)
            {
                return new VisualState
                {
                    AnchoredPosition = Vector2.LerpUnclamped(from.AnchoredPosition, to.AnchoredPosition, eased),
                    LocalScale = Vector3.LerpUnclamped(from.LocalScale, to.LocalScale, eased),
                    Alpha = Mathf.Clamp01(Mathf.LerpUnclamped(from.Alpha, to.Alpha, eased)),
                };
            }
        }

        #region 契约 [CONTRACT]

        /// <inheritdoc />
        public async UniTask Play(bool open, CancellationToken ct)
        {
            EUITransitionPreset preset = open ? m_OpenPreset : m_ClosePreset;
            float duration = open ? m_OpenDuration : m_CloseDuration;

            if (!EnsureBindings() || preset == EUITransitionPreset.None || duration <= 0f)
            {
                Snap(open);
                return;
            }

            VisualState from = Capture();
            VisualState to = open ? _rest : Hidden(preset);

            float elapsed = 0f;
            var frames = 0;
            while (elapsed < duration && frames++ < MAX_FRAMES)
            {
                ct.ThrowIfCancellationRequested();
                await UniTask.Yield(PlayerLoopTiming.Update, ct);

                float delta = m_UseUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                if (delta <= 0f)
                {
                    continue;
                }

                elapsed += delta;
                Apply(VisualState.Lerp(from, to, new TweenEase(m_Ease).Evaluate(elapsed / duration)));
            }

            // 收尾必须落到精确终态：逐帧插值的最后一帧通常差一点
            Apply(to);
        }

        /// <inheritdoc />
        public void Snap(bool open)
        {
            if (!EnsureBindings())
            {
                return;
            }

            Apply(open ? _rest : Hidden(open ? m_OpenPreset : m_ClosePreset));
        }

        #endregion

        #region 外观求值 [APPEARANCE]

        /// <summary>确保绑定到自身 RectTransform / CanvasGroup，并记录预制体原始外观（只做一次）。</summary>
        private bool EnsureBindings()
        {
            if (_isBound)
            {
                return !_isMissingRect;
            }

            _isBound = true;
            _rect = transform as RectTransform;
            if (_rect == null)
            {
                _isMissingRect = true;
                Debug.LogWarning($"[UGUIPresetTransition] '{name}' 根节点不是 RectTransform，预设过渡已退化为瞬时。", this);
                return false;
            }

            _canvasGroup = GetComponent<CanvasGroup>();
            if (_canvasGroup == null && (NeedsAlpha(m_OpenPreset) || NeedsAlpha(m_ClosePreset)))
            {
                // 只有涉及透明度的档位才补 CanvasGroup：不让纯位移窗口白白多一个 Canvas 批次
                _canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }

            _rest = new VisualState
            {
                AnchoredPosition = _rect.anchoredPosition,
                LocalScale = _rect.localScale,
                Alpha = _canvasGroup != null ? _canvasGroup.alpha : 1f,
            };

            return true;
        }

        private VisualState Capture()
        {
            return new VisualState
            {
                AnchoredPosition = _rect.anchoredPosition,
                LocalScale = _rect.localScale,
                Alpha = _canvasGroup != null ? _canvasGroup.alpha : 1f,
            };
        }

        private void Apply(in VisualState state)
        {
            if (_rect != null)
            {
                _rect.anchoredPosition = state.AnchoredPosition;
                _rect.localScale = state.LocalScale;
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = state.Alpha;
            }
        }

        /// <summary>按档位算出关闭态外观（以原始外观为基准）。</summary>
        private VisualState Hidden(EUITransitionPreset preset)
        {
            VisualState hidden = _rest;

            switch (preset)
            {
                case EUITransitionPreset.Fade:
                    hidden.Alpha = 0f;
                    break;

                case EUITransitionPreset.Scale:
                    hidden.LocalScale = _rest.LocalScale * m_ScaleFrom;
                    break;

                case EUITransitionPreset.FadeScale:
                    hidden.Alpha = 0f;
                    hidden.LocalScale = _rest.LocalScale * m_ScaleFrom;
                    break;

                case EUITransitionPreset.SlideFromBottom:
                    hidden.AnchoredPosition = _rest.AnchoredPosition + new Vector2(0f, -SlideY());
                    break;

                case EUITransitionPreset.SlideFromTop:
                    hidden.AnchoredPosition = _rest.AnchoredPosition + new Vector2(0f, SlideY());
                    break;

                case EUITransitionPreset.SlideFromLeft:
                    hidden.AnchoredPosition = _rest.AnchoredPosition + new Vector2(-SlideX(), 0f);
                    break;

                case EUITransitionPreset.SlideFromRight:
                    hidden.AnchoredPosition = _rest.AnchoredPosition + new Vector2(SlideX(), 0f);
                    break;

                case EUITransitionPreset.Toast:
                    hidden.Alpha = 0f;
                    hidden.LocalScale = _rest.LocalScale * m_ScaleFrom;
                    hidden.AnchoredPosition = _rest.AnchoredPosition + new Vector2(0f, -TOAST_OFFSET);
                    break;
            }

            return hidden;
        }

        private float SlideY()
        {
            return m_SlideDistance > 0f ? m_SlideDistance : (_rect != null ? _rect.rect.height : 0f);
        }

        private float SlideX()
        {
            return m_SlideDistance > 0f ? m_SlideDistance : (_rect != null ? _rect.rect.width : 0f);
        }

        private static bool NeedsAlpha(EUITransitionPreset preset)
        {
            return preset == EUITransitionPreset.Fade
                   || preset == EUITransitionPreset.FadeScale
                   || preset == EUITransitionPreset.Toast;
        }

        #endregion
    }
}
