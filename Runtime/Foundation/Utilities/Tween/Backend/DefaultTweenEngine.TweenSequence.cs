using System;
using UnityEngine;

namespace Moirai.Atropos
{
    internal sealed partial class DefaultTweenEngine
    {
        /// <summary>
        /// 补间序列：一个序列句柄托管多个成员补间，按序列时间统一求值。
        /// </summary>
        /// <remarks>
        /// partial 拆分自 <see cref="TweenTask"/>——序列句柄自身走主循环，成员在主循环里被跳过。 <br />
        /// 成员的本地时间 = 序列时间 − 成员起点，成员自身的延迟、循环与缓动照常生效。 <br />
        /// 成员句柄的寿命随序列句柄：序列停止、完成时成员一并回收。
        /// </remarks>
        internal static partial class TweenTask
        {
            #region 创建 [CREATE]

            /// <summary>
            /// 把一组已创建的补间编成序列并返回序列句柄。
            /// </summary>
            /// <remarks>序列时长取最晚成员的结束点；Incremental 作用于单个补间的起止值，对序列没有意义，故不支持。</remarks>
            internal static long CreateSequence(ReadOnlySpan<long> tweenIds, ReadOnlySpan<float> offsets,
                float startDelay, int cycles, TweenUtility.ECycleMode cycleMode, in TweenEase ease,
                bool useUnscaledTime, Action onComplete)
            {
                if (tweenIds.Length != offsets.Length)
                    throw new GameException("Tween sequence tweenIds and offsets must have the same length.");
                if (tweenIds.Length == 0)
                    throw new GameException("Tween sequence needs at least one tween.");
                if (cycles < 1)
                    throw new GameException("Tween cycles must be >= 1.");
                if (startDelay < 0f)
                    throw new GameException("Tween startDelay must be >= 0.");
                if (cycleMode == TweenUtility.ECycleMode.Incremental)
                    throw new GameException("Tween sequence does not support Incremental cycle mode.");

                // 先校验后接管：任一成员非法时不留下半接管状态
                float length = 0f;
                for (int i = 0; i < tweenIds.Length; i++)
                {
                    DecodeId(tweenIds[i], out int index, out int version);
                    if (!IsValid(index, version))
                        throw new GameException("Tween sequence member is not alive.");
                    if (s_States[index].InSequence)
                        throw new GameException("Tween sequence member already belongs to a sequence.");
                    if (s_States[index].OperationType == TweenOperationType.Sequence)
                        throw new GameException("Tween sequence cannot be nested.");
                    if (offsets[i] < 0f)
                        throw new GameException("Tween sequence offset must be >= 0.");

                    length = Mathf.Max(length, offsets[i] + GetTotalDuration(tweenIds[i]));
                }

                var state = new TweenState
                {
                    OperationType = TweenOperationType.Sequence,
                    Duration = length,
                    Cycles = cycles,
                    CycleMode = cycleMode,
                    Ease = ease,
                    HasDelay = startDelay > 0f,
                    StartDelay = startDelay,
                    UseUnscaledTime = useUnscaledTime,
                    OnComplete = onComplete,
                    Sequence = new TweenSequenceData
                    {
                        TweenIds = tweenIds.ToArray(),
                        Offsets = offsets.ToArray(),
                        Count = tweenIds.Length,
                        Length = length,
                    },
                };
                long sequenceId = Create(in state);
                for (int i = 0; i < tweenIds.Length; i++)
                {
                    DecodeId(tweenIds[i], out int index, out _);
                    s_States[index].InSequence = true;
                }

                return sequenceId;
            }

            #endregion

            #region 求值 [EVALUATION]

            /// <summary>
            /// 主循环推进一个序列句柄：走完即完成，否则按序列时间求值全部成员。
            /// </summary>
            private static void AdvanceSequence(int index)
            {
                double sinceStart = s_States[index].Clock - s_States[index].StartDelay;
                if (IsFinished(in s_States[index], sinceStart))
                {
                    CompleteSequence(index);
                    return;
                }

                EvaluateSequenceAt(index, sinceStart, true);
            }

            /// <summary>
            /// 把序列时间映射到各成员并求值。
            /// </summary>
            /// <remarks>
            /// 序列的缓动与循环模式作用在整体进度上：回程周期成员沿各自轨迹倒放。 <br />
            /// <paramref name="fireCompletion"/> 为假时只写值，不触发成员回调（暂停中寻址）。 <br />
            /// 成员回调可能停掉序列或新建补间挪动槽位表：序列状态按值拷贝，每轮回调后重验句柄。
            /// </remarks>
            private static void EvaluateSequenceAt(int index, double sinceStart, bool fireCompletion)
            {
                TweenSequenceData sequence = s_States[index].Sequence;
                TweenState parent = s_States[index];
                int version = s_Versions[index];

                double cycles = parent.Duration > 0f ? sinceStart / parent.Duration : 0d;
                int cycle = (int)cycles;
                if (cycle >= parent.Cycles) cycle = parent.Cycles - 1;
                float normalized = (float)(cycles - cycle);

                float progress;
                switch (parent.CycleMode)
                {
                    case TweenUtility.ECycleMode.Yoyo when (cycle & 1) == 1:
                        progress = 1f - parent.Ease.Evaluate(normalized);
                        break;

                    case TweenUtility.ECycleMode.Rewind when (cycle & 1) == 1:
                        progress = parent.Ease.Evaluate(1f - normalized);
                        break;

                    default:
                        progress = parent.Ease.Evaluate(normalized);
                        break;
                }

                float localTime = progress * sequence.Length;
                for (int i = 0; i < sequence.Count; i++)
                {
                    EvaluateChild(sequence.TweenIds[i], localTime - sequence.Offsets[i], fireCompletion);
                    if (s_Versions[index] != version || !s_States[index].IsActive) return;
                }
            }

            /// <summary>
            /// 按成员本地时间求值一个成员；本地时间为负表示尚未到起点，不写值。
            /// </summary>
            /// <remarks>走到结尾的成员落在终帧并触发一次 OnComplete；被拨回区间内后清零，下一轮可再触发。</remarks>
            private static void EvaluateChild(long tweenId, double localTime, bool fireCompletion)
            {
                DecodeId(tweenId, out int index, out int version);
                if (!IsValid(index, version)) return;

                // 目标销毁即移出序列（同主循环的 kill 语义，不触发回调）
                var unityObject = s_States[index].UnityObject;
                if (!ReferenceEquals(unityObject, null) && unityObject == null)
                {
                    if (s_States[index].WarnIfTargetDestroyed)
                        LogUtility.Warning("Tween target destroyed before completion, tween killed. Operation: {0}",
                            s_States[index].OperationType);
                    Recycle(index);
                    return;
                }

                ref TweenState member = ref s_States[index];
                if (localTime < 0d || (member.HasDelay && localTime < member.StartDelay))
                {
                    // 未开始的成员钉在起点值：回卷 scrub 时不得残留上一轮的终值
                    member.HasCompleted = false;
                    ApplyFrame(in member, 0, 0f);
                    return;
                }

                double sinceStart = localTime - member.StartDelay;
                if (!IsFinished(in member, sinceStart))
                {
                    member.HasCompleted = false;
                    ApplyFrame(in member, sinceStart);
                    return;
                }

                ApplyFrame(in member, member.Cycles - 1, 1f);
                if (!fireCompletion || member.HasCompleted) return;

                // 回调前落状态：回调可能停掉序列或复用本槽位，此后不再经 member 写状态
                member.HasCompleted = true;
                Action onComplete = member.OnComplete;
                CompleteAwaiters(index);
                InvokeSafe(onComplete);
            }

            /// <summary>
            /// 序列完成：成员逐一落到终帧（未触发过的回调在此补发）并回收，随后序列句柄自身完成。
            /// </summary>
            private static void CompleteSequence(int index)
            {
                TweenSequenceData sequence = s_States[index].Sequence;
                int version = s_Versions[index];

                for (int i = 0; i < sequence.Count; i++)
                {
                    DecodeId(sequence.TweenIds[i], out int memberIndex, out int memberVersion);
                    if (!IsValid(memberIndex, memberVersion)) continue;

                    Action onComplete = s_States[memberIndex].HasCompleted ? null : s_States[memberIndex].OnComplete;
                    ApplyFrame(in s_States[memberIndex], s_States[memberIndex].Cycles - 1, 1f);
                    Recycle(memberIndex);
                    InvokeSafe(onComplete);

                    // 成员回调可能停掉序列或新建补间复用序列槽位：句柄失效即止
                    if (s_Versions[index] != version || !s_States[index].IsActive) return;
                }

                Action onSequenceComplete = s_States[index].OnComplete;
                Recycle(index);
                InvokeSafe(onSequenceComplete);
            }

            /// <summary>
            /// 回收序列的全部成员，不触发回调。
            /// </summary>
            private static void RecycleSequenceChildren(TweenSequenceData sequence)
            {
                for (int i = 0; i < sequence.Count; i++)
                {
                    DecodeId(sequence.TweenIds[i], out int index, out int version);
                    if (IsValid(index, version)) Recycle(index);
                }
            }

            #endregion
        }
    }
}
