# PlayerLoopDriver 逻辑驱动

> 剥离 MonoBehaviour 的游戏帧逻辑驱动：由 Unity PlayerLoop 直接回调，订阅不随场景/宿主销毁而丢失。

## 背景

`Runtime/Services/Timer`（`TimerService`）是统一的计时子系统（四级时间轮 + 帧计时），提供 `Delay` / `WaitFrame` 等能力；它经 `IServiceTickable` 由 `GameServices.Tick` 推进，而 `GameServices.Tick` 本身装配在本驱动的 Update **核心钩子**上（先于全部用户订户，且不参与熔断）。`IUpdateHandler` 面向游戏侧系统与 DI 组合根，二者不要混用。

## 架构

| 组件 | 职责 |
|------|------|
| `internal PlayerLoopDriver`（`Moirai.Atropos`） | 零分配静态注册表 + Drive 入口；框架内部，不对外 |
| `internal PlayerLoopInjector`（`Moirai.Atropos`） | 注入 / 复原 Unity `PlayerLoopSystem`，两个方向都只动本框架的三个标记 |
| `IUpdateHandler` / `IFixedUpdateHandler` / `ILateUpdateHandler` | 接口式逻辑处理器（推荐，DI 友好），经 `GameApp.AddXxxHandler` 注册 |
| `IPlayerLoopPriority` | 可选驱动顺序（数值小者先执行） |
| `GameApp` 静态外观 | **对外唯一入口**：`AddUpdateListener` 等 Action 订阅 + `AddXxxHandler` / `AddFrameHandler` 接口订阅，自身不含 MonoBehaviour |
| `GameAppHost` | 唯一的轻量 Mono 宿主：协程 / Gizmos / ApplicationPause，只做转发 |

注入点：

- `PlayerLoop.Update` 开头 → Framework Update
- `PlayerLoop.FixedUpdate` 开头 → Framework FixedUpdate
- `PlayerLoop.PreLateUpdate` 末尾 → Framework LateUpdate（晚于 MonoBehaviour.LateUpdate）

注入与复原都只动本框架自己的三个标记：注入基于 `GetCurrentPlayerLoop()`，不覆盖 UniTask 等第三方系统；`RestoreDefault()` 逐项摘掉那三个标记，**不**把整条引擎默认循环盖回去——那会连带拆掉第三方的 Pump，而它们不会自行重新注入。`SubsystemRegistration` 阶段只复位注入标志并缓存 Drive 委托。

每个 Drive 入口先调用 `GameTime.StartFrame()` 采样本帧时间快照，再依次驱动接口 Handler 与 Action 回调——**两类订阅读到的是同一帧的值**。

## 快速上手

```csharp
using Moirai.Atropos;

// 接口方式：可携带状态、经 DI 注入依赖，并可用 IPlayerLoopPriority 指定阶段内顺序
public sealed class MySystem : IUpdateHandler
{
    public void Update(float deltaTime, float unscaledDeltaTime)
    {
        // 禁止堆分配
    }
}

// 游戏侧 / 组合根中注册
GameApp.AddUpdateHandler(mySystem);
GameApp.RemoveUpdateHandler(mySystem);

// 一个类实现多个阶段接口时，一次登记其实现的全部阶段
GameApp.AddFrameHandler(myMultiStageSystem);

// 无状态的零散挂钩
GameApp.AddUpdateListener(OnUpdate);
GameApp.RemoveUpdateListener(OnUpdate);
```

> `PlayerLoopDriver` 本身是 **internal**：注册表、`Raise*` 引擎事件转发、`ResetForTests` 一类测试接缝都不对外，
> 游戏侧一律走上面的 `GameApp` 门面。框架内部（含 `InternalsVisibleTo` 白名单程序集）可直接用
> `PlayerLoopDriver.Register` —— 它是同名三重载，传一个多阶段对象会因二义性编译不过，
> 需 `RegisterAll(handler)` 或显式转型 `Register((ILateUpdateHandler)handler)`；
> 门面的 `AddXxxHandler` 按参数类型各自唯一，没有这个问题。

## 零分配契约

`DriveUpdate` / `DriveFixedUpdate` / `DriveLateUpdate` 及所有 Handler 实现：

- 使用 `for` 循环，禁止 LINQ / 闭包 / 字符串拼接
- 驱动中注册/注销进入**所属阶段各自**的延迟缓冲，该阶段迭代结束后提交；跨阶段注册互不串台。同帧对同一对象的注册/注销按**后调用者生效**对消（含「已激活对象先注册再注销」这种冗余序列，注销仍会生效）
- 订阅方抛异常时由 `finally` 复位 driving 标记并提交缓冲，不会永久滞留（异常本身的处置见下节）
- **线程契约**：注册表无锁，注册/注销仅允许主线程（越线程 fail-fast 断言，而非静默丢订阅）；后台线程先经 `MainThreadDispatcher.Post/Send` 回主线程
- Profiler Marker：`PlayerLoopDriver.Update` 等

## 驱动模式

帧驱动有两种推进方式，由 `GameApp.DriveMode` 切换：

| 模式 | 谁推进 | 时间源 |
|------|--------|--------|
| `EDriveMode.Auto`（默认） | 运行态按 Unity PlayerLoop 时机推进；编辑态由编辑器更新泵推进 | 运行态为引擎时间源（`Time.*`），编辑态为可控时钟 |
| `EDriveMode.Manual` | 环境泵空转，只由 `GameApp.StepFrame(deltaTime)` 推进 | 可控时钟：换入时从引擎时间源对齐，之后只在被推进时走字 |

```csharp
GameApp.DriveMode = EDriveMode.Manual;
GameApp.StepFrame(1f / 60f);           // Fixed → Update → Late 各一次
GameApp.DriveMode = EDriveMode.Auto;   // 换回原时间源，环境泵恢复
```

- 单步内三阶段读**同一份时间快照**，FixedUpdate 恰好一次，不按步长累积补步；缩放增量 = 步长 × `Time.timeScale`，`PauseGame` / `GameSpeed` 照常生效
- `StepFrame` 在非手动模式下抛 `GameException`；框架关闭时空转。驱动器离线时切手动只记模式、不动时间源，换钟推迟到下一次启动
- 手动驱动期间换入的是可控时钟，原先的时间源在切回时原样归还；`Time.*` 仍读引擎实况，只有 `GameTime.*` 走可控时钟
- **编辑器更新泵**：编辑态没有 PlayerLoop 可挂，`GameApp.Initialize` 改为订阅 `EditorApplication.update` 逐拍推进，单步增量取编辑器时钟并钳到 `Time.maximumDeltaTime`；手动驱动下泵只对时、不推进，切回自动时首帧增量仍是一拍之长
- 帧订户多是**累积式状态**（位置 += 速度 × 增量），只能向前推进；倒放与寻址要走时间纯函数求值或快照加重演，不能靠倒着调 `StepFrame`

## 编辑态运行

整个 `GameApp`（含服务世界）可以在编辑态启动，帧由编辑器更新泵推进；进 Play 时编辑态实例先关停，Play 会话照常由 `AfterSceneLoad` 的自动入口重新启动。

- **启动**：PlayerLoop Debugger 的 `Run In Editor`（内部调 `GameApp.Boot()`；该方法已收为 `internal`，其 `AfterSceneLoad` 自动入口在编辑态不触发）。`GameAppSettings.Initiation` 的引擎默认值（帧率 / 速度等）不会被推送
- **推进**：`EDriveMode.Auto` 下按 `EditorApplication.update` 逐拍推进；切 `Manual` 后点 `Step` 或调 `GameApp.StepFrame` 单步
- **关停**：`GameApp.Shutdown()`；进 Play（`ExitingEditMode`）与脚本重载前自动关停，正常广播 Destroy
- **边界**：编辑态没有 PlayerLoop 与 MonoBehaviour 消息，`[GameAppHost]` 只查找不创建，协程、Gizmos、`ApplicationPause` 转发不可用；服务世界按设置照常装配，依赖运行态引擎设施的服务（场景加载、输入等）自行按 `Application.isPlaying` 判定

## 帧时间线回放

`Runtime/Kernel/GameApp/Replay/` 提供步进式录制与重演，建立在手动驱动与可控时钟之上：

- 参与者实现 `IReplayParticipant`：`CaptureState` / `RestoreState` 供出可快照状态，`CaptureInput` / `ApplyInput` 供出每步输入；确定性前提（相同状态 + 输入 + 步长 → 相同状态）由参与者自守
- `ReplayTimeline(stepDelta, snapshotInterval)` 编排：`BeginRecord` 切手动驱动，`RecordStep` 先收输入再 `GameApp.StepFrame`，每 interval 步落关键帧；`EndRecord` 后 `Seek`（向前逐步重演，向后恢复最近关键帧 + 拨回时钟 + 重模拟）、`Play` / `Advance`（负 `PlaybackSpeed` 倒放，`IsLooping` 端点回卷）
- `Dispose` 丢弃数据；录制时切过手动则恢复自动。录制中不接受的成员变更（注册只在 Idle），避免录制途中介入漂移

```csharp
var timeline = new ReplayTimeline(1f / 60f);
timeline.Register(mover);            // IReplayParticipant
timeline.BeginRecord();
for (int i = 0; i < 120; i++) timeline.RecordStep();   // 或在帧回调里逐步录
timeline.EndRecord();

timeline.Seek(60);                   // 任意步寻址（Scrub）
timeline.PlaybackSpeed = -1f;        // 倒放
timeline.Play();
timeline.Advance(Time.deltaTime);
timeline.Dispose();
```

## 异常处置

订户异常按**编译期分级**处置，与内核 `ServiceScope` 同一约定（驱动侧常量为 `PlayerLoopDriver.RETHROW_SUBSCRIBER_EXCEPTIONS`，内核侧为 `RETHROW_TICK_EXCEPTIONS`，两处独立声明、需同步修改）：

| 构建 | 行为 |
|------|------|
| 编辑器 / 开发构建 | `Error` 级记录完整栈后**上抛**——缺陷第一时间暴露，不做静默降级 |
| 发布构建 | `Error` 级记录后**隔离续跑**——单个订户不截断同阶段其余订户 |

连续失败熔断在两档构建下都生效：同一订户在同一阶段**连续**异常达到 `FailureTripThreshold`（默认 300，约 120fps 下 2.5 秒；赋值下限钳制为 1）即被摘出该阶段并 `Warning` 一次——开发构建是先摘除、当帧仍上抛，故熔断在编辑器里也观察得到。成功一次即归零计数，故间歇性故障不会被累计成熔断；注销即抹除该订户的失败计数，重新注册完全重置。

两处豁免，确保订户级故障永远无法反过来禁用框架自身：

- **核心钩子**（`SetCoreUpdateCallback` 等）：`GameServices.Tick/FixedTick/LateTick` 走这里，先于全部用户订户执行，且**永不参与熔断**。框架自身的心跳若能被熔断摘除，一个项目订户的连抛就会让整层服务静默停摆且无恢复路径。核心钩子仍按上表分级处置（开发期上抛、发布期隔离）。
- **关闭 / 销毁与生命周期广播**（`AddDestroyCallback`、`ApplicationPause`）：逐项调用（`GetInvocationList` 有分配，故只用于低频事件），单项异常不阻止其余项，且**开发构建也不上抛**——清理与切后台存档这类回调被截断等于静默漏掉后续每一项的响应。对焦与退出不在这张表里：`GameApp` 自己订 `Application.focusChanged` / `Application.quitting`，按同样的逐项隔离转发成 `onApplicationFocus` / `onApplicationQuit`。

其余 Unity 事件表（gizmos）仍是裸多播调用：仅编辑器派发，某一项抛出会截断该次广播中排在后面的订户。

`IUpdateHandler` 实现若是已 `Destroy` 的 `MonoBehaviour`，调用即抛 `MissingReferenceException`；`Drive` 的 `null` 判定只覆盖被摘除的槽位，不替代 Unity 的伪造 null 检查——请在 `OnDestroy` 里显式 `Unregister`。

## 生命周期

| 时机 | 行为 |
|------|------|
| `SubsystemRegistration` | 复位注入标志、缓存 Drive 委托；Driver 标记 Shutdown；`GameAppHost` 复位退出标记 |
| `GameApp.Initialize`（`BeforeSceneLoad`） | `PlayerLoopDriver.Initialize()` 注入（编辑态改为启动编辑器更新泵，不触碰 PlayerLoop）并装配内置核心钩子，随后物化 `GameAppHost`；注入后按循环实况校验三标记，缺失则不置注入标志并告警 |
| `AfterSceneLoad` | 自愈校验：第三方（`BeforeSceneLoad` 及其之前，含同阶段晚于本框架者）基于默认循环重建导致标记丢失时，按循环实况自动补插并告警。**相位不可提前到 `BeforeSceneLoad` 或更早**——注入发生在 `BeforeSceneLoad`，早于它时 `s_Injected` 恒为 false，首行判定即返回，校验永不执行 |
| `GameApp.Shutdown` / 退出 Play | 广播 Destroy → 清空注册表 → `RestoreDefault()` 逐项摘掉本框架三个标记（第三方注入原样保留）→ 销毁宿主（应用退出流程除外：退出期引擎随场景 teardown 自行销毁，跳过主动 Destroy）；编辑态停编辑器更新泵。两条路径都把驱动模式与时间源归位 |
| ECS 重置 PlayerLoop 后 | 发生于 `AfterSceneLoad` 之前的重建由自愈校验补插；更晚的重建（如自定义 bootstrap 末尾）需在那之后调用 `PlayerLoopInjector.Reinject()` |

## DI（VContainer 等）

将 Handler 实现注册为服务，在组合根 `InitializeAsync` 后：

```csharp
var system = container.Resolve<MySystem>();
GameApp.AddUpdateHandler(system);
```

驱动与对象创建解耦；注销走 `GameApp.RemoveUpdateHandler(system)`，多阶段系统用
`GameApp.AddFrameHandler` / `RemoveFrameHandler`。

## 兼容注意

- **UniTask**：注入基于当前循环，不覆盖 UniTask 系统。关闭走 `RestoreDefault()`，UniTask 的注入**原样保留**，其 `await` 在框架关闭后仍能续跑——退出流程里的异步存档、调试器的 `Shutdown (Restart)`（`GameApp.Shutdown()` 之后接着 `LoadScene`）都依赖这一点。要把整条循环换回引擎默认，项目侧自行 `PlayerLoop.SetPlayerLoop(PlayerLoop.GetDefaultPlayerLoop())`，注意 UniTask 的 Pump 不会随之回来。
- **ECS/DOTS**：Entities 可能在 `BeforeSceneLoad` 重置 PlayerLoop——发生于自愈校验之前/早期的重建会被自动补插；若重置在校验之后（如自定义 bootstrap），初始化完成后 `PlayerLoopInjector.Reinject()`。
- **ApplicationPause**：Unity 无纯 C# 事件，由 `GameAppHost.OnApplicationPause` 转发到 `PlayerLoopDriver.RaiseApplicationPause`；订阅存在静态表，宿主重建即恢复派发。
- **Gizmos**：同理，`GameAppHost.OnDrawGizmos(Selected)` 转发到 `PlayerLoopDriver.RaiseDrawGizmos(Selected)`；仅编辑器有派发者，打包后表为空即无副作用。
- **协程**：`GameApp.StartCoroutine` 经 `GameAppHost.Instance` 取用；宿主销毁只影响在跑的协程，不影响任何订阅。

## 编辑器调试

菜单 **Window → PlayerLoop Debugger**（Odin 窗口）：

- **状态**：标记在位数与 `IsInjected`、驱动处于 `Shutdown` 还是 `Driving`、`GameTime` 与引擎 `Time` 两个时钟对照——帧号不跟着 `Time` 走就说明驱动没在跑
- **阶段表**：Update / FixedUpdate / LateUpdate 各自的注入点是否仍在循环里（含其在上游相位列表中的下标）、接口 Handler 与 Action 回调数量
- **循环树**：可折叠、可按类型名过滤、可只看注入点。Moirai 标记标绿；"挂着委托却不是 Moirai"的第三方 Pump（UniTask 等）标蓝——关闭流程保住的就是它们。`Locate Moirai` 一键展开三处注入点
- **按钮**：Refresh / Ensure Injected / Reinject / Restore Default，直接对应 `PlayerLoopInjector` 同名方法；`Restore Default` 与关闭流程走同一实现（只摘本框架标记）
- **驱动控制**：编辑态下 `Run In Editor` 启动整个 `GameApp`、`Stop` 关停；运行期间可在 `Manual` / `Auto` 间切换，`Manual` 下 `Step` 以 1/60 秒推进一帧。状态区同步显示驱动方式（Driving / 编辑器泵 / Shutdown）与推进模式
- **自动刷新**：按可设间隔重扫循环并统计

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [GameApp](GameApp.md)
