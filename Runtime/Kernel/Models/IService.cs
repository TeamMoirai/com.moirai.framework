using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos
{
    /// <summary>
    /// 服务生命周期状态：事实源在宿主实例自己持有的状态位，写入只由 <see cref="LifecycleMachine"/> 经宿主接缝执行，对外一律只读。
    /// </summary>
    /// <remarks>
    /// 三型各持一枚：<see cref="ServiceBase"/> 与 <see cref="FrameworkHandler"/> 共用基座的 <see cref="HandlerBase.State"/>， <br />
    /// <see cref="ServiceMono{TScope}"/> 不派生该基座，自己实现同一枚接缝并持有同名 <c>State</c>。 <br />
    /// 容器侧的 <see cref="IServiceLifecycle.StateInternal"/> 是同一枚状态的读取口，不是第二份账。
    /// </remarks>
    public enum EServiceState : byte
    {
        /// <summary>已创建但未初始化。</summary>
        Created = 0,
        /// <summary>已初始化，正在运行。</summary>
        Initialized = 1,
        /// <summary>正在关闭（Shutdown 调用中）。</summary>
        ShuttingDown = 2,
        /// <summary>已关闭并从注册表移除。</summary>
        Disposed = 3,
    }

    /// <summary>
    /// 运行时注册/注销的迭代延迟策略。
    /// </summary>
    public enum EDeferMode : byte
    {
        /// <summary>延迟到当前迭代结束后执行（默认）。适用于 Tick 中注册/注销服务。</summary>
        Defer = 0,

        /// <summary>立即抛出异常（Fail-fast）。用于检测意外的迭代中注册。</summary>
        Throw = 1,
    }

    /// <summary>
    /// 服务作用域种类。
    /// </summary>
    public enum EServiceScopeKind : byte
    {
        /// <summary>应用级，生命周期最长，随 GameApp 关闭而销毁。</summary>
        App = 0,
        /// <summary>场景级，主场景切换时重置。</summary>
        Scene = 1,
        /// <summary>玩法级，随战斗/玩法实例结束而销毁。</summary>
        Gameplay = 2,
    }

    /// <summary>
    /// 服务核心契约：声明服务的轮询优先级、所属作用域与初始化/关闭回调。
    /// </summary>
    /// <remarks>
    /// 实现约束： 必须派生自 <see cref="ServiceBase"/>（纯 C#）或 <see cref="ServiceMono{TScope}"/>（MonoBehaviour）——两者实现的 <br />
    /// <c>IServiceLifecycle</c> 是容器驱动状态机的唯一入口；裸实现本接口的类型会在 <see cref="ServiceWorld.Register"/> 处被拒绝。
    /// 依赖用 <c>[ServiceDependency]</c> 特性声明；<see cref="ServiceWorld.Initialize"/> 按依赖图拓扑排序驱动 <br />
    /// <see cref="OnInit"/>，初始化顺序由声明决定、 <br />
    /// 与注册顺序无关。 <br />
    /// 缺失依赖与循环依赖在初始化期抛 <see cref="GameException"/>（fail-fast）。
    /// </remarks>
    public interface IService
    {
        /// <summary>轮询优先级（降序，高优先先轮询、后关闭）。</summary>
        int Priority { get; }

        /// <summary>所属作用域。</summary>
        EServiceScopeKind Scope { get; }

        /// <summary>
        /// 初始化回调。由容器按依赖图拓扑序驱动（两阶段世界构建的第二阶段）。
        /// </summary>
        void OnInit();

        /// <summary>
        /// 注销或作用域关闭时调用。严格逆初始化序执行。
        /// </summary>
        void OnShutdown();
    }

    /// <summary>
    /// 每帧 Update 轮询能力接口。实现者必须为已注册的 <see cref="IService"/> 服务。
    /// </summary>
    public interface IServiceTickable : IService
    {
        /// <summary>
        /// 每帧 Update 轮询回调。
        /// </summary>
        void Tick(float elapseSeconds, float realElapseSeconds);
    }

    /// <summary>
    /// 每帧 FixedUpdate 轮询能力接口。实现者必须为已注册的 <see cref="IService"/> 服务。
    /// </summary>
    public interface IServiceFixedTickable : IService
    {
        /// <summary>
        /// 每帧 FixedUpdate 轮询回调。
        /// </summary>
        void FixedTick(float elapseSeconds, float realElapseSeconds);
    }

    /// <summary>
    /// 每帧 LateUpdate 轮询能力接口。实现者必须为已注册的 <see cref="IService"/> 服务。
    /// </summary>
    public interface IServiceLateTickable : IService
    {
        /// <summary>
        /// 每帧 LateUpdate 轮询回调。
        /// </summary>
        void LateTick(float elapseSeconds, float realElapseSeconds);
    }

    /// <summary>
    /// 编辑器 Gizmos 绘制能力接口。实现者必须为已注册的 <see cref="IService"/> 服务。
    /// </summary>
    public interface IServiceGizmoDrawable : IService
    {
        /// <summary>
        /// 编辑器 Gizmos 绘制回调。
        /// </summary>
        void OnDrawGizmos();
    }

    /// <summary>
    /// 异步初始化服务，由 <see cref="ServiceWorld.InitializeAsync"/> 在拓扑序位置处等待完成。
    /// </summary>
    /// <remarks>
    /// 实现本接口的服务必须在世界初始化前注册（两阶段的第一阶段）；世界已初始化后的运行时注册抛 <see cref="GameException"/>（运行时注册无法等待异步初始化）。 <br />
    /// 同步 <see cref="ServiceWorld.Initialize"/> 遇到本接口实现者同样抛异常，须改用 <see cref="ServiceWorld.InitializeAsync"/>。
    /// </remarks>
    public interface IServiceInitializableAsync : IService
    {
        /// <summary>
        /// 异步初始化。在同步 <c>OnInit</c> 位置处调用（拓扑序中的同一位置）。
        /// </summary>
        UniTask OnInitAsync();
    }

    /// <summary>
    /// 异步关闭服务，用于资源异步卸载、网络连接优雅关闭等场景。
    /// </summary>
    /// <remarks>
    /// 由 <see cref="ServiceWorld.ShutdownScopeAsync"/> / <see cref="ServiceWorld.DisposeAsync"/> 在 <c>OnShutdown</c> <br />
    /// 调用前按逆拓扑序异步关闭。
    /// </remarks>
    public interface IAsyncShutdownService : IService
    {
        /// <summary>
        /// 异步关闭。在同步 <c>OnShutdown</c> 调用前执行。
        /// </summary>
        /// <remarks>
        /// 关闭预算耗尽时 <paramref name="cancellationToken"/> 进入取消态：在途 await 应协作退出并尽快返回， <br />
        /// 同步段（停止接新、取消服务令牌）不受影响——令牌取消前照常执行；实现方通常把它与自有服务令牌链接使用。
        /// </remarks>
        /// <param name="cancellationToken">预算令牌：预算耗尽即取消。</param>
        UniTask OnShutdownAsync(CancellationToken cancellationToken);
    }
}
