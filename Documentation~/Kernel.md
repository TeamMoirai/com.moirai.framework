# Kernel 服务系统（@Service）

> 框架的服务化基座：以统一服务世界（`ServiceWorld`）管理所有子服务的构造、生命周期、轮询与作用域，并由 `GameApp`（静态外观，不含 MonoBehaviour）经 PlayerLoop 驱动。

`@Service` 是整个框架的服务基础设施。各功能服务的后端 handler 为继承 `ServiceBase` 的普通 C# 类，注册进容器实现契约（依赖通过 `[ServiceDependency(typeof(...))]` 特性声明）；静态入口只有一层：**用户面服务入口统一为 `GameApp.Xxx` 属性**（返回契约接口，缓存按容器绑定版本失效，未就绪抛 `InvalidOperationException`，不做懒装配）；`XxxService` 收敛为 internal 注册描述符（settings 解析、预热、测试接缝）；**框架内部服务互调**走 `Context.GetRequiredService<T>()` 契约注入，不调兄弟服务的用户面入口；世界构建为两阶段——`GameServices.RegisterService<T>(scope, service)` 仅将服务入图，组合根统一调用 `GameServices.Default.InitializeAsync()` 按依赖图拓扑排序驱动全部 `OnInit`（缺失依赖/循环依赖 fail-fast，初始化顺序与注册顺序无关）；运行时（世界已初始化后）注册的服务立即初始化。非服务代码通过 `GameApp` 属性访问服务（如 `GameApp.Audio.Play(...)`、`GameApp.Asset.LoadLeaseAsync<T>(...)`），容错读取走 `GameApp.TryGet<T>` / `GameApp.IsAvailable<T>`；框架内部服务互调走 `Context.GetRequiredService<T>()` 字段缓存。服务支持 App/Scene/Gameplay 三级作用域，跨作用域通过内联 3 槽绑定值类型 struct 实现 O(1) 查找（Gameplay > Scene > App 优先级），场景卸载时自动清理场景与玩法级服务。`ServiceWorld` 可实例化（`new ServiceWorld()`）——测试与沙盒场景可构造隔离世界，不触碰 `GameServices.Default`。

## 核心特性

- **可实例化服务世界**：`ServiceWorld` 可 `new` 构造隔离世界（测试/沙盒），`GameServices` 静态外观仅是默认世界 `Default` 的投影；3 作用域固定序槽位（App/Scene/Gameplay，零排序）+ 内联 3 槽绑定值类型 struct O(1) 跨作用域查找
- **特性声明依赖 + 拓扑初始化**：`[ServiceDependency(typeof(DepA), typeof(DepB))]` 单特性声明多依赖，编译期由 `ServiceDependencyAnalyzer`（MA2001/MA2002/MA2003）校验类型实现 `IService`；世界初始化按声明图 Kahn 拓扑排序统一驱动 OnInit（初始化顺序与注册顺序无关）
- **两阶段构建**：`Register` 仅入图（注册期不驱动 OnInit）；`Initialize()`/`InitializeAsync()` 提交第二阶段——缺失依赖与循环依赖在初始化期 fail-fast（错误消息含环成员）；世界已初始化后的运行时注册要求全部依赖已就绪（缺失即 fail-fast），通过后立即 OnInit——**不做拓扑插入**，新服务总是排在既有服务之后（实现 `IServiceInitializableAsync` 的服务禁止运行时注册）
- **ProviderHandlerHost 注册描述符 + 绑定即注册**：框架服务均为 internal `static partial class XxxService` 注册描述符（标记 `[ProviderHandlerHost(typeof(IXxxService), typeof(默认后端))]`——绑定声明，自身不持有公开调用面）+ 可序列化后端 `XxxBackend : ServiceBase, IXxxService`（注册实体，生命周期/轮询/诊断归属此层）+ `XxxSettings`（`[SerializeReference]` + `[ProviderDropdown]`）选择后端实现；用户面 `GameApp.Xxx` 经 `AppServiceCache<T>` 读默认世界的 App 级注册实例——读面 ≡ 容器实例，Gameplay/Scene 同名覆盖不影响 `GameApp.Xxx`
- **测试接缝与作用域订阅实例级化**：测试/编辑器工具换后端走生成的 `Internal_UseBackend(next)`（替换默认世界 App 绑定并返回旧绑定，桩须派生 `ServiceBase`）；`EventBus.SubscribeScoped` 的台账随世界实例化，世界销毁只清理本世界登记（见〈世界隔离与作用域订阅〉）
- **三级作用域**（`EServiceScopeKind.App` / `Scene` / `Gameplay`），跨作用域按 Gameplay > Scene > App 优先级查找
- **生命周期能力接口按需实现**：`IServiceTickable`、`IServiceFixedTickable`、`IServiceLateTickable`、`IServiceGizmoDrawable`、`IAsyncShutdownService`（均继承 `IService`）
- **`Priority` 优先级**控制轮询顺序（高优先先轮询、后关闭）。框架内置服务统一 ≤ -1000（见 `ServicePriorityOrder`），业务服务默认 0 及以上
- **异步关闭**：实现 `IAsyncShutdownService` 的服务在 `ShutdownContainerAsync()` / `ShutdownAsync()` 中按**逆激活序**（= 逆初始化序，非逆注册序）先执行 `OnShutdownAsync(CancellationToken)`，再执行同步 `OnShutdown()`；等待受宿主关闭预算约束，预算耗尽即取消传入令牌，异步阶段后冲刷主线程回调队列
- **运行时服务注册**：`GameServices.RegisterService<T>()` / `UnregisterService<T>()` 动态增删单个服务；显式契约重载 `RegisterService(scope, Type, instance)` 支持接口契约与同实例多契约绑定；迭代中调用默认延迟到本轮结束后执行（`EDeferMode.Defer`）
- **自注册 Mono 服务**：`ServiceMono<TScope>` 在 Awake 中自动注册、OnDestroy 中自动注销
- **作用域顺序**：容器按固定槽位序 App → Scene → Gameplay 逐段处理，与 `ServiceScopeOrder` 无关（后者只是对外常量表，容器不消费它排序）
- **拦截器**：`IServiceInterceptor` 在服务注册/注销/关闭与作用域帧边界（`OnBeforeScopeTick`/`OnAfterScopeTick`）插入横切逻辑；按 Priority 降序执行。除 `OnServiceRegistering`（否决通道）外，回调异常由容器就地记录并隔离——观察器缺陷不拖垮游戏循环
- **迭代安全**：轮询期间的注册/注销操作延迟到本轮结束后统一应用；轮询中请求的作用域销毁也延迟执行
- **Tick 异常分级策略**：编辑器与开发构建下记录后立即上抛（fail-fast，第一时间暴露缺陷）；发布构建下记录后隔离续跑（单服务故障不拖垮整帧）
- **主线程亲和守卫**：`GameServices` 的注册/注销/关闭/查找/轮询入口在编辑器与开发构建断言主线程；发布构建下该断言不参与编译（`#if UNITY_EDITOR || DEVELOPMENT_BUILD`），零开销。隔离世界（`new ServiceWorld()`）自身不断言，可跨线程用于并行测试
- **生命周期状态机**：每个服务跟踪 `EServiceState`，装配与关停均幂等（见〈生命周期状态机〉）
- **MonoBehaviour 轮询约束**：MonoBehaviour 服务不可实现 `IServiceTickable` / `IServiceFixedTickable` / `IServiceLateTickable` / `IServiceGizmoDrawable`——一律由 Unity 自身的 `Update`/`FixedUpdate`/`LateUpdate`/`OnDrawGizmos` 驱动，注册时即拒绝
- **统一查找入口**：动态服务查找统一走 `GameServices.GetRequiredService<T>()` / `GetService<T>()` / `TryGetService<T>(out T)`，按 Gameplay > Scene > App 优先级返回最优服务；只要 App 级实例用 `GetAppService<T>()` / `GetRequiredAppService<T>()`（不看作用域覆盖）

## 核心类型

命名空间：`Moirai.Atropos`

| 类/接口 | 说明 |
|---------|------|
| `IService` | 服务核心契约：`Priority`、`Scope`、`OnInit()`、`OnShutdown()`。**必须由 `ServiceBase`（纯 C#）或 `ServiceMono<TScope>`（MonoBehaviour）派生**——容器经 `IServiceLifecycle` 驱动并读取状态，裸实现 `IService` 的类型在注册时即被拒 |
| `ServiceBase` | 纯 C# 服务抽象基类；依赖通过 `[ServiceDependency]` 特性声明，世界初始化时拓扑校验（生命周期状态机由容器经 `IServiceLifecycle` 唯一驱动，`State` 为只读投影）；内置服务 `Priority` 统一 ≤ -1000 |
| `ServiceMono<TScope>` | MonoBehaviour 服务基类（泛型作用域标记），Awake 自动注册、OnDestroy 自动注销；生命期钩子 `protected`，只由框架经状态机驱动 |
| `ServiceWorld` | 可实例化统一服务世界（`new ServiceWorld()` 构造隔离世界）：3 作用域固定序槽位 + 内联绑定值类型 O(1) 跨作用域查找；两阶段构建 `Register`/`Initialize(Async)`；关闭严格逆拓扑；初始化进行中禁止注销与关闭作用域（fail-fast）；自身不做线程断言；`IsShuttingDown` 为关闭中单向标志（关闭中拒绝注册并令 `AppServiceCache<T>` 读面降级），`AppBindingVersion` 在 App 绑定增删时递增（`GameApp.Xxx` 缓存失效依据） |
| `ServiceScope` | 单作用域注册表、轮询列表（lazy-sort + swap-remove）、迭代安全（延迟变更队列）与 Tick 异常熔断（按轮询类别独立计数，阈值取自所属世界） |
| `TopologySorter` | 内部 Kahn 拓扑排序器：同入度按注册序稳定出队；缺失依赖/循环依赖 fail-fast（错误消息含环成员） |
| `GameServices` | 静态外观（默认世界 `Default` 投影）：注册入口 `RegisterService<T>(scope, service, deferMode)` 与显式契约重载、注销、作用域管理（`ShutdownContainer`/`HasApp`/`HasScene`/`HasGameplay`）、服务后端预热（内部）、轮询驱动、帧边界拦截器；App-only 解析 `GetAppService<T>()` / `GetRequiredAppService<T>()` 与 `GameApp.Xxx` 读面缓存 `AppServiceCache<T>`（内部） |
| `ServiceDependencyAttribute` | 依赖声明特性：`[ServiceDependency(typeof(DepA), typeof(DepB))]` 单特性多依赖；编译期 MA2001/MA2002/MA2003 校验（类型合法性 + 环检测）+ 初始化期拓扑排序 |
| `IServiceInitializableAsync` | 异步初始化能力接口（`UniTask OnInitAsync()`）；须在 `InitializeAsync` 前注册（运行时注册 fail-fast） |
| `IServiceInterceptor` | 拦截器接口：注册/注销/关闭回调 + 作用域帧边界（`OnBeforeScopeTick`/`OnAfterScopeTick`），按 Priority 降序；除 `OnServiceRegistering` 外异常被容器隔离 |
| `EServiceScopeKind` | 服务作用域枚举：`App`（全局）、`Scene`（场景卸载时重置）、`Gameplay`（单局玩法） |
| `EServiceState` | 服务生命周期状态（四个取值见〈生命周期状态机〉的状态表），事实源在宿主实例自持的 `State` |
| `EDeferMode` | 迭代中注册/注销的延迟策略：`Defer`（延迟到本轮结束，默认）/ `Throw`（立即抛异常） |
| `IServiceTickable` / `IServiceFixedTickable` / `IServiceLateTickable` | 轮询能力接口（均继承 `IService`），方法签名 `Tick(float elapseSeconds, float realElapseSeconds)` 等（MonoBehaviour 服务不可实现） |
| `IServiceGizmoDrawable` | 编辑器 Gizmos 绘制能力接口（继承 `IService`）`OnDrawGizmos()`；MonoBehaviour 服务不可实现（Unity 已按魔法方法驱动，双份绘制） |
| `IAsyncShutdownService` | 异步关闭能力接口（继承 `IService`），实现 `OnShutdownAsync(CancellationToken)` 的服务在 `ShutdownContainerAsync()` 中按逆激活序先异步关闭 |
| `HandlerBase` | 处理器与服务共同的生命期基座：`State` / `IsReady` / `WasInitialized` / `AllowsRevival` + `protected virtual OnInit`/`OnShutdown` |
| `LifecycleMachine` | 生命期转换语义的唯一实现（`internal static`）：就绪判据与 `Initialize`/`Shutdown` 两条幂等转换，宿主经 `IHost` 接缝接入 |
| `FrameworkHandler` | 工具处理器基类（`[Serializable]`，派生 `HandlerBase`）：`Internal_Init`/`Internal_Shutdown` 直驱、全程同步；服务后端不继承它 |
| `ServiceScopeOrder` | 作用域常量表（App=-10000, Scene=-5000, Gameplay=0）；**容器不消费它**——作用域顺序由固定槽位决定，轮询顺序由 `IService.Priority` 决定 |
| `ServicePriorityOrder` | 框架内置服务轮询优先级常量（全部 ≤ -1000，与业务服务分带） |
| `GameApp` | 静态外观入口（不含 MonoBehaviour）：由 `GameAppSettings.Initiation` 在 `BeforeSceneLoad` 初始化，向 `PlayerLoopDriver` 装配内置核心钩子以按帧驱动 `GameServices.Tick`，`Shutdown` 时调用 `GameServices.Shutdown`；协程/Gizmos/Pause 委托 `GameAppHost`，对焦/退出直订 `Application.focusChanged` / `Application.quitting` |
| `GameApp.onApplicationFocus` / `GameApp.onApplicationQuit` | 两个公共静态事件：对焦回执带 `bool` 真值（`true` 为回焦），退出回执无负载且先于 `Shutdown` 发出；逐项隔离，单项订户抛异常不截断其余。SDK 登录/支付等业务回调另由项目层定义 `EventBase<T>` 负载经 `EventManager` 投递 |

## 快速上手

```csharp
// 1. 业务代码通过 GameApp 服务入口访问框架服务（UI 同样走 GameApp.UI，见 Documentation~/UI.md）
GameApp.Timer.Delay(1f, () => Debug.Log("1s"));
GameApp.Asset.LoadAsset<Sprite>("Assets/AssetRaw/UI/icon.png");

// 2. 定义自定义服务——依赖通过 [ServiceDependency] 特性声明，OnInit 中经上下文解析注入
[ServiceDependency(typeof(ITimerService))]
public class MyService : ServiceBase, IServiceTickable
{
    private ITimerService _timer;

    public override int Priority => 10;              // 高优先级先轮询

    protected override void OnInit()
    {
        // 走到此处时依赖已初始化完毕——解析契约实例到字段，服务互调一律用它
        _timer = Context.GetRequiredService<ITimerService>();
        _timer.Delay(1f, OnTimerDone);
    }

    private void OnTimerDone() { }

    protected override void OnShutdown() { }
    public void Tick(float elapseSeconds, float realElapseSeconds) { }
}

// 3. 两阶段构建：注册顺序无关（拓扑排序保证依赖先行），Initialize 统一驱动 OnInit
//    框架服务不在这里注册——组合根按 [ProviderHandlerHost] 宿主预热入容器
GameServices.RegisterService(EServiceScopeKind.Gameplay, new MyService());
GameServices.Default.Initialize();

// 4. 关闭——按逆初始化序（依赖方先）关闭
GameServices.ShutdownContainer(EServiceScopeKind.Gameplay);
```

## 进阶用法

### 生命周期与作用域

- `GameServices.RegisterService<T>(scope, service)` 统一注册入口（两阶段第一阶段：仅入图，不驱动 OnInit）。世界未初始化时依赖校验推迟到 `Initialize(Async)` 的拓扑排序期统一执行（缺失依赖/循环依赖 fail-fast，错误消息含环成员）；世界已初始化后的运行时注册要求全部依赖已就绪，通过校验后立即驱动 `OnInit()`。依赖声明始终从实现类型读取——以接口为契约注册时依赖校验同样生效。
- `GameServices.Shutdown()` 按 Gameplay → Scene → App 逆序关闭全部作用域；`GameServices.ShutdownContainer(scope)` 只关闭指定作用域。
- `GameApp` 监听 `SceneManager.sceneUnloaded`，场景卸载时自动关闭 `Scene` 与 `Gameplay` 作用域。
- 同一契约可在不同作用域注册不同实现，`GameServices` 查找顺序为 Gameplay > Scene > App（跨作用域绑定值类型 `TryGetBest()`），可用于战斗内临时替换全局实现。
- 注册幂等：同一作用域重复注册同契约直接跳过（返回既有实例）；循环依赖在世界初始化拓扑排序期抛 `GameException`（fail-fast，错误消息含环成员）。
- 注销粒度是**服务**而非契约：同一实例以多个契约注册时，注销其中任一契约会把该实例整体摘出作用域（其余契约随之失效）。
- 初始化进行中（`ServiceWorld.IsInitializing`）禁止 `UnregisterService` 与 `ShutdownContainer`——挂起图正被按索引推进的循环消费，中途摘除会让被注销者仍被 `OnInit`（且不记激活序 → 无 `OnShutdown`）、并让其后服务因索引位移被跳过。这类操作请放到初始化完成之后。

### ProviderHandlerHost 服务架构

框架的内置服务（Asset/Debugger/Audio/ObjectPool/Procedure/Localization/Scene/Timer/Save/UI/Input/ConfigTable）统一采用三层结构：

| 层 | 形态 | 职责 |
|------|------|------|
| `static partial class XxxService` | internal 注册描述符，标记 `[ProviderHandlerHost(typeof(IXxxService), typeof(默认后端))]`（绑定声明；只面向契约接口，MA1005 守卫） | 只保留 settings 解析、预热与测试接缝；用户面入口为 `GameApp.Xxx` 返回的契约接口，便捷重载由各模块 `XxxServiceExtensions` 提供 |
| `XxxBackend : ServiceBase, IXxxService` | 可序列化后端类，**注册实体** | 直接实现契约承载核心逻辑；`[ServiceDependency]`/`Priority`/轮询/诊断归属此层；`OnShutdown` 末尾调 `AppServiceCache<T>` 失效钩子 |
| `XxxSettings : FrameworkSettings<XxxSettings>` | ScriptableObject 设置 | `[ProviderDropdown]` + `[SerializeReference]` 选择后端实现 |

**绑定即注册**：组合根 `RegisterAll` 对 static 服务宿主发射 `WarmBackend` 预热（settings 解析 → 注册进容器，契约 = `IXxxService`）——**`GameApp.Xxx` 读面 ≡ 容器登记实例**是构造性不变量，描述符自身不持有静态槽：读面统一走 `AppServiceCache<IXxxService>`（默认世界引用 + `ServiceWorld.AppBindingVersion` 共同判失效，热路径只有引用比较与整数比较）；注册/注销都会递增版本，下一次读自动重绑定，不需要写侧推送清槽。`GameApp.Xxx` 只读已绑定实例、不触发懒装配：未注册/未初始化/关闭中抛 `InvalidOperationException`（容错读取走 `GameApp.TryGet<T>` / `GameApp.IsAvailable<T>`）；世界关闭一开始读面即降级为未绑定，世界重建后自然重绑。

**消费政策三车道**（谁是消费方决定走哪条通道）：

| 消费方 | 通道 |
|---|---|
| 游戏业务代码 | `GameApp.Xxx` 返回的契约接口（产品面，方便优先）；容错/动态读取走 `GameApp.TryGet<T>` / `IsAvailable<T>` |
| 框架内部服务互调 | `Context.GetRequiredService<T>()` 契约注入（解析到真实现） |
| 测试 / 编辑器工具 | 生成的 `Internal_UseBackend(next)`（替换默认世界的 App 绑定并返回旧绑定，`next` 传 `null` 解绑；桩须派生 `ServiceBase`）+ `Internal_PeekBackend()` 只读窥视；工具处理器宿主（类契约）仍走 `Backend` setter |

> **`GameApp.Xxx` 读面 ≡ App 级注册实例**。作用域遮蔽（Scene/Gameplay 同契约覆盖）只影响契约解析通道（`GetService<T>` 按 Gameplay > Scene > App 取最优），`GameApp.Xxx` 永远指向 App 级那份——两通道语义差异是设计定案。

服务访问统一语义：`GameApp.Xxx` 返回契约接口，`AppServiceCache<T>` 按容器引用 + 绑定版本自动失效；服务由组合根启动期装配并校验，访问器只读已绑定实例，未注册/未初始化/关闭中抛 `InvalidOperationException`，不触发懒装配、不做逐方法降级。需要容错的边界代码使用 `GameApp.TryGet<T>` / `GameApp.IsAvailable<T>`。工具处理器宿主（类契约）仍读 `s_Backend` 静态槽：`RequireBackend` 不触发懒加载，未就绪读在编辑器/开发构建一次性告警。

默认处理器经 `[ProviderHandlerHost]` 第二构造参数声明，由 `ProviderHandlerHostGenerator` 生成 `CreateDefaultBackend` 兜底工厂（非法声明编译期报 MA1003：接口契约的后端须继承 `ServiceBase`，`FrameworkHandler` 派生**不再放行**——服务侧只有一条经容器的装配路径，生成代码不再按实例类型运行期分派）；懒加载优先读 settings，未配置回退声明默认——**不按已安装包自动优选**，切换后端一律在 settings 里显式选择（引擎宏分派的宿主如 `InputService` 保留手写工厂）。自定义后端：继承家族基座覆写 → 在 `XxxSettings` 的 Provider 下拉框中切换。空壳基座（无共享实现的 `XxxBackend`）已删除；有真实共享实现或被插件继承的家族基座保留（`AssetBackendBase` 链、`SaveBackend`、`MiddlewareAudioBackend`、`LocalizationBackend`）。

**UI 服务同形态**：注册描述符为 `internal static partial class UIService`（`Moirai.Atropos.UI`，`[ProviderHandlerHost(typeof(IUIService))]`），用户面入口为 `GameApp.UI`（`IUIService`），实例后端为 `DefaultUIBackend : ServiceBase, IUIService, IServiceTickable, IAsyncShutdownService`；`UIBackendAssembly` 负责「复用已登记实例 → 否则按 `UIServiceSettings` 构建」的装配决策，注册由生成宿主的 `WarmBackend` 完成并自动纳入 `BuiltinServiceRegistration`。`UIServiceBuilder` 保留为实例构造 API（测试与插件组合）。详见 `Documentation~/UI.md`。

### 生命周期状态机

生命期转换与就绪判据只有一处实现：`LifecycleMachine`（`internal static`）。
`ServiceBase` 与 `FrameworkHandler` 经共同基座 `HandlerBase` 接入，`ServiceMono<TScope>` 自己实现同一枚 `LifecycleMachine.IHost` 接缝。

每个宿主自己持有状态位（`EServiceState`）：`ServiceBase` 与 `FrameworkHandler` 用共同基座的 `HandlerBase.State`，`ServiceMono<TScope>` 不派生该基座、自持同名 `State`。三处都只由 `LifecycleMachine` 经 `IHost` 接缝写入，对外只读；容器侧读的是同一枚状态，没有第二份账：

| 状态 | 说明 |
|------|------|
| `Created` | 实例已创建并注册，尚未初始化 |
| `Initialized` | `OnInit()` 已调用，服务运行中 |
| `ShuttingDown` | 正在调用 `OnShutdown()` |
| `Disposed` | 服务已完全关闭并移除 |

| 宿主 | 入口 | 驱动者 |
|------|------|------|
| `ServiceBase`（服务后端） | `IServiceLifecycle.Initialize()` / `Destroy()` | 容器按 `[ServiceDependency]` 拓扑序驱动 |
| `FrameworkHandler`（工具处理器） | `Internal_Init()` / `Internal_Shutdown()` | `[ProviderHandlerHost]` 生成代码直驱 |
| `ServiceMono<TScope>`（Mono 服务） | `Awake` 注册、`OnDestroy` 注销 | 注册即入容器，逐帧生命周期归 Unity |

- **就绪判据**：严格 `== Initialized`（`LifecycleMachine.IsReady` 单点），关停中与已关闭都不算就绪
- **装配过没有**：类侧基座另有单向锁存 `HandlerBase.WasInitialized`，只在机器落 `Initialized` 那一刻武装、关停期仍可读。机器先落 `ShuttingDown` 才驱动 `OnShutdown`，故关停体里的编排收尾（摘订阅、注销调试窗）挂 `IsReady` 恒假、只能挂锁存——两个问题分开答，就绪判据不放宽
- **复活口径**：`AllowsRevival` 由宿主自报，容器与工具后端允许，`ServiceMono<TScope>` 拒绝（Mono 实例没有复活来源）
- **关停钩子**：`OnShutdown` 抛错由机器捕获、经 `LogUtility.Error` 记录，实例照常落 `Disposed`；`OnInit` 异常原样上抛
- **直驱前置**：停在 `Created`（从未装配成功）的处理器不跑 `OnShutdown`，容器侧无此前置——两处不一致是刻意的

### 依赖声明

服务依赖通过 `[ServiceDependency(typeof(...))]` 特性声明（单特性多类型，类似 `RequireComponent`）。世界初始化的拓扑排序据此排序并校验——**初始化顺序由声明决定，与注册顺序无关**：

```csharp
[ServiceDependency(typeof(IAssetService), typeof(ITimerService))]
public sealed class MyUIService : ServiceBase, IServiceTickable
{
    private IAssetService _assets;
    private ITimerService _timer;

    protected override void OnInit()
    {
        // 走到此处时依赖已按声明图初始化完毕——解析契约实例到字段
        _assets = Context.GetRequiredService<IAssetService>();
        _timer = Context.GetRequiredService<ITimerService>();
        _timer.Delay(1f, OnTimerDone);
    }

    private void OnTimerDone() { }

    protected override void OnShutdown() { }
    public void Tick(float elapseSeconds, float realElapseSeconds) { }
}
```

- 依赖声明是无序集合（全部依赖就绪后才轮到本服务）；所有依赖类型必须实现 `IService`，由 `ServiceDependencyAnalyzer`（MA2001/MA2002/MA2003）在编译期校验
- 服务实例仅由手动注册创建（框架不隐式实例化）。世界未初始化时依赖校验推迟到 `Initialize(Async)` 的拓扑排序期；世界已初始化后的运行时注册则要求依赖当场已就绪，否则注册立即抛 `GameException`
- 缺失依赖与循环依赖均抛 `GameException`（fail-fast，循环错误消息含环成员）：前者在拓扑排序期或运行时注册期，后者只可能在拓扑排序期

需要运行时延迟解析时，统一使用 `GameServices` 的静态查找方法：

```csharp
public class BattleService : ServiceBase
{
    protected override void OnInit()
    {
        if (GameServices.TryGetService(out DebuggerService debugger)) // 可选依赖，未注册返回 false
        {
            debugger.Enable();
        }
    }
}
```

### 依赖交付口径：拉取而非构造注入

依赖交付采用「`OnInit` 内经 `Context` 拉取」而非构造注入，是带对冲机制的刻意取舍，不是欠账。四个语义约束使构造注入与本容器模型不相容：

1. **两阶段注册时序**：构造发生在入图期（注册），依赖就绪发生在拓扑激活期（`OnInit`）——构造点早于依赖就绪点。构造注入要么拿到未初始化的依赖，要么把构造推迟到激活期；后者要求容器接管实例创建，与「实例由调用方创建、测试可换入、settings 可指定后端」的注册模型相抵
2. **作用域动态选优**：契约解析按 Gameplay > Scene > App 运行时选优；构造注入把依赖引用冻结在构造点，Scene 作用域重置后捕获的 Scene 依赖就是已关闭实例
3. **依赖目标是实例而非类型**：服务后端来自 settings 的 `[SerializeReference]`（Unity 反序列化不走构造参数），容器绑定的是预创建实例；自动构造需要引入「类型 → 工厂 + 生命周期」的整层决策，等于重造一个 DI 容器
4. **Mono 双轨不可构造**：`ServiceMono{TScope}` 经 `AddComponent`/Awake 物化，没有构造注入通道；纯 C# 与 Mono 两轨的依赖风格必须一致

另有一条引擎硬约束：Unity 2022.3 对应 C# 9，源生成器只能新增代码、不能改写既有构造函数（拦截器是 C# 12 特性）。

拉取式的传统短板（依赖隐藏、错误晚爆）由三层对冲补齐：`[ServiceDependency]` 声明经 `ServiceDependencyAnalyzer`（MA2001/MA2002/MA2003）在编译期校验；注册期依赖就绪校验与拓扑排序 fail-fast（缺失与循环依赖即抛，错误消息带环成员）；`ServiceWorld` 可实例化，依赖图可做隔离测试。

演进口径：字段级解析钩子（`[Resolve]` + 生成 `OnInit` 前置解析）与生成工厂（opt-in）是保持本模型前提下的 DX 增强备选，均未列入计划——记录在此，防止后人把本节当作待补的构造注入欠账。

### 统一服务查找

动态服务查找的唯一入口是 `GameServices` 静态外观——服务类内部与非服务代码使用同一组方法，无需注入任何提供者：

| 方法 | 说明 |
|------|------|
| `GetRequiredService<T>()` | 跨作用域查找服务，未找到抛 `GameException`（Gameplay > Scene > App 优先级）；容器未构建时同样抛出 |
| `GetService<T>()` | 跨作用域查找服务，未找到返回 null |
| `TryGetService<T>(out T)` | 跨作用域尝试查找服务，返回 bool |
| `GetAppService<T>()` | App-only 解析：只查 App 作用域，不看 Gameplay/Scene 覆盖（`GameApp.Xxx` 缓存绑定语义）；世界未建/未初始化抛 `GameException`，未注册返回 null |
| `GetRequiredAppService<T>()` | 同上，未注册抛 `GameException` |

### 组合根与内置服务注册

框架组合根：`GameAppSettings.InitializeAppServices()`（`BeforeSceneLoad` 阶段调用）注册全部内置 App 服务，随后一次提交第二阶段：

```csharp
// 注册清单由 BuiltinServiceRegistrationGenerator 生成：对每个 static 服务宿主发射 WarmBackend 预热
// （settings 解析 → 注册进容器；描述符不持有静态槽，读面经 AppServiceCache 可见）
BuiltinServiceRegistration.RegisterAll();   // 仅入图，顺序无关

// UI 服务同形态：预热按 UIServiceSettings 构建并注册 IUIService 契约（与其它服务一致）
GameApp.onServicesComposing += () => GameServices.RegisterService(EServiceScopeKind.App,
    new UIServiceBuilder().WithSettings(UIServiceSettings.Instance).Build());

await GameServices.Default.InitializeAsync();                    // 按 [ServiceDependency] 拓扑序统一驱动 OnInit
```

内置服务进清单的来路是 `[ProviderHandlerHost]` 的接口契约宿主：源生成器收集 static 宿主，生成的程序集级 `BuiltinServiceRegistration.RegisterAll()` 逐个发射 `WarmBackend` 预热（settings 解析出的后端经容器登记契约绑定）。项目侧自建服务**不进清单**——在自己的装配点（如 `GameApp.onServicesComposing` 订阅方）显式调用 `GameServices.RegisterService`（实例由项目创建，作用域与轮询能力随声明），或把描述符挂 `[ProviderHandlerHost]` 走 settings 后端选型。`[ServiceDependency]` 声明在世界初始化的拓扑排序期校验并排序（缺失依赖 fail-fast，与注册顺序无关）；接口目标须为某宿主自报的契约接口。组合根尚未跑到就被访问服务时，`GameApp.Xxx` 访问器抛 `InvalidOperationException`（不自举、不懒装配）。自定义服务的后端实现可在对应 `XxxSettings` 的 Inspector 中通过 Provider 下拉框替换。

### 后端异步生命周期

服务后端（`XxxBackend : ServiceBase`）的异步生命周期由容器承接：实现 `IServiceInitializableAsync` 的后端在世界 `InitializeAsync()` 中按拓扑序驱动 `OnInitAsync()`（禁止运行时注册）；实现 `IAsyncShutdownService` 的后端在异步关闭中按逆激活序先执行 `OnShutdownAsync(CancellationToken)`（预算耗尽时令牌取消，在途 await 协作退出）。工具处理器（`FrameworkHandler` 派生，如 `LogSink`/`JsonSerializer`）生命周期全部同步（`Internal_Init`/`Internal_Shutdown` 直驱），不挂异步钩子。

### 服务事件

服务生命周期通知统一经 `IServiceInterceptor`：

```csharp
public sealed class ServiceAuditInterceptor : IServiceInterceptor
{
    public void OnServiceRegistered(IService service, Type interfaceType, EServiceScopeKind scope) =>
        Debug.Log($"Service registered: {interfaceType.Name} in {scope} scope");

    public void OnServiceUnregistered(IService service) =>
        Debug.Log($"Service unregistered: {service.GetType().Name}");
}

// 注册：GameServices.AddInterceptor(new ServiceAuditInterceptor());
```

### MonoBehaviour 服务

继承 `ServiceMono<TScope>`（`TScope` 为作用域标记：`AppScope` / `SceneScope` / `GameplayScope`），`Awake` 自动注册到对应作用域，`OnDestroy` 自动注销：

```csharp
public class MyMonoService : ServiceMono<AppScope>
{
    protected override void OnInit() { /* Awake 注册后自动调用 */ }
    protected override void OnShutdown() { /* OnDestroy 注销前自动调用 */ }

    private void Update() { /* Unity 自身生命周期驱动（基类没有对应的可覆写成员） */ }
    // AppScope 自动 DontDestroyOnLoad；SceneScope/GameplayScope 随场景卸载自然销毁
}

// 直接挂载到场景对象即可——无需手动注册
```

依赖查找使用 `GameServices.GetRequiredService<T>()` / `TryGetService<T>()`；同契约重复注册自动销毁多余 GameObject（幂等）。

> **注意**：MonoBehaviour 服务不可实现 `IServiceTickable` / `IServiceFixedTickable` / `IServiceLateTickable` / `IServiceGizmoDrawable`——分别由 Unity 自身的 `Update()` / `FixedUpdate()` / `LateUpdate()` / `OnDrawGizmos()` 驱动；实现其中任一个都会在注册时抛 `GameException`（Gizmo 尤其没有退路：Unity 对组件上的 `OnDrawGizmos` 魔法方法是无条件调用的，容器再驱动一次就是双份绘制）。

### 服务拦截器（AOP）

```csharp
public class ProfilingInterceptor : IServiceInterceptor
{
    public int Priority => 100;

    public void OnBeforeScopeTick(EServiceScopeKind scope, float elapseSeconds, float realElapseSeconds)
    {
        // 本作用域一帧轮询开始——采样窗口起点
    }

    public void OnAfterScopeTick(EServiceScopeKind scope, float elapseSeconds, float realElapseSeconds)
    {
        // 本作用域一帧轮询结束——采样窗口终点
    }

    public void OnServiceShutdown(IService service)
    {
        // 该服务 OnShutdown() 前
    }
}

GameServices.AddInterceptor(new ProfilingInterceptor());
```

六个拦截点，全部默认空实现：

| 方法 | 时机 | 异常处置 |
|------|------|------|
| `OnServiceRegistering` | 契约句柄入表**前** | 上抛——唯一的否决通道，抛出即拒绝注册且注册表不留痕迹 |
| `OnServiceRegistered` | `OnInit()` 完成、状态切到 `Initialized` 之后 | 容器就地记录并隔离 |
| `OnServiceShutdown` | 该服务 `OnShutdown()` 调用前（此刻状态仍为 `Initialized`） | 容器就地记录并隔离 |
| `OnServiceUnregistered` | `OnShutdown()` 已调用且已从注册表移除 | 容器就地记录并隔离 |
| `OnBeforeScopeTick` | 该作用域本帧全部服务 Tick 之前 | 容器就地记录并隔离 |
| `OnAfterScopeTick` | 该作用域本帧全部服务 Tick 之后 | 容器就地记录并隔离 |

- **粒度是契约**：同一实例以 N 个契约注册会收到 N 次 `OnServiceRegistering`/`OnServiceRegistered`，`contractType` 参数是注册契约而非实现类型。待初始化阶段附加的契约，其 `OnServiceRegistered` 推迟到 `OnInit()` 之后统一发出——收到 Registered 即可用。
- **没有逐服务 Tick 回调**：轮询通知以「作用域一帧」为边界；逐服务耗时监控走编辑器诊断旁表（`PollAvgMs` / `PollPeakMs`，编译期门控）。
- 多个拦截器按 `Priority` 降序执行（同值保持添加序）；`GameServices.Shutdown()` 时清空全部拦截器。
- **观察器不得拖垮宿主**：除否决通道外，任何拦截器抛出的异常都由容器捕获并记录为 Error，后续拦截器与被观察的服务照常执行。

### AOT 安全的延迟解析

`Func<T>` 注入依赖 `MakeGenericMethod`，IL2CPP 下存在裁剪风险。框架服务查找全部走 `RuntimeTypeHandle` 键的内联绑定值类型表——零反射、零装箱，天然 AOT 安全：

```csharp
public class BattleService : ServiceBase
{
    protected override void OnInit()
    {
        // 运行时延迟解析：泛型方法直接调用，无 MakeGenericMethod 路径
        var stats = GameServices.GetRequiredService<StatsService>();
    }
}
```

### 运行时服务注册

动态增删单个服务（Mod 系统、DLC 热加载等场景）：

```csharp
// 运行时注册——依赖必须已初始化就绪（缺失即 fail-fast），通过后立即驱动 OnInit
GameServices.RegisterService(EServiceScopeKind.Gameplay, new BuffService());

// 显式契约注册——以接口为契约键，依赖声明仍从实现类型读取
GameServices.RegisterService(EServiceScopeKind.Gameplay, typeof(IBuffService), new BuffService());

// 多契约绑定——同一实例依次以多个契约注册，只初始化/关闭一次
GameServices.RegisterService(EServiceScopeKind.Gameplay, typeof(IBuffService), buff);
GameServices.RegisterService(EServiceScopeKind.Gameplay, typeof(BuffService), buff);

// 运行时注销——立即驱动 OnShutdown；注销后可以全新实例重新注册同契约
// （多契约实例：注销任一契约即摘走整个实例，其余契约随之失效）
GameServices.UnregisterService<BuffService>(EServiceScopeKind.Gameplay);
```

> `EDeferMode` 只对**世界已初始化**的运行时路径生效：迭代中（Tick 内）调用默认延迟到本轮迭代结束后执行（`EDeferMode.Defer`），传入 `EDeferMode.Throw` 则立即抛异常（fail-fast）。世界尚未初始化时服务只是入挂起图、不参与轮询列表，不存在迭代冲突，该参数被忽略。RegisterService 的契约类型 = `typeof(T)` 具体类型，解析也必须用同一类型 `GetRequiredService<T>()`。初始化进行中两类变更操作（注销、关闭作用域）一律 fail-fast。

#### 重复契约策略

同作用域内已占用契约再次显式注册**不同实例**时，按 `GameServices.DuplicateContractPolicy` 处置：

| 策略 | 行为 | 默认 |
|------|------|------|
| `EDuplicateContractPolicy.Skip` | 静默丢弃新实例并返回既有实例 | 发布构建 |
| `EDuplicateContractPolicy.Warn` | 记录警告后丢弃新实例——意外抢占契约不再静默 | 编辑器/开发构建 |
| `EDuplicateContractPolicy.Throw` | 抛出 `GameException`（fail-fast） | 显式配置 |

```csharp
// 排查期开启强校验
GameServices.DuplicateContractPolicy = EDuplicateContractPolicy.Throw;
```

> 同实例重复注册始终幂等返回既有实例；已占用契约再次注册**同一实例**的其他契约走多契约绑定路径，不受本策略影响。`Warn`/`Skip` 下**被丢弃的那个实例不会被框架关闭**——它从未入图，框架无从接管其生命周期。

### 服务访问状态与降级边界

`GameApp.Xxx` 只读容器已绑定实例，**不做懒装配、不做逐方法降级**。四种状态下语义统一：

| 状态 | 判定 | `GameApp.Xxx` / `Get<T>` | `TryGet<T>` / `IsAvailable<T>` |
|---|---|---|---|
| 启动前 / 未注册 | 世界未建或契约未绑定 | 抛 `InvalidOperationException` | 返回 `false` / `null` |
| 世界初始化中 | 已入图、`OnInit` 未完成 | 已绑定即可读（容器按绑定版本投影） | 同左 |
| 世界已初始化、服务未绑定 | 未注册或已注销 | 抛 `InvalidOperationException` | 返回 `false` / `null` |
| 世界关闭中 / 已关停 | `world.IsShuttingDown` 或世界已销毁 | 抛 `InvalidOperationException`（读面降级为未绑定） | 返回 `false` / `null` |

- 清理路径（`TimerHandleExtensions`、`DelayTask.Reset`、池化对象 `Dispose` 取消句柄等）必须容忍未就绪/关停期：经 `GameApp.TryGet<T>` 判空后降级为空操作/默认值，不得抛 `InvalidOperationException`
- 业务/组件的 `Awake` / `OnEnable` / `OnDestroy` / `OnDisable` 等早于组合根或晚于关停的回调同样按容错边界处理（`GameApp.TryGet<T>` 或 `IsAvailable<T>` 守卫）
- 需要 fail-fast 的启动序缺陷（预热缺失、依赖未就绪）由组合根与容器初始化期判红（`GameException`），不靠访问器兜底

### 世界隔离与作用域订阅

框架内置服务固定为**默认世界的 App 级单例**：`GameApp.Xxx` 只是默认世界 App 服务的 API 投影，不承载第二套实例；隔离世界（`new ServiceWorld()`）只用于业务服务、测试桩与沙盒，其内的服务经世界实例或注入的 `Context` 访问，`GameApp.Xxx` 看不到它们。

- **读面缓存只认默认世界**：`AppServiceCache<T>` 以「默认世界引用 + `AppBindingVersion`」判失效，世界重建、服务注销/换绑后自动重解析（`AppServiceCacheTests`）。
- **换服务后端**：测试/编辑器工具经生成的 `Internal_UseBackend(next)` 替换默认世界的 App 绑定并返回旧绑定，`next` 为 `null` 即解绑，替换期间其它 App 服务不受影响（`FacadeTestSeamTests`）。
- **作用域订阅**：`EventBus.SubscribeScoped(scope, handler)` 登记进默认世界的作用域台账，`EventBus.SubscribeScoped(world, scope, handler)` 登记进指定世界；`ShutdownScope` / 世界销毁只清理本世界登记的订阅，两个世界互不串删订阅（`ScopedEventIsolationTests`）。清账在该作用域全部服务 `OnShutdown` 之后，退订幂等。
- **进程级通道**：事件通道本身不世界化——未登记作用域的订阅跨世界存活，须手动成对退订；作用域台账**只隔离退订归属，不隔离消息投递**，两个同时存活的隔离世界仍会通过全局 `EventChannel<TEvent>.Instance` 互相收到事件。需要消息级隔离时应使用实例化事件通道或按世界显式路由，勿依赖 `SubscribeScoped(world, ...)` 实现投递隔离。

### 异步关闭

实现 `IAsyncShutdownService` 的服务在异步关闭管线（`ShutdownAsync` / `ShutdownContainerAsync` / `ServiceWorld.DisposeAsync`）中按**逆激活序**（= 逆初始化序）先执行 `OnShutdownAsync(CancellationToken)`，再执行同步 `OnShutdown()`：

```csharp
public class BundleCacheService : ServiceBase, IAsyncShutdownService
{
    public async UniTask OnShutdownAsync(CancellationToken cancellationToken)
    {
        ShutdownRequested = true;      // 同步段：先拒绝新操作、取消服务令牌
        await UnloadAllBundlesAsync(cancellationToken); // 异步段：等在途操作，预算到期可被打断
    }

    protected override void OnShutdown() { /* 同步清理 */ }
}

// 异步关闭单个作用域
await GameServices.ShutdownContainerAsync(EServiceScopeKind.Gameplay);

// 异步关闭全部作用域
await GameServices.ShutdownAsync();

// 优雅退出：异步关闭框架后退出应用
await GameApp.QuitAsync();
```

- **预算由宿主统一给**：`GameAppSettings` 的「框架关闭」分组配置单作用域总预算（默认 5 秒）与单服务预算（默认 2 秒），容器在 `OnShutdownAsync` 外围计时。单项超时或作用域预算耗尽即记 `Fatal` 并放行同步兜底——`OnShutdownAsync` 本身始终被调用（同步段负责取消服务令牌），放弃的只是等待。服务不得自行约定预算；确需自测排空时读 `GameAppSettings.ServiceShutdownTimeout`，与容器计时同源。
- **预算令牌**：`OnShutdownAsync` 的 `cancellationToken` 由容器按该服务的预算创建，**预算耗尽即取消**——在途 await 应据此协作退出（通常与自有服务令牌 `CreateLinkedTokenSource` 链接）；因它抛出的 `OperationCanceledException` 属预期路径，容器不记错误。旧的无参 `OnShutdownAsync()` 已移除（预算到期只能"不再等待"、阶段在后台持续跑）。
- **`OnShutdownAsync` 的写法**：同步段只做"停止接收新任务 + 取消令牌"，异步段等待在途操作；随后的同步 `OnShutdown` 只负责清槽、退订、调试面板等收尾。关闭期间框架 Tick 停止，`OnShutdownAsync` 不得依赖框架 Tick 推进（UniTask 自身的 PlayerLoop 仍在跑）。
- **回调先于关闭完成**：每个服务的异步阶段结束后，容器冲刷 `MainThreadDispatcher` 的积压队列——在途操作在工作线程入队的主线程回调先于同步 `OnShutdown` 派发，订阅方不会在服务关闭之后才收到它的事件。
- **复活的实例要能再次工作**：允许复活的宿主（`AllowsRevival`）重新装配后，上一段生命周期的"已关闭"标记须随 `OnInit` 轮换，否则第二次起异步操作全被拒绝。
- **退出口径**：能 `await` 的退出流程走 `GameApp.QuitAsync()` / `GameApp.ShutdownAsync()`；`Application.quitting` 与编辑器退出 Play 无法等待，仍走同步 `Shutdown()` 兜底，强退可能丢失最后一次写入。
- **守卫**：持有 `CancellationTokenSource` / 缓存的 `UniTask` / `Task` / `Timer` 字段的服务必须实现 `IAsyncShutdownService`，`Runtime/` 源码不得出现 `async void`（`AsyncShutdownContractTests`）。

### 运行时调试

在运行时调试器（DebuggerComp）的 Service System 窗口中可查看已注册服务的接口、实现、作用域、优先级与 Tick 接口实现情况（数据来自 `GameServices.GetDiagnosticInfo()`），以及各作用域的活跃状态（`HasApp` / `HasScene` / `HasGameplay`）。

服务调试面板改经能力接口 `IServiceDebuggerPanels` 声明：`DefaultDebuggerBackend.OnInit` 按激活序扫描各作用域已注册服务并挂接 `IServiceInterceptor`，跟进运行期注册、注销与关停，自动登记/摘除后端的调试面板；服务后端不再依赖 `IDebuggerService`，也不在 `OnInit` 里手工注册面板。插件后端实现同一接口即可接入。

编辑器与开发构建还会统计每个服务的轮询耗时——均值 `PollAvgMs` / 峰值 `PollPeakMs` / 采样数 `PollSamples` 随诊断信息一并返回；调用 `GameServices.ResetPollStatistics()` 可清零统计窗口。发布构建不采集（零开销）。

## 注意事项

- `GameServices` 仅允许主线程调用（编辑器/开发构建由断言强制，发布构建不参与编译）；后台线程/异步回调请通过 `MainThreadDispatcher` 的 `Post`/`Send` 切回主线程。隔离世界（`new ServiceWorld()`）不做该断言，可跨线程用于并行测试。
- 消费政策三车道（详见「ProviderHandlerHost 服务架构」）：游戏业务代码走 `GameApp.Xxx` 接口入口（如 `GameApp.Audio.Play(...)`、`GameApp.UI.OpenAsync(...)`）；框架服务互调走 `Context` 契约注入并缓存字段；动态/容错查找走 `GameApp.Get<T>()` / `TryGet<T>()`。
- `GameServices.GetRequiredService<T>()` 未注册时抛出 `GameException`；`GetService<T>()` 返回 null；`TryGetService<T>()` 返回 bool。
- 注册描述符只面向契约接口：描述符文件内引用具体 `XxxBackend` / `XxxSettings` 类型报 MA1005（`[ProviderHandlerHost]` 特性参数、`CreateDefaultBackend` / `GetBackendFromSettings` 工厂体与 XML 文档注释按设计豁免；读设置经各域 `XxxSettingsPolicy` 静态政策容器）；后端之间互调走 `Context.GetRequiredService<T>()`，不调 `GameApp.Xxx` 兄弟入口（`BackendDependencyGuardTests` 源码扫描守卫）；描述符文件不得声明业务静态字段（`s_Warned*` 一次性诊断闩与 `static readonly` 除外），运行态归描述符外的域内容器（如 `AssetMaintenanceState`、`LocalizationPreviewState`）。
- `AppServiceCache<T>` 是 `GameServices` 与生成代码的内部读面，Runtime 内手写代码不得直接引用；`GameServices.SetAppServiceForTests` 只由生成的 `Internal_UseBackend` 委托调用，生产代码禁止调用。
- 同一作用域重复注册同契约幂等跳过（返回既有实例），嵌套依赖链重复注册免疫；以不同实例抢占已占用契约按 `DuplicateContractPolicy` 处置（开发默认告警、发布静默、可配 Throw）。注意 `Warn`/`Skip` 下**被丢弃的那个实例不会被框架关闭**——它从未入图，框架无从接管其生命周期。
- 单个服务在轮询中抛异常：编辑器与开发构建记录后立即上抛（fail-fast）；发布构建记录后隔离续跑，不影响同帧其他服务。同一服务在同一轮询类别连续失败达到阈值（默认 300）即被摘除出该轮询列表并汇总告警一次（熔断）；服务条目保留、重新注册即完全重置。阈值挂在世界上（`ServiceWorld.TickFailureTripThreshold`，框架内部可调，不对外暴露），隔离世界各持一份、互不污染。
- 宿主可挂轮询异常回调：`ServiceWorld.PollExceptionHandler = (service, method, exception) => …` 逐次接收（先记日志与回调，再计数与熔断）；回调自身抛出只记日志，不外溢到轮询循环。未设置时零调用开销。
- 服务必须派生 `ServiceBase` 或 `ServiceMono<TScope>`：容器经 `IServiceLifecycle` 驱动并读取状态，裸实现 `IService` 的类型在注册时即被拒（其状态永远读不到 `Initialized`，声明它为依赖的服务会误报"依赖未就绪"）。
- 循环依赖在世界初始化的拓扑排序期抛 `GameException`（错误消息含环成员）；注册期不做环检测（两阶段下注册顺序与依赖链无关）。
- 初始化进行中（`ServiceWorld.IsInitializing`）不得注销服务或关闭作用域，两者均抛 `GameException`；等 `Initialize`/`InitializeAsync` 返回后再做。
- MonoBehaviour 服务不可实现 `IServiceTickable` / `IServiceFixedTickable` / `IServiceLateTickable` / `IServiceGizmoDrawable`——使用 Unity 自身的对应生命周期。
- 编辑器下退出 Play 模式时 `GameApp` 会自动调用 `GameServices.Shutdown()`，兼容跳过域重载的 Enter Play Mode Options 设置。

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [Timer](Timer.md) · [GameApp](GameApp.md) · [Singleton](Singleton.md)
