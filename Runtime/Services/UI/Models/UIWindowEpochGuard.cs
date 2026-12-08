using System;
using System.Collections.Generic;
using System.Threading;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 一次过渡轮的代次快照（值类型，续体按值带走）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="UIWindowHandle"/> 的实例代次不同：本代次标记"当前过渡轮次"，
    /// 用于防止被取消/被接管的上一个过渡续体回来拆掉新持有者的锁或重复落状态。
    /// </remarks>
    public readonly struct UITransitionEpoch : IEquatable<UITransitionEpoch>
    {
        private readonly uint _value;

        internal UITransitionEpoch(uint value)
        {
            _value = value;
        }

        /// <inheritdoc />
        public bool Equals(UITransitionEpoch other) => _value == other._value;

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is UITransitionEpoch other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => _value.GetHashCode();

        /// <summary>
        /// 两个代次是否相同。
        /// </summary>
        public static bool operator ==(UITransitionEpoch left, UITransitionEpoch right) => left.Equals(right);

        /// <summary>
        /// 两个代次是否不同。
        /// </summary>
        public static bool operator !=(UITransitionEpoch left, UITransitionEpoch right) => !left.Equals(right);
    }

    /// <summary>
    /// 窗口过渡代次守卫：过渡轮次计数 + 在飞开窗等待者合并 + 调用方取消登记。
    /// </summary>
    /// <remarks>
    /// 移植自旧框架的 <c>_interactionLifetime</c> 与 <c>_openWaiters</c> 语义；纯 C#，零 Unity 依赖。
    /// 静态取消回调 + 引用 state，避免每次 <c>CancellationToken.Register</c> 分配闭包。
    /// 主线程契约（与 UIWindow/协调器一致）。
    /// </remarks>
    public sealed class UIWindowEpochGuard
    {
        private uint _epoch;
        private int _waiters;
        private List<CancellationTokenRegistration> _registrations;

        private static readonly Action<object> s_LeaveWaiter = state => ((UIWindowEpochGuard)state).LeaveWaiter();

        /// <summary>最后一个等待者离开时回调（通常掐断在途装载）。</summary>
        private readonly Action _onLastWaiterLeft;

        /// <summary>
        /// 构造代次守卫。
        /// </summary>
        /// <param name="onLastWaiterLeft">最后一个等待者离开时回调；可为空。</param>
        public UIWindowEpochGuard(Action onLastWaiterLeft)
        {
            _onLastWaiterLeft = onLastWaiterLeft;
        }

        /// <summary>获取当前过渡轮次值。</summary>
        public uint CurrentEpoch => _epoch;

        /// <summary>获取当前在飞等待者数。</summary>
        public int WaiterCount => _waiters;

        /// <summary>
        /// 开启一次过渡轮次并返回可被续体按值携带的快照。
        /// </summary>
        public UITransitionEpoch BeginTransition() => new UITransitionEpoch(++_epoch);

        /// <summary>
        /// 作废当前轮次：重开/销毁接管时调用，使旧续体的快照失配。
        /// </summary>
        public void Invalidate() => _epoch++;

        /// <summary>
        /// 续体快照是否仍是当前轮次。
        /// </summary>
        /// <param name="epoch">续体携带的快照。</param>
        public bool IsCurrent(UITransitionEpoch epoch) => epoch == new UITransitionEpoch(_epoch);

        /// <summary>
        /// 登记一个在飞等待者。
        /// </summary>
        public void JoinWaiter() => _waiters++;

        /// <summary>
        /// 撤离一个等待者；计数归零时触发 <c>onLastWaiterLeft</c>。带下溢地板，避免遗留路径把计数拖成负数。
        /// </summary>
        public void LeaveWaiter()
        {
            if (_waiters <= 0)
            {
                return;
            }

            if (--_waiters > 0)
            {
                return;
            }

            _onLastWaiterLeft?.Invoke();
        }

        /// <summary>
        /// 登记调用方取消令牌：取消时自动撤离一个等待者。
        /// </summary>
        /// <param name="callerToken">调用方取消令牌。</param>
        public void RegisterCallerCancel(CancellationToken callerToken)
        {
            if (!callerToken.CanBeCanceled)
            {
                return;
            }

            if (_registrations == null)
            {
                _registrations = new List<CancellationTokenRegistration>(2);
            }

            _registrations.Add(callerToken.Register(s_LeaveWaiter, this));
        }

        /// <summary>
        /// 结算全部等待者：清零计数并解除所有取消登记（装载完成/失败/销毁时调用）。
        /// </summary>
        public void SettleWaiters()
        {
            _waiters = 0;
            if (_registrations == null)
            {
                return;
            }

            for (var i = 0; i < _registrations.Count; i++)
            {
                _registrations[i].Dispose();
            }

            _registrations.Clear();
        }
    }
}
