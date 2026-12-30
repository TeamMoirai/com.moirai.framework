using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 总线事件回调委托：in 参数零拷贝（无型变标注——订阅按精确契约类型分桶，无多态场景）。
    /// </summary>
    /// <remarks>
    /// 订阅/退订为对称方法形态（<c>EventBus.Subscribe&lt;T&gt;(h)</c> / <c>EventBus.Unsubscribe&lt;T&gt;(h)</c>），Subscribe 不返回句柄； <br />
    /// 需要句柄语义时走可选入口 <see cref="EventBus.SubscribeWithHandle{TEvent}"/>（返回 <see cref="SubscriptionHandle"/>）。 <br />
    /// 作用域批量退订以容器驱动的 opt-in 台账承接（<see cref="EventBus.SubscribeScoped{TEvent}"/> + 世界关停钩子），对称 API 不变。
    /// </remarks>
    public delegate void EventDelegate<TEvent>(in TEvent evt) where TEvent : struct, IGameEvent;
    
    /// <summary>
    /// 事件总线：跨系统通信的内核管线组件，直接静态调用。
    /// </summary>
    /// <remarks>
    /// struct 事件、in 参数零拷贝、发布期安全队列、作用域批量退订。 <br />
    /// 分桶采用泛型静态容器（<see cref="EventChannel{TEvent}"/>）：每个事件类型一个静态通道实例，零字典查找。
    /// </remarks>
    public static partial class EventBus
    {
        #region 契约面 [CONTRACT]

        /// <summary>
        /// 订阅事件（与 <see cref="Unsubscribe{TEvent}"/> 成对——对称 API）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Subscribe<TEvent>(EventDelegate<TEvent> handler) where TEvent : struct, IGameEvent
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EventChannel<TEvent>.Instance.Subscribe(handler);
        }

        /// <summary>
        /// 退订事件（幂等；发布期退订被排队，派发循环结束后生效）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Unsubscribe<TEvent>(EventDelegate<TEvent> handler) where TEvent : struct, IGameEvent
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EventChannel<TEvent>.Instance.Unsubscribe(handler);
        }

        /// <summary>
        /// 订阅事件并返回可退订句柄（句柄形态的可选入口；对称无句柄的 <see cref="Subscribe{TEvent}"/> 不受影响）。
        /// </summary>
        /// <remarks>
        /// 同一委托重复订阅各得独立句柄，经 <see cref="SubscriptionHandle.Unsubscribe"/> 只摘自己那一份； <br />
        /// 订阅标识单调递增不复用，陈旧句柄不会误删后续订阅。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static SubscriptionHandle SubscribeWithHandle<TEvent>(EventDelegate<TEvent> handler) where TEvent : struct, IGameEvent
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            return EventChannel<TEvent>.Instance.SubscribeWithHandle(handler);
        }

        /// <summary>
        /// 发布无参事件：零字段空事件直接以泛型类型发布（default 实例，无需构造）。
        /// </summary>
        /// <example>EventBus.Publish&lt;EmptyArgsEvent&gt;();</example>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Publish<TEvent>() where TEvent : struct, IGameEvent
        {
            EventChannel<TEvent>.Instance.Publish(default);
        }
        
        /// <summary>
        /// 发布事件（in 参数零拷贝），可选拨发模式。
        /// </summary>
        /// <remarks>
        /// 发布期安全：派发前拷贝回调快照——发布期内的订阅本次不派发（下次发布生效）、退订排队后应用。 <br />
        /// 异常分级：以 <see cref="EventDispatchPolicy.RethrowDispatchExceptions"/> 为准——编辑器/开发构建默认记录后上抛（断在抛点）， <br />
        /// 发布构建逐回调隔离（<see cref="Debug.LogException(System.Exception)"/> 记日志不中断其他订阅者）。 <br />
        /// 重入发布（回调内发布同一事件）直接递归派发——不做防环，由调用方自律。 <br />
        /// <see cref="EDispatchMode.Queued"/>：事件副本进入主线程队列，下一次主线程泵送时派发—— <br />
        /// 即使发布点已在主线程也不内联执行；非主线程或需要脱离当前调用栈派发时使用（发布点立即返回，不阻塞）。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Publish<TEvent>(in TEvent evt, EDispatchMode mode = EDispatchMode.Immediate) where TEvent : struct, IGameEvent
        {
            if (mode == EDispatchMode.Queued)
            {
                // 副本入队：in evt 的值拷贝进主线程队列，下一次泵送时按值派发（Send 在主线程会内联执行，须走 Post）
                MainThreadDispatcher.Post(evt, static (TEvent queued) => EventChannel<TEvent>.Instance.Publish(queued));
                return;
            }
            EventChannel<TEvent>.Instance.Publish(in evt);
        }

        /// <summary>
        /// 清空指定事件类型的全部订阅（诊断/测试辅助）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Clear<TEvent>() where TEvent : struct, IGameEvent
        {
            EventChannel<TEvent>.Instance.Clear();
        }

        /// <summary>
        /// 清空进程级事件通道静态状态（进 Play 时重置；作用域订阅台账已随世界实例化，随世界销毁清理）。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStaticsForPlayModeReset()
        {
            EventChannelCore.ClearAllChannels();
        }

        #endregion
    }
}
