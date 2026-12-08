using System;
using UnityEngine;

namespace Moirai.Atropos
{
    internal sealed partial class DefaultTweenEngine
    {
        /// <summary>
        /// Tween 操作类型标记。
        /// </summary>
        internal enum TweenOperationType : byte
        {
            None = 0,

            // Transform — Vector3
            Position,
            LocalPosition,
            RotationVec3,
            LocalRotationVec3,
            ScaleVec3,

            // Transform — 单轴 float
            PositionX,
            PositionY,
            PositionZ,
            LocalPositionX,
            LocalPositionY,
            LocalPositionZ,
            ScaleX,
            ScaleY,
            ScaleZ,

            // Transform — float (Uniform Scale)
            ScaleFloat,

            // Transform — Quaternion
            RotationQuat,
            LocalRotationQuat,

            // SpriteRenderer
            SpriteColor,
            SpriteAlpha,

            // Material
            MaterialColor,

            // UI
            UISliderValue,
            UINormalizedPosition,
            UIHNormalizedPosition,
            UIVNormalizedPosition,
            UIAnchoredPosition,
            UIAnchoredPositionX,
            UIAnchoredPositionY,
            UIAnchoredPosition3D,
            UISizeDelta,
            UIColor,
            UICanvasGroupAlpha,
            UIGraphicAlpha,
            UIFillAmount,

            // Bezier
            MoveBezierPath,

            // Delay
            Delay,

            // Custom
            CustomFloat,
            CustomInt,
            CustomLong,
            CustomVector3,

            // Sequence
            Sequence,
        }

        /// <summary>
        /// Tween 核心数据结构：值类型，保存在连续数组中，无堆分配。
        /// </summary>
        /// <remarks>
        /// 版本号不在本结构内，而存放于 <see cref="TweenTask"/> 的独立 <c>s_Versions</c> 数组，
        /// 故 <see cref="Reset"/> 可用 <c>this = default</c> 整体覆盖而不破坏 tweenId 的代际唯一性。 <br />
        /// 取值是 <see cref="Clock"/> 的纯函数：起止值与循环模式不随播放改写，任意时刻都能按时间重新求值。
        /// </remarks>
        internal struct TweenState
        {
            #region 时间 [TIMING]

            /// <summary>自创建起累计的时间（秒），含起始延迟；暂停时不走字。</summary>
            public float Clock;

            public float Duration;
            public float StartDelay;

            public TweenEase Ease;

            #endregion

            #region 循环 [CYCLING]

            public int Cycles;
            public TweenUtility.ECycleMode CycleMode;

            #endregion

            #region 标志 [FLAGS]

            public bool IsActive;

            /// <summary>暂停标志：Update 循环冻结时间推进（含起始延迟）。由 Pause/Resume API 维护。</summary>
            public bool IsPaused;

            public bool UseUnscaledTime;
            public bool HasDelay;

            /// <summary>目标先于补间销毁时是否记录告警（Delay API 的 warnIfTargetDestroyed）。</summary>
            public bool WarnIfTargetDestroyed;

            /// <summary>序列成员：主循环跳过，由所属序列按序列时间求值。</summary>
            public bool InSequence;

            /// <summary>序列成员的 OnComplete 已触发；回卷进区间后清零，下一轮可再触发。</summary>
            public bool HasCompleted;

            #endregion

            #region 目标 [TARGET]

            /// <summary>目标引用（reference type — 不装箱）。</summary>
            public object Target;

            /// <summary>UnityEngine.Object 视图：非 Unity 目标为 null，用于销毁检测。</summary>
            public UnityEngine.Object UnityObject;

            #endregion

            #region 值 [VALUES]

            public float StartX, StartY, StartZ;
            public float EndX, EndY, EndZ;

            /// <summary>额外标量（Color alpha / float tween / Uniform scale）。</summary>
            public float StartExtra;
            public float EndExtra;

            public Color StartColor;
            public Color EndColor;

            /// <summary>路径点（仅 BezierPath 使用，其余为 null）。</summary>
            public Vector3[] PathPoints;

            #endregion

            #region 回调 [CALLBACKS]

            public Action OnComplete;
            public Action<float> OnUpdateFloat;
            public Action<float, float, float> OnUpdateXYZ;

            // 0GC object 路径：直接持有 object 目标，static lambda / 方法组时无闭包分配
            public Action<object, float> OnUpdateObjectFloat;
            public Action<object, Vector3> OnUpdateObjectVector3;

            #endregion

            #region 序列 [SEQUENCE]

            /// <summary>序列编排数据（仅序列句柄持有，其余为 null）。</summary>
            public TweenSequenceData Sequence;

            #endregion

            #region 类型 [TYPE]

            public TweenOperationType OperationType;

            #endregion

            /// <summary>
            /// 重置为默认值（回收时调用）。整体覆盖安全：版本号在外部数组，不受影响。
            /// </summary>
            public void Reset()
            {
                this = default;
            }
        }
    }
}
