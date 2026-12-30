using System;
using System.Collections.Generic;

namespace Moirai.Atropos
{
    public static partial class EventBus
    {
        #region 作用域订阅 [SCOPED SUBSCRIPTIONS]

        /// <summary>
        /// 订阅事件并登记进默认世界的作用域台账：所属作用域被容器关停（<see cref="ServiceWorld.ShutdownScope"/> / 世界销毁）时自动批量退订。
        /// </summary>
        /// <remarks>
        /// Scene/Gameplay 级订阅者退订遗漏的兜底钩子；<see cref="Subscribe{TEvent}"/> / <see cref="Unsubscribe{TEvent}"/> <br />
        /// 的对称无句柄 API 不受影响——本方法是 opt-in 附加面，不登记的作用域订阅照旧手动成对退订。 <br />
        /// 清空发生在该作用域全部服务 <c>OnShutdown</c> 之后（服务关停体仍可发布事件）；退订幂等， <br />
        /// 先手动退订再清台账不重复触发。台账随世界实例化：本重载登记进默认世界； <br />
        /// 多世界场景请用携带世界的重载，避免误清其他世界的订阅。注意：事件通道本身为进程全局静态单例， <br />
        /// 作用域台账只保证退订互不串删，不隔离消息投递——并发多世界间仍会互相收到 <see cref="EventBus.Publish{TEvent}(in TEvent, EDispatchMode)"/> 的事件。
        /// </remarks>
        public static void SubscribeScoped<TEvent>(EServiceScopeKind scope, EventDelegate<TEvent> handler)
            where TEvent : struct, IGameEvent
            => SubscribeScoped(GameServices.Default, scope, handler);

        /// <summary>
        /// 带世界版：登记进声明世界的台账——世界销毁只清理本世界登记的订阅（互不串删订阅）。
        /// 事件仍经全局静态通道派发，不隔离消息内容；若需多世界消息隔离，请使用实例事件通道或按世界显式路由，
        /// 不要依赖本重载做投递隔离。
        /// </summary>
        /// <param name="world">声明订阅的世界；台账随该世界的 <c>ShutdownScope</c>/<c>Dispose</c> 清理。</param>
        /// <param name="scope">订阅所属作用域。</param>
        /// <param name="handler">事件处理器。</param>
        public static void SubscribeScoped<TEvent>(ServiceWorld world, EServiceScopeKind scope, EventDelegate<TEvent> handler)
            where TEvent : struct, IGameEvent
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (handler == null) throw new ArgumentNullException(nameof(handler));

            // 按唯一句柄退订：同一目标方法跨世界/作用域重复订阅时，关闭一个世界只摘自己的那份
            int subscriptionId = EventChannel<TEvent>.Instance.SubscribeScopedHandler(handler);
            world.RegisterScopedUnsubscriber(scope, () => EventChannel<TEvent>.Instance.UnsubscribeById(subscriptionId));
        }

        #endregion
    }
}
