# Procedure 服务

> 自包含的游戏流程管理：把启动、热更、预加载等阶段建模为一个个可切换的流程状态。

Procedure 服务（`ProcedureService`）是一台自包含的状态机——内部维护状态字典与当前状态，不依赖任何外部状态机服务。每个游戏阶段（启动、检查更新、下载资源、加载程序集、预加载等）都是一个 `ProcedureBase` 状态。可用流程与入口流程由 `ProcedureServiceSettings` 配置，启动场景里的 `GameEntry` 预制体上挂着 `BuildInProcedureStarter`，它在 `Start` 里等一帧后读取该配置里的流程实例并启动（运行期不做类型名反射、不用 `Activator`），无需手写引导代码。通过 `ProcedureService` 静态外观访问。

## 核心特性

- 自包含状态机：`ProcedureService` 内部维护 `Dictionary<Type, ProcedureBase>` 状态字典，自行驱动 `Tick` 轮询，不依赖外部 FSM 服务
- 实例化配置：`ProcedureServiceSettings` 以 `[SerializeReference]` 直接持有流程清单与入口下标，`BuildInProcedureStarter` 在 `Start` 等一帧后读取清单启动（排在框架自启动之后）——改类名、挪程序集都不会在玩家设备上炸，流程类型也不会被 IL2CPP 裁掉
- `[ProcedureLauncher]` 标记：只有标记该 Attribute 的 `ProcedureBase` 子类才会被 `ProcedureServiceSettings` 扫描收录（编辑器 Reset 时自动扫描，默认以名称含 `ProcedureLaunch` 的流程作为入口）
- 双套切换入口：流程内部可用基类 `ChangeState<T>()`（无参，通过内部 `Owner` 引用）；外部（如热更层）可用 `GameApp.Procedure.ChangeState<T>()`
- 支持运行时重建：`RestartProcedure` 清理旧状态后按新流程列表重建并以第一个流程启动

## 核心类型

命名空间：`Moirai.Atropos.Procedure`

| 类/接口 | 说明 |
|---------|------|
| `ProcedureService` | internal 注册描述符（`[ProviderHandlerHost]`）；用户面 `GameApp.Procedure`（`IProcedureService`）：`StartProcedure` / `HasProcedure` / `ChangeState` / `GetProcedure` / `RestartProcedure` 及 `CurrentProcedure`、`CurrentProcedureTime`；服务未就绪/关停中 `GameApp.Procedure` 抛 `InvalidOperationException`，容错读走 `GameApp.TryGet<IProcedureService>`；后端直接调用未初始化同样 fail-fast |
| `IProcedureService` | 流程服务契约（实现类 `: ServiceBase`）；`ProcedureBase` 子类经内部 `Owner` 引用回调本处理器 |
| `DefaultProcedureBackend` | 默认实现（`: ServiceBase, IServiceTickable, IProcedureService`），内置状态字典与轮询驱动 |
| `ProcedureBase` | 流程基类（独立抽象类），提供 `OnInit / OnEnter / OnUpdate / OnLeave / OnDestroy` 无参生命周期与 `ChangeState<T>()` 切换 |
| `AsyncProcedureBase` | 异步流程基类：`RunAsync(CancellationToken)` + `TryChangeState<T>(token)` + `RetryAsync`（默认 3 次 / 3 秒，用尽停在本步），接管 `OnEnter/OnLeave/OnDestroy` 的取消与清理 |
| `ProcedureServiceSettings` | 框架设置（面板名「流程设置」）：`[SerializeReference]` 流程清单 + 入口下标（运行期只认这一份配置） |
| `ProcedureLauncherAttribute` | 类标记 Attribute，标记可被流程系统收录的 `ProcedureBase` 子类 |
| `IProcedureEvent` / `ProcedureTransitionKind` / `ProcedureTransitionRecord` | 流程域事件标记接口（`public interface IProcedureEvent { }`）与切换记录（`GameApp.Procedure.onProcedureChanged` 的广播载荷、`TransitionHistory` 的历史条目）；`onProcedureChanged` 为后端实例事件，随所属世界关闭清理订阅，不跨世界共享 |

## 快速上手

定义一个流程并标记收录（来自 `Templates~/@Requirements/Scripts/GameBase/Procedure` 的真实示例）：

```csharp
using Moirai.Atropos;
using Moirai.Atropos.Procedure;

// 流程基类：标记 [ProcedureLauncher] 才会出现在 ProcedureServiceSettings 的可用列表
[ProcedureLauncher]
public abstract class ProcedurePremainBase : ProcedureBase
{
    public abstract bool UseNativeDialog { get; }
}

// 具体流程
public class ProcedureLaunch : ProcedurePremainBase
{
    public override bool UseNativeDialog => true;

    protected override void OnEnter()
    {
        base.OnEnter();
        // 启动阶段初始化（模板中此处初始化热更 UI：LauncherMgr.Initialize()）
    }

    protected override void OnUpdate(float elapseSeconds, float realElapseSeconds)
    {
        base.OnUpdate(elapseSeconds, realElapseSeconds);

        // 流程内部切换到下一阶段（基类提供的 protected 方法，无参）
        ChangeState<ProcedureInitPackage>();
    }
}
```

在流程外部查询与切换：

```csharp
// 当前流程与停留时间
ProcedureBase current = GameApp.Procedure.CurrentProcedure;
float seconds = GameApp.Procedure.CurrentProcedureTime;

// 查询/获取流程实例
bool has = GameApp.Procedure.HasProcedure<ProcedureSplash>();
ProcedureBase proc = GameApp.Procedure.GetProcedure<ProcedureSplash>();

// 外部强制切换（例如热更代码中的跳转逻辑）
GameApp.Procedure.ChangeState<ProcedurePreload>();
```

## 配置与扩展

### 流程生命周期

`GameApp.Procedure.Initialize(params ProcedureBase[] procedures)` 对每个状态注入 `Owner` 引用并调用 `OnInit()`；`StartProcedure` / `HasProcedure` / `ChangeState` / `GetProcedure` 直接操作内部字典。流程生命周期：

| 流程回调 | 签名 | 说明 |
|----------|------|------|
| `OnInit` | `()` | `Initialize` 时对每个状态调用一次 |
| `OnEnter` | `()` | 进入流程时调用 |
| `OnUpdate` | `(float elapseSeconds, float realElapseSeconds)` | 每帧轮询（逻辑/真实流逝时间），由 `IServiceTickable.Tick` 驱动 |
| `OnLeave` | `(bool isShutdown)` | 离开流程时调用（`isShutdown` 为 `true` 表示因服务关闭而离开） |
| `OnDestroy` | `()` | 状态销毁时调用 |

### 启动链参考

`Templates~/@Requirements/Scripts/GameBase/Procedure` 提供了完整的启动流程模板，典型链路为：

```text
ProcedureLaunch -> ProcedureSplash -> ProcedureInitPackage -> ProcedureInitResources
-> ProcedureCreateDownloader -> ProcedureDownloadFile -> ProcedureDownloadOver
-> ProcedureClearCache -> ProcedureLoadAssembly -> ProcedurePreload -> ProcedurePrepare4Entrance
```

其中 `ProcedureInitResources` 演示了与 Resource 服务的配合：调用 `GameApp.Asset.RequestPackageVersion()` 获取远端清单版本、写入 `GameApp.Asset.PackageVersion` 后用 `GameApp.Asset.LoadPackageManifestAsync(packageVersion)` 更新清单，再按播放模式（`EAssetPlayMode.HostPlay` / `WebGLPlay`、是否 `GameApp.Asset.UpdatableWhilePlaying`）决定走下载流程还是直接预加载。

### 重启流程

```csharp
// 清理旧状态，用新流程列表重建，并以列表第一个流程启动（返回是否成功）
bool ok = GameApp.Procedure.RestartProcedure(
    new ProcedureLaunch(),
    new ProcedureInitPackage(),
    new ProcedurePreload());
```

## 注意事项

- 使用流程前必须先 `Initialize`，否则直接调用后端（`DefaultProcedureBackend`）的 `StartProcedure` / `ChangeState` 等会抛出 `GameException("You must initialize procedure first.")`（经 `GameApp.Procedure` 调用在服务未就绪/关停中抛 `InvalidOperationException`）；常规项目由 `BuildInProcedureStarter` 在 `Start` 里等一帧后自动完成。
- 引导失败 fail-fast：`BuildInProcedureStarter.StartProcedure()` 在流程服务未注册、类型解析失败或入口流程无效时抛出 `GameException`（经 UniTask 未观察异常通道输出错误日志）——启动链配置错误属发布级缺陷，静默吞掉会让玩家面对永久黑屏，不要在调用侧捕获吞掉。
- 异常回滚语义：`ChangeState` / `StartProcedure` 中目标流程 `OnEnter` 抛异常时异常上抛并回滚——`ChangeState` 回滚到切出流程（恢复其驻留时长，轮询安全），`StartProcedure` 回滚到未启动态（修复后可重试）；若 `OnEnter` 内已完成嵌套重定向，保留嵌套终态不回滚。失败的切换不写入切换历史。
- 关停异常隔离：服务关闭时逐流程隔离 `OnLeave(true)` / `OnDestroy` 异常（记 Error 日志后继续），单个坏流程不阻断其余流程的销毁回调；关停切换记录在 finally 保证下仍写入。
- `Initialize` 部分失败：任一流程 `OnInit` 抛出即整体 fail-fast（`IsStateReady` 保持 false），已完成 `OnInit` 的流程不做回收（保留现场供诊断），调用方应丢弃整批流程实例后重建传入。
- 入口流程按「清单下标」指定：在设置面板的 Entrance Procedure 下拉里选，重命名流程类不影响配置；下标越界在启动时 fail-fast。
- 流程实例直接序列化在设置资产里并跨多次启动复用：运行期状态一律写 `[NonSerialized]` 字段并在 `OnInit` 复位，只有可配置项才用 `[SerializeField]`；流程类仍需无参构造（编辑器扫描/迁移时要实例化）。
- 异步流程继承 `AsyncProcedureBase`：在 `RunAsync(CancellationToken)` 里串行 await，离开流程时在途操作被取消，推进用 `TryChangeState<T>(token)`（取消后的续体不再切状态机），失败重试交给 `RetryAsync`。不要再写「协程 + 完成旗标 + OnUpdate 轮询」那一套（参考模板 `ProcedureClearCache` / `ProcedureInitResources` / `ProcedureCreateDownloader`）。
- `ProcedureBase.OnUpdate` 含两个时间参数（`elapseSeconds` / `realElapseSeconds`），重写时注意保持签名一致。
- `ChangeState<T>()` 是无参方法——通过 `ProcedureBase` 内部持有的 `Owner`（`IProcedureService` 实现）引用委托切换，无需在调用时传递服务实例。

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [Asset](Asset.md) · [Scene](Scene.md)
