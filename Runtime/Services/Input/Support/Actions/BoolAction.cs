using System.Runtime.CompilerServices;
using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 此结构体包含所有按钮状态，这些状态会逐帧进行更新。
    /// </summary>
    /// <remarks>
    /// 帧序契约：每帧先写入 <see cref="Value"/>，再调用 <see cref="Update"/>，随后读取
    /// <see cref="Started"/>/<see cref="Canceled"/> 等状态，最后调用 <see cref="Reset"/> 清除边沿标志（或帧首 Reset 后采样再 Update）。 <br />
    /// <see cref="Update"/> 内部以上一次值与上一帧边沿为基准累积，不调用 <see cref="Reset"/> 会使 <see cref="Started"/> 恒为 true。
    /// </remarks>
    [System.Serializable]
    public struct BoolAction
    {
        [SerializeField] private bool m_Value;

        /// <summary>动作的当前值。</summary>
        public bool Value
        {
            get => m_Value;
            set => m_Value = value;
        }

        /// <summary>如果值从 <c>false</c> 转变为 <c>true</c>（例如按钮按下），则返回 <c>true</c>。</summary>
        public bool Started { get; private set; }

        /// <summary>如果值从 <c>true</c> 转变为 <c>false</c>（例如按钮释放），则返回 <c>true</c>。</summary>
        public bool Canceled { get; private set; }

        /// <summary>自上次 <see cref="Started"/> 标志设置以来经过的时间。</summary>
        public float StartedElapsedTime { get; private set; }

        /// <summary>自上次 <see cref="Canceled"/> 标志设置以来经过的时间。</summary>
        public float CanceledElapsedTime { get; private set; }

        /// <summary>自此动作设置为 <c>true</c> 以来经过的时间。</summary>
        public float ActiveTime { get; private set; }

        /// <summary>自此动作设置为 <c>false</c> 以来经过的时间。</summary>
        public float InactiveTime { get; private set; }

        /// <summary>此动作在 <see cref="Canceled"/> 时记录的最后一个 <see cref="ActiveTime"/> 值。</summary>
        public float LastActiveTime { get; private set; }

        /// <summary>此动作在 <see cref="Started"/> 时记录的最后一个 <see cref="InactiveTime"/> 值。</summary>
        public float LastInactiveTime { get; private set; }

        private bool _previousValue;
        private bool _previousStarted;
        private bool _previousCanceled;

        /// <summary>如果在此帧被按下，则返回 <c>true</c>。</summary>
        public bool IsDown => Started;

        /// <summary>如果在此帧前就被按下，则返回 <c>true</c>。</summary>
        public bool IsPressed => m_Value && !IsDown;

        /// <summary>如果在此帧被松开，则返回 <c>true</c>。</summary>
        public bool IsUp => Canceled;

        /// <summary>如果在此帧前就被松开，则返回 <c>true</c>。</summary>
        public bool IsOff => !m_Value && !IsUp;

        /// <summary>
        /// 初始化值并清空全部运行期计时与边沿状态（可安全重复调用）。
        /// </summary>
        public void Initialize()
        {
            m_Value = false;
            Started = false;
            Canceled = false;
            StartedElapsedTime = Mathf.Infinity;
            CanceledElapsedTime = Mathf.Infinity;
            ActiveTime = 0f;
            InactiveTime = 0f;
            LastActiveTime = 0f;
            LastInactiveTime = 0f;
            _previousValue = false;
            _previousStarted = false;
            _previousCanceled = false;
        }

        /// <summary>
        /// 重置动作边沿标志。
        /// </summary>
        /// <remarks>仅清除 <see cref="Started"/>/<see cref="Canceled"/> 边沿标志；必须在每帧读取状态之后调用。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Reset()
        {
            Started = false;
            Canceled = false;
        }

        /// <summary>
        /// 根据当前按钮状态更新字段。
        /// </summary>
        /// <param name="dt">自上次更新经过的时间（秒）。</param>
        public void Update(float dt)
        {
            Started |= !_previousValue && m_Value;
            Canceled |= _previousValue && !m_Value;

            StartedElapsedTime += dt;
            CanceledElapsedTime += dt;

            if (Started)
            {
                StartedElapsedTime = 0f;

                if (!_previousStarted)
                {
                    LastActiveTime = 0f;
                    LastInactiveTime = InactiveTime;
                }
            }

            if (Canceled)
            {
                CanceledElapsedTime = 0f;

                if (!_previousCanceled)
                {
                    LastActiveTime = ActiveTime;
                    LastInactiveTime = 0f;
                }
            }

            if (m_Value)
            {
                ActiveTime += dt;
                InactiveTime = 0f;
            }
            else
            {
                ActiveTime = 0f;
                InactiveTime += dt;
            }

            _previousValue = m_Value;
            _previousStarted = Started;
            _previousCanceled = Canceled;
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// <see cref="BoolAction"/> 的 Inspector 属性绘制器。
    /// </summary>
    [UnityEditor.CustomPropertyDrawer(typeof(BoolAction))]
    public class BoolActionEditor : ActionPropertyDrawer { }
#endif
}
