using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Moirai.Atropos
{
    internal sealed partial class DefaultTweenEngine
    {
        /// <summary>
        /// Tween 核心更新循环：结构体数组 + 版本号 ID 驱动全部活跃 tween，稳态 0 GC。
        /// </summary>
        /// <remarks>
        /// 静态状态由所有 <see cref="DefaultTweenEngine"/> 实例共享。 <br />
        /// 取值是时间的纯函数：每帧只推进 <see cref="TweenState.Clock"/>，再按时间重新求值，故支持寻址。 <br />
        /// 迭代取 <c>s_Count</c> 快照：回调中新建的 tween 下一帧才开始计时。 <br />
        /// 完成路径先回收再回调：回调内对旧 id 的 Stop/Complete 为 no-op，回调内 Create 复用同槽位安全。 <br />
        /// 用户回调统一 try/catch：单个回调异常不中断整帧更新。
        /// </remarks>
        internal static partial class TweenTask
        {
            private const int INITIAL_CAPACITY = 256;

            private static TweenState[] s_States;
            private static int[] s_Versions;
            private static bool[] s_InFree;
            private static readonly Stack<int> s_FreeIndices = new(64);
            private static int s_Count;
            private static int s_Capacity;

            // === WaitAsync 挂起注册表（仅在存在等待者时产生开销） ===
            private static readonly object s_AwaiterLock = new();
            private static readonly List<AwaiterEntry> s_Awaiters = new(4);

            static TweenTask()
            {
                s_States = new TweenState[INITIAL_CAPACITY];
                s_Versions = new int[INITIAL_CAPACITY];
                s_InFree = new bool[INITIAL_CAPACITY];
                s_Capacity = INITIAL_CAPACITY;
            }

            #region 静态重置 [STATIC RESET]

            /// <summary>
            /// 关闭域重载进入 Play 时的静态清理：清空槽位与代际版本，取消全部挂起 awaiter。
            /// </summary>
            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            internal static void ResetStatics()
            {
                s_Count = 0;
                s_FreeIndices.Clear();
                if (s_States != null) Array.Clear(s_States, 0, s_States.Length);
                if (s_Versions != null) Array.Clear(s_Versions, 0, s_Versions.Length);
                if (s_InFree != null) Array.Clear(s_InFree, 0, s_InFree.Length);

                lock (s_AwaiterLock)
                {
                    for (int i = 0; i < s_Awaiters.Count; i++)
                        s_Awaiters[i].Source.TrySetResult();
                    s_Awaiters.Clear();
                }
            }

            #endregion

            #region ID 编码 [ID ENCODING]

            /// <summary>
            /// 编码 tweenId：高 32 位为数组索引，低 32 位为版本号（从 1 起步，0 为无 tween 哨兵）。
            /// </summary>
            private static long EncodeId(int index, int version)
            {
                return ((long)index << 32) | (uint)version;
            }

            private static void DecodeId(long tweenId, out int index, out int version)
            {
                index = (int)(tweenId >> 32);
                version = (int)(tweenId & 0xFFFFFFFF);
            }

            private static bool IsValid(int index, int version)
            {
                return index >= 0 && index < s_Count
                    && s_States[index].IsActive
                    && s_Versions[index] == version;
            }

            #endregion

            #region 创建 [CREATE]

            /// <summary>
            /// 创建一个新的 tween，返回编码后的 tweenId。
            /// </summary>
            internal static long Create(in TweenState state)
            {
                Validate(in state);

                int index = FindFreeSlot();
                // 版本号在复用时递增（唯一递增点）：新 tween 的版本与所有历史 ID 不同。
                // 版本存放于独立数组，与槽位内容生命周期完全解耦。
                int version = unchecked(s_Versions[index] + 1);
                s_Versions[index] = version;

                s_States[index] = state;
                s_States[index].IsActive = true;
                return EncodeId(index, version);
            }

            private static void Validate(in TweenState state)
            {
                if (state.Duration < 0f)
                    throw new GameException("Tween duration must be >= 0 (0 = complete on first update).");
                if (state.Cycles < 1)
                    throw new GameException("Tween cycles must be >= 1.");
                if (state.StartDelay < 0f)
                    throw new GameException("Tween startDelay must be >= 0.");
            }

            private static int FindFreeSlot()
            {
                // 优先：空闲索引栈（O(1)，避免大量活跃 tween 时的线性扫描）
                while (s_FreeIndices.Count > 0)
                {
                    int idx = s_FreeIndices.Pop();
                    s_InFree[idx] = false;
                    if (!s_States[idx].IsActive)
                        return idx;
                }

                // 兜底：线性扫描（覆盖从未使用过、尚未入栈的槽位；跳过已在空闲栈中的槽位避免双归属）
                for (int i = 0; i < s_Count; i++)
                {
                    if (!s_States[i].IsActive && !s_InFree[i])
                        return i;
                }

                // 没有空闲槽位，扩容
                if (s_Count >= s_Capacity)
                {
                    s_Capacity *= 2;
                    Array.Resize(ref s_States, s_Capacity);
                    Array.Resize(ref s_Versions, s_Capacity);
                    Array.Resize(ref s_InFree, s_Capacity);
                }

                return s_Count++;
            }

            /// <summary>
            /// 回收槽位：重置状态并入空闲索引栈，同时结算该槽位的挂起 awaiter。
            /// </summary>
            /// <remarks>
            /// 不区分结束原因（完成/Stop/销毁/清理），awaiter 一律正常返回；仅外部 CancellationToken 取消等待路径以 OCE 结束。 <br />
            /// <c>s_InFree</c> 标记防止同一槽位被重复入栈。 <br />
            /// 序列句柄回收时成员一并回收，不触发成员回调。
            /// </remarks>
            private static void Recycle(int index)
            {
                TweenSequenceData sequence = s_States[index].Sequence;
                if (sequence != null) RecycleSequenceChildren(sequence);

                s_States[index].Reset();
                CompleteAwaiters(index);
                if (s_InFree[index]) return;

                s_InFree[index] = true;
                s_FreeIndices.Push(index);
            }

            #endregion

            #region 更新循环 [UPDATE LOOP]

            /// <summary>
            /// 每帧调用（PlayerLoopDriver 注入），驱动所有活跃 tween。
            /// </summary>
            internal static void Update()
            {
                Update(GameTime.deltaTime, GameTime.unscaledDeltaTime);
            }

            /// <summary>
            /// 时间步进注入版：EditMode 测试可直接驱动，不依赖引擎时间。
            /// </summary>
            internal static void Update(float deltaTime, float unscaledDeltaTime)
            {
                // 快照迭代：回调中新建的 tween 下一帧才开始计时，杜绝同帧级联
                int count = s_Count;

                for (int i = 0; i < count; i++)
                {
                    ref TweenState state = ref s_States[i];
                    if (!state.IsActive || state.InSequence) continue;

                    // 1. 目标已销毁 → 中断（kill），不触发 OnComplete：
                    //    与 DOTween/PrimeTween 语义对齐——回调继续持有已销毁目标只会抛 MissingReferenceException。
                    //    注意：ReferenceEquals 判真实引用存在，== 判 Unity 伪 null（已销毁）——
                    //    两个判断不可互换（`uo != null && uo == null` 两边互斥，永不触发）
                    var unityObject = state.UnityObject;
                    if (!ReferenceEquals(unityObject, null) && unityObject == null)
                    {
                        if (state.WarnIfTargetDestroyed)
                            LogUtility.Warning("Tween target destroyed before completion, tween killed. Operation: {0}", state.OperationType);
                        Recycle(i);
                        continue;
                    }

                    // 2. 暂停：冻结时间推进（含延迟）；销毁检测与回收语义不受暂停影响
                    if (state.IsPaused) continue;

                    // 3. 走字（起始延迟计入 Clock）
                    state.Clock += state.UseUnscaledTime ? unscaledDeltaTime : deltaTime;

                    // 4. 延迟期内不写值
                    if (state.HasDelay && state.Clock < state.StartDelay) continue;

                    double sinceStart = state.Clock - state.StartDelay;

                    // 5. 序列句柄：按序列时间求值全部成员
                    if (state.OperationType == TweenOperationType.Sequence)
                    {
                        AdvanceSequence(i);
                        continue;
                    }

                    // 6. 全部循环走完即完成；时长为 0 的补间首帧即完成（杜绝 NaN）
                    if (IsFinished(in state, sinceStart))
                    {
                        CompleteAt(i);
                        continue;
                    }

                    // 7. 按时间重新求值并写入目标
                    ApplyFrame(in state, sinceStart);
                }
            }

            /// <summary>
            /// 是否走完全部循环；时长为 0 的补间视为立即完成。
            /// </summary>
            private static bool IsFinished(in TweenState state, double sinceStart)
            {
                return state.Duration <= 0f || sinceStart >= (double)state.Duration * state.Cycles;
            }

            /// <summary>
            /// 按已播放时间写入一帧：定位周期与周期内进度。
            /// </summary>
            /// <remarks>调用方须保证时长为正且尚未走完。</remarks>
            private static void ApplyFrame(in TweenState state, double sinceStart)
            {
                double cycles = sinceStart / state.Duration;
                int cycle = (int)cycles;
                if (cycle >= state.Cycles) cycle = state.Cycles - 1;
                ApplyFrame(in state, cycle, (float)(cycles - cycle));
            }

            /// <summary>
            /// 写入指定周期的归一化进度；循环模式只改变缓动入参，不改写起止值。
            /// </summary>
            /// <remarks>
            /// Yoyo 回程等价于对调起止值后重放同一缓动；Rewind 回程是原轨迹的时间反演； <br />
            /// Incremental 每个周期把起止值整体平移一份差值。
            /// </remarks>
            private static void ApplyFrame(in TweenState state, int cycle, float normalized)
            {
                float eased;

                switch (state.CycleMode)
                {
                    case TweenUtility.ECycleMode.Yoyo when (cycle & 1) == 1:
                        eased = 1f - state.Ease.Evaluate(normalized);
                        break;

                    case TweenUtility.ECycleMode.Rewind when (cycle & 1) == 1:
                        eased = state.Ease.Evaluate(1f - normalized);
                        break;

                    case TweenUtility.ECycleMode.Incremental when cycle > 0:
                        TweenState shifted = state;
                        for (int i = 0; i < cycle; i++) ShiftByDelta(ref shifted);
                        ApplyValue(in shifted, shifted.Ease.Evaluate(normalized));
                        return;

                    default:
                        eased = state.Ease.Evaluate(normalized);
                        break;
                }

                ApplyValue(in state, eased);
            }

            private static void ShiftByDelta(ref TweenState state)
            {
                // Incremental：先取原始 delta，再整体平移起止值（连续递增）
                float dX = state.EndX - state.StartX;
                float dY = state.EndY - state.StartY;
                float dZ = state.EndZ - state.StartZ;
                float dE = state.EndExtra - state.StartExtra;
                Color dC = state.EndColor - state.StartColor;

                state.StartX = state.EndX;
                state.StartY = state.EndY;
                state.StartZ = state.EndZ;
                state.StartExtra = state.EndExtra;
                state.StartColor = state.EndColor;

                state.EndX += dX;
                state.EndY += dY;
                state.EndZ += dZ;
                state.EndExtra += dE;
                state.EndColor += dC;
            }

            /// <summary>
            /// 按已缓动的插值参数 <paramref name="t"/>（0 = 起点，1 = 终点）写入目标。
            /// </summary>
            private static void ApplyValue(in TweenState state, float t)
            {
                switch (state.OperationType)
                {
                    // === Transform Vector3 ===
                    case TweenOperationType.Position:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            float x = state.StartX + t * (state.EndX - state.StartX);
                            float y = state.StartY + t * (state.EndY - state.StartY);
                            float z = state.StartZ + t * (state.EndZ - state.StartZ);
                            trans.position = new Vector3(x, y, z);
                        }

                        break;
                    }
                    case TweenOperationType.LocalPosition:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            float x = state.StartX + t * (state.EndX - state.StartX);
                            float y = state.StartY + t * (state.EndY - state.StartY);
                            float z = state.StartZ + t * (state.EndZ - state.StartZ);
                            trans.localPosition = new Vector3(x, y, z);
                        }

                        break;
                    }
                    case TweenOperationType.ScaleVec3:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            float x = state.StartX + t * (state.EndX - state.StartX);
                            float y = state.StartY + t * (state.EndY - state.StartY);
                            float z = state.StartZ + t * (state.EndZ - state.StartZ);
                            trans.localScale = new Vector3(x, y, z);
                        }

                        break;
                    }

                    // === Transform Rotation Vector3 ===
                    case TweenOperationType.RotationVec3:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            float x = state.StartX + t * (state.EndX - state.StartX);
                            float y = state.StartY + t * (state.EndY - state.StartY);
                            float z = state.StartZ + t * (state.EndZ - state.StartZ);
                            trans.eulerAngles = new Vector3(x, y, z);
                        }

                        break;
                    }
                    case TweenOperationType.LocalRotationVec3:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            float x = state.StartX + t * (state.EndX - state.StartX);
                            float y = state.StartY + t * (state.EndY - state.StartY);
                            float z = state.StartZ + t * (state.EndZ - state.StartZ);
                            trans.localEulerAngles = new Vector3(x, y, z);
                        }

                        break;
                    }

                    // === Transform Rotation Quaternion ===
                    case TweenOperationType.RotationQuat:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Quaternion from = new Quaternion(state.StartX, state.StartY, state.StartZ,
                                state.StartExtra);
                            Quaternion to = new Quaternion(state.EndX, state.EndY, state.EndZ, state.EndExtra);
                            trans.rotation = Quaternion.Slerp(from, to, t);
                        }

                        break;
                    }
                    case TweenOperationType.LocalRotationQuat:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Quaternion from = new Quaternion(state.StartX, state.StartY, state.StartZ,
                                state.StartExtra);
                            Quaternion to = new Quaternion(state.EndX, state.EndY, state.EndZ, state.EndExtra);
                            trans.localRotation = Quaternion.Slerp(from, to, t);
                        }

                        break;
                    }

                    // === 单轴 float ===
                    case TweenOperationType.PositionX:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Vector3 pos = trans.position;
                            pos.x = state.StartX + t * (state.EndX - state.StartX);
                            trans.position = pos;
                        }

                        break;
                    }
                    case TweenOperationType.PositionY:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Vector3 pos = trans.position;
                            pos.y = state.StartY + t * (state.EndY - state.StartY);
                            trans.position = pos;
                        }

                        break;
                    }
                    case TweenOperationType.PositionZ:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Vector3 pos = trans.position;
                            pos.z = state.StartZ + t * (state.EndZ - state.StartZ);
                            trans.position = pos;
                        }

                        break;
                    }
                    case TweenOperationType.LocalPositionX:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Vector3 pos = trans.localPosition;
                            pos.x = state.StartX + t * (state.EndX - state.StartX);
                            trans.localPosition = pos;
                        }

                        break;
                    }
                    case TweenOperationType.LocalPositionY:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Vector3 pos = trans.localPosition;
                            pos.y = state.StartY + t * (state.EndY - state.StartY);
                            trans.localPosition = pos;
                        }

                        break;
                    }
                    case TweenOperationType.LocalPositionZ:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Vector3 pos = trans.localPosition;
                            pos.z = state.StartZ + t * (state.EndZ - state.StartZ);
                            trans.localPosition = pos;
                        }

                        break;
                    }
                    case TweenOperationType.ScaleX:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Vector3 s = trans.localScale;
                            s.x = state.StartX + t * (state.EndX - state.StartX);
                            trans.localScale = s;
                        }

                        break;
                    }
                    case TweenOperationType.ScaleY:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Vector3 s = trans.localScale;
                            s.y = state.StartY + t * (state.EndY - state.StartY);
                            trans.localScale = s;
                        }

                        break;
                    }
                    case TweenOperationType.ScaleZ:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            Vector3 s = trans.localScale;
                            s.z = state.StartZ + t * (state.EndZ - state.StartZ);
                            trans.localScale = s;
                        }

                        break;
                    }

                    // === Uniform Scale float ===
                    case TweenOperationType.ScaleFloat:
                    {
                        if (state.Target is Transform trans && trans != null)
                        {
                            float v = state.StartX + t * (state.EndX - state.StartX);
                            trans.localScale = new Vector3(v, v, v);
                        }

                        break;
                    }

                    // === SpriteRenderer ===
                    case TweenOperationType.SpriteColor:
                    {
                        if (state.Target is SpriteRenderer sr && sr != null)
                        {
                            sr.color = UnityEngine.Color.LerpUnclamped(state.StartColor, state.EndColor, t);
                        }

                        break;
                    }
                    case TweenOperationType.SpriteAlpha:
                    {
                        if (state.Target is SpriteRenderer sr && sr != null)
                        {
                            Color c = sr.color;
                            c.a = state.StartExtra + t * (state.EndExtra - state.StartExtra);
                            sr.color = c;
                        }

                        break;
                    }

                    // === Material ===
                    case TweenOperationType.MaterialColor:
                    {
                        if (state.Target is Material mat && mat != null)
                        {
                            mat.color = UnityEngine.Color.LerpUnclamped(state.StartColor, state.EndColor, t);
                        }

                        break;
                    }

                    // === UI ===
                    case TweenOperationType.UISliderValue:
                    {
                        if (state.Target is UnityEngine.UI.Slider slider && slider != null)
                        {
                            slider.value = state.StartX + t * (state.EndX - state.StartX);
                        }

                        break;
                    }
                    case TweenOperationType.UINormalizedPosition:
                    {
                        if (state.Target is UnityEngine.UI.ScrollRect sr && sr != null)
                        {
                            float x = state.StartX + t * (state.EndX - state.StartX);
                            float y = state.StartY + t * (state.EndY - state.StartY);
                            sr.normalizedPosition = new Vector2(x, y);
                        }

                        break;
                    }
                    case TweenOperationType.UIHNormalizedPosition:
                    {
                        if (state.Target is UnityEngine.UI.ScrollRect sr && sr != null)
                        {
                            Vector2 pos = sr.normalizedPosition;
                            pos.x = state.StartX + t * (state.EndX - state.StartX);
                            sr.normalizedPosition = pos;
                        }

                        break;
                    }
                    case TweenOperationType.UIVNormalizedPosition:
                    {
                        if (state.Target is UnityEngine.UI.ScrollRect sr && sr != null)
                        {
                            Vector2 pos = sr.normalizedPosition;
                            pos.y = state.StartY + t * (state.EndY - state.StartY);
                            sr.normalizedPosition = pos;
                        }

                        break;
                    }
                    case TweenOperationType.UIAnchoredPosition:
                    {
                        if (state.Target is RectTransform rt && rt != null)
                        {
                            float x = state.StartX + t * (state.EndX - state.StartX);
                            float y = state.StartY + t * (state.EndY - state.StartY);
                            rt.anchoredPosition = new Vector2(x, y);
                        }

                        break;
                    }
                    case TweenOperationType.UIAnchoredPositionX:
                    {
                        if (state.Target is RectTransform rt && rt != null)
                        {
                            Vector2 pos = rt.anchoredPosition;
                            pos.x = state.StartX + t * (state.EndX - state.StartX);
                            rt.anchoredPosition = pos;
                        }

                        break;
                    }
                    case TweenOperationType.UIAnchoredPositionY:
                    {
                        if (state.Target is RectTransform rt && rt != null)
                        {
                            Vector2 pos = rt.anchoredPosition;
                            pos.y = state.StartY + t * (state.EndY - state.StartY);
                            rt.anchoredPosition = pos;
                        }

                        break;
                    }
                    case TweenOperationType.UIAnchoredPosition3D:
                    {
                        if (state.Target is RectTransform rt && rt != null)
                        {
                            float x = state.StartX + t * (state.EndX - state.StartX);
                            float y = state.StartY + t * (state.EndY - state.StartY);
                            float z = state.StartZ + t * (state.EndZ - state.StartZ);
                            rt.anchoredPosition3D = new Vector3(x, y, z);
                        }

                        break;
                    }
                    case TweenOperationType.UISizeDelta:
                    {
                        if (state.Target is RectTransform rt && rt != null)
                        {
                            float x = state.StartX + t * (state.EndX - state.StartX);
                            float y = state.StartY + t * (state.EndY - state.StartY);
                            rt.sizeDelta = new Vector2(x, y);
                        }

                        break;
                    }
                    case TweenOperationType.UIColor:
                    {
                        if (state.Target is UnityEngine.UI.Graphic g && g != null)
                        {
                            g.color = UnityEngine.Color.LerpUnclamped(state.StartColor, state.EndColor, t);
                        }

                        break;
                    }
                    case TweenOperationType.UICanvasGroupAlpha:
                    {
                        if (state.Target is CanvasGroup cg && cg != null)
                        {
                            cg.alpha = state.StartExtra + t * (state.EndExtra - state.StartExtra);
                        }

                        break;
                    }
                    case TweenOperationType.UIGraphicAlpha:
                    {
                        if (state.Target is UnityEngine.UI.Graphic g && g != null)
                        {
                            Color c = g.color;
                            c.a = state.StartExtra + t * (state.EndExtra - state.StartExtra);
                            g.color = c;
                        }

                        break;
                    }
                    case TweenOperationType.UIFillAmount:
                    {
                        if (state.Target is UnityEngine.UI.Image img && img != null)
                        {
                            img.fillAmount = state.StartExtra + t * (state.EndExtra - state.StartExtra);
                        }

                        break;
                    }

                    // === BezierPath ===
                    case TweenOperationType.MoveBezierPath:
                    {
                        if (state.Target is Transform trans && trans != null && state.PathPoints != null)
                        {
                            trans.position = CalculateBezierPoint(t, state.PathPoints);
                        }

                        break;
                    }

                    // === Delay（仅等待，无实际值操作） ===
                    case TweenOperationType.Delay:
                        break;

                    // === Custom 回调 ===
                    case TweenOperationType.CustomFloat:
                    {
                        float val = state.StartX + t * (state.EndX - state.StartX);
                        var objectCallback = state.OnUpdateObjectFloat;
                        if (objectCallback != null) objectCallback(state.Target, val);
                        else state.OnUpdateFloat?.Invoke(val);
                        break;
                    }
                    case TweenOperationType.CustomInt:
                    {
                        int val = Mathf.RoundToInt(state.StartX + t * (state.EndX - state.StartX));
                        state.OnUpdateFloat?.Invoke(val);
                        break;
                    }
                    case TweenOperationType.CustomLong:
                    {
                        long val = (long)(state.StartX + t * (state.EndX - state.StartX));
                        state.OnUpdateFloat?.Invoke(val);
                        break;
                    }
                    case TweenOperationType.CustomVector3:
                    {
                        float x = state.StartX + t * (state.EndX - state.StartX);
                        float y = state.StartY + t * (state.EndY - state.StartY);
                        float z = state.StartZ + t * (state.EndZ - state.StartZ);
                        var objectCallback = state.OnUpdateObjectVector3;
                        if (objectCallback != null) objectCallback(state.Target, new Vector3(x, y, z));
                        else state.OnUpdateXYZ?.Invoke(x, y, z);
                        break;
                    }
                }
            }

            /// <summary>
            /// 完成路径统一入口：应用最后一个周期的终帧 → 回收 → 触发 OnComplete。
            /// </summary>
            /// <remarks>
            /// 先回收再回调：回调内对旧 id 的 Stop/Complete 因 IsActive 校验为 no-op，回调内 Create 复用本槽位亦安全。
            /// </remarks>
            private static void CompleteAt(int index)
            {
                if (s_States[index].OperationType == TweenOperationType.Sequence)
                {
                    CompleteSequence(index);
                    return;
                }

                ApplyFrame(in s_States[index], s_States[index].Cycles - 1, 1f);
                Action onComplete = s_States[index].OnComplete;
                Recycle(index);
                InvokeSafe(onComplete);
            }

            /// <summary>
            /// 用户回调统一入口：单个回调异常不中断整帧更新（商业库惯例：捕获并记录）。
            /// </summary>
            private static void InvokeSafe(Action callback)
            {
                if (callback == null) return;

                try
                {
                    callback();
                }
                catch (Exception e)
                {
                    LogUtility.Error("Tween callback threw an exception: {0}", e);
                }
            }

            #endregion

            #region 查询与控制 [QUERY & CONTROL]

            internal static bool IsAlive(long tweenId)
            {
                DecodeId(tweenId, out int index, out int version);
                return IsValid(index, version);
            }

            internal static bool IsTweening(object target)
            {
                for (int i = 0; i < s_Count; i++)
                {
                    ref TweenState state = ref s_States[i];
                    if (state.IsActive && ReferenceEquals(state.Target, target))
                        return true;
                }

                return false;
            }

            internal static int GetTweenCount(object target)
            {
                int count = 0;
                for (int i = 0; i < s_Count; i++)
                {
                    ref TweenState state = ref s_States[i];
                    if (state.IsActive && ReferenceEquals(state.Target, target))
                        count++;
                }

                return count;
            }

            /// <summary>
            /// 停止 = 中断：不触发 OnComplete；挂起 awaiter 正常返回（不区分结束原因）。
            /// </summary>
            internal static void Stop(long tweenId)
            {
                DecodeId(tweenId, out int index, out int version);
                if (IsValid(index, version))
                {
                    Recycle(index);
                }
            }

            /// <summary>
            /// 立即完成：跳到最后一个周期的终帧并触发 OnComplete（与自然完成同语义）。
            /// </summary>
            internal static void Complete(long tweenId)
            {
                DecodeId(tweenId, out int index, out int version);
                if (IsValid(index, version))
                {
                    CompleteAt(index);
                }
            }

            internal static int StopAll(object target)
            {
                int count = 0;
                for (int i = 0; i < s_Count; i++)
                {
                    ref TweenState state = ref s_States[i];
                    if (state.IsActive && (target == null || ReferenceEquals(state.Target, target)))
                    {
                        Recycle(i);
                        count++;
                    }
                }

                return count;
            }

            internal static int CompleteAll(object target)
            {
                int count = 0;
                // 快照：回调中新建的 tween 不在本轮完成范围内（防级联/死循环）
                int total = s_Count;
                for (int i = 0; i < total; i++)
                {
                    ref TweenState state = ref s_States[i];
                    if (state.IsActive && (target == null || ReferenceEquals(state.Target, target)))
                    {
                        CompleteAt(i);
                        count++;
                    }
                }

                return count;
            }

            /// <summary>
            /// 寻址：把补间拨到创建后第 <paramref name="time"/> 秒并按该时刻重新求值（越界钳到首尾）。
            /// </summary>
            /// <remarks>
            /// 取值是时间的纯函数，前后拨动都得到同一时刻的值。 <br />
            /// 拨到结尾：运行中即完成（回调一次）；暂停中停在终帧并保持存活，恢复后下一帧完成。 <br />
            /// 拨进起始延迟期钉在起点值。序列句柄连同成员一起寻址；序列成员的时间由所属序列决定，单独寻址无效。
            /// </remarks>
            internal static void Seek(long tweenId, float time)
            {
                DecodeId(tweenId, out int index, out int version);
                if (!IsValid(index, version)) return;

                ref TweenState state = ref s_States[index];
                if (state.InSequence) return;

                state.Clock = Mathf.Clamp(time, 0f, state.StartDelay + state.Duration * state.Cycles);
                if (state.HasDelay && state.Clock < state.StartDelay)
                {
                    // 寻址进延迟期：钉在起点值，与其他 scrub 语义一致
                    ApplyFrame(in state, 0, 0f);
                    return;
                }

                bool isSequence = state.OperationType == TweenOperationType.Sequence;
                double sinceStart = state.Clock - state.StartDelay;
                if (!IsFinished(in state, sinceStart))
                {
                    if (isSequence) EvaluateSequenceAt(index, sinceStart, !state.IsPaused);
                    else ApplyFrame(in state, sinceStart);
                    return;
                }

                // 拨到结尾：运行中即完成；暂停中停在终帧，不回收不回调
                if (!state.IsPaused)
                {
                    CompleteAt(index);
                    return;
                }

                if (isSequence) EvaluateSequenceAt(index, sinceStart, false);
                else ApplyFrame(in state, state.Cycles - 1, 1f);
            }

            /// <summary>
            /// 补间的总时长（秒）：起始延迟加全部循环；句柄已失效时为 0。
            /// </summary>
            internal static float GetTotalDuration(long tweenId)
            {
                DecodeId(tweenId, out int index, out int version);
                if (!IsValid(index, version)) return 0f;

                ref TweenState state = ref s_States[index];
                return state.StartDelay + state.Duration * state.Cycles;
            }

            internal static void ReleaseUnused()
            {
                for (int i = 0; i < s_Count; i++)
                {
                    ref TweenState state = ref s_States[i];
                    if (!state.IsActive) continue;

                    // 清理已销毁目标的 tween（常态路径已由 Update 即时处理，此处为兜底）。
                    // ReferenceEquals + Unity 伪 null 组合判断（同 Update 第 1 步）
                    var uo = state.UnityObject;
                    if (!ReferenceEquals(uo, null) && uo == null)
                    {
                        Recycle(i);
                    }
                }

                // 注：尾部压缩已移除——空闲槽位由 s_FreeIndices 管理，
                // 压缩 s_Count 会使栈中 >= s_Count 的索引失效，导致 tween 不可见。
            }

            #endregion

            #region 暂停与等待 [PAUSE & AWAIT]

            /// <summary>
            /// 暂停指定 tween（冻结时间推进，含延迟倒计时）。死 id 静默 no-op。
            /// </summary>
            internal static void Pause(long tweenId)
            {
                DecodeId(tweenId, out int index, out int version);
                if (IsValid(index, version))
                    s_States[index].IsPaused = true;
            }

            /// <summary>
            /// 恢复指定 tween。死 id 或未暂停时静默 no-op。
            /// </summary>
            internal static void Resume(long tweenId)
            {
                DecodeId(tweenId, out int index, out int version);
                if (IsValid(index, version))
                    s_States[index].IsPaused = false;
            }

            /// <summary>
            /// 等待 tween 结束（UniTask，即时信号版）。
            /// </summary>
            /// <remarks>
            /// 任何结束原因（自然完成/Complete/Stop/目标销毁/清理）均正常返回，不区分死因；仅外部 CancellationToken 取消抛 <br />
            /// <see cref="OperationCanceledException"/>（放弃等待， <br />
            /// tween 不受影响）。 <br />
            /// 已结束的 id 立即完成；注册表仅在存在等待者时产生开销。
            /// </remarks>
            internal static UniTask WaitAsync(long tweenId, CancellationToken cancellationToken)
            {
                DecodeId(tweenId, out int index, out int version);
                if (!IsValid(index, version))
                    return UniTask.CompletedTask;
                if (cancellationToken.IsCancellationRequested)
                    return UniTask.FromCanceled(cancellationToken);

                var source = AutoResetUniTaskCompletionSource.Create();
                var entry = new AwaiterEntry { Slot = index, Source = source };
                lock (s_AwaiterLock)
                {
                    s_Awaiters.Add(entry);
                    // static lambda + state 对象：委托缓存复用，仅 entry 一次堆分配
                    entry.Registration = cancellationToken.Register(static obj =>
                    {
                        var e = (AwaiterEntry)obj;
                        e.Registration.Dispose();
                        lock (s_AwaiterLock)
                        {
                            if (s_Awaiters.Remove(e))
                                e.Source.TrySetCanceled();
                        }
                    }, entry);
                }

                return source.Task;
            }

            /// <summary>挂起的 awaiter 数量（测试用泄漏检测）。</summary>
            internal static int PendingAwaiterCount
            {
                get
                {
                    lock (s_AwaiterLock) return s_Awaiters.Count;
                }
            }

            /// <summary>
            /// 结算指定槽位的全部挂起 awaiter（Recycle 时调用，统一正常完成）。
            /// </summary>
            /// <remarks>池化 source 的版本守卫保证后续陈旧 TrySet* 全部为 no-op。</remarks>
            private static void CompleteAwaiters(int slot)
            {
                lock (s_AwaiterLock)
                {
                    for (int i = s_Awaiters.Count - 1; i >= 0; i--)
                    {
                        var entry = s_Awaiters[i];
                        if (entry.Slot != slot) continue;

                        s_Awaiters.RemoveAt(i);
                        entry.Registration.Dispose();
                        entry.Source.TrySetResult();
                    }
                }
            }

            private sealed class AwaiterEntry
            {
                public int Slot;
                public AutoResetUniTaskCompletionSource Source;
                public CancellationTokenRegistration Registration;
            }

            #endregion

            #region 贝塞尔 [BEZIER]

            /// <summary>De Casteljau 算法计算 N 阶贝塞尔曲线：无 Pow/二项式系数，复用静态缓冲（按需扩容），0 GC。</summary>
            private static Vector3[] s_BezierScratch;

            private static Vector3 CalculateBezierPoint(float t, Vector3[] points)
            {
                int n = points.Length - 1;
                if (n < 0) return Vector3.zero;
                if (n == 0) return points[0];

                if (s_BezierScratch == null || s_BezierScratch.Length < points.Length)
                    s_BezierScratch = new Vector3[Mathf.NextPowerOfTwo(points.Length)];

                Array.Copy(points, s_BezierScratch, points.Length);
                float u = 1f - t;
                for (int k = n; k >= 1; k--)
                {
                    for (int i = 0; i < k; i++)
                    {
                        s_BezierScratch[i] = u * s_BezierScratch[i] + t * s_BezierScratch[i + 1];
                    }
                }

                return s_BezierScratch[0];
            }

            #endregion
        }
    }
}
