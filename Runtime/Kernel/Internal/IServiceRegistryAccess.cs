using System.Collections.Generic;

namespace Moirai.Atropos
{
    /// <summary>
    /// 容器内部观测接缝：供调试器按作用域枚举已注册服务并挂接生命周期拦截器。
    /// </summary>
    /// <remarks>
    /// 仅限框架运行时内部使用，由 <see cref="ServiceWorld"/> 实现。 <br />
    /// 服务层通过 <see cref="IServiceContext"/> 实例探测本接口，避免直接引用容器实现类型。
    /// </remarks>
    internal interface IServiceRegistryAccess
    {
        /// <summary>
        /// 按激活序把指定作用域当前已激活（OnInit 已完成）的服务追加到 <paramref name="results"/>（快照语义，不清空调用方缓冲）。
        /// </summary>
        /// <param name="scope">目标作用域。</param>
        /// <param name="results">接收服务实例的缓冲列表。</param>
        void SnapshotRegisteredServices(EServiceScopeKind scope, List<IService> results);

        /// <summary>
        /// 挂接服务生命周期拦截器（按优先级降序插入）。
        /// </summary>
        /// <param name="interceptor">要挂接的拦截器。</param>
        void AddInterceptor(IServiceInterceptor interceptor);

        /// <summary>
        /// 摘除服务生命周期拦截器。
        /// </summary>
        /// <param name="interceptor">要摘除的拦截器。</param>
        void RemoveInterceptor(IServiceInterceptor interceptor);
    }
}
