# Scene 服务

> 基于资源系统（AssetService）场景加载管线的主/子场景管理服务，经资源系统适配 YooAsset（内置）与 Addressables（插件）等资源后端，提供异步加载、挂起激活、进度回调与子场景卸载能力。

场景服务（`Moirai.Atropos.Scene`）的默认后端 `DefaultSceneBackend` 通过 `GameApp.Asset.LoadSceneAsync` 加载场景，资源系统按当前配置的后端（YooAsset 内置；Addressables 由 `addressables` 插件提供）自动应用对应适配器，产出统一的 `AssetSceneHandle` 句柄。场景服务区分主场景（`LoadSceneMode.Single`，同时只能存在一个）与子场景（`LoadSceneMode.Additive`，可叠加多个）。支持加载到 90% 时挂起、就绪后统一激活的平滑切换模式，并在主场景加载完成后可选触发资源回收。通过 `SceneService` 静态访问器使用。

## 核心特性

- 主场景 / 子场景双轨管理：Single 模式替换主场景，Additive 模式登记到子场景表
- 挂起加载：`suspendLoad` 加载完毕后不自动激活，调用 `UnSuspend` 手动激活，适合做加载完成的统一时机控制
- 进度回调：`progressCallBack` 仅在场景句柄进度发生变化时回报（0~1），成功完成时以 1.0 收尾一次（失败不伪报完成进度），回调异常被隔离记录不中断加载
- 错误契约：加载失败（重复加载、在途互斥、后端错误等）抛出 `GameException`（fail-fast）；卸载失败返回 `false` 并保留登记供重试
- 生命周期事件：`onMainSceneChanged` / `onSubSceneLoaded` / `onSubSceneUnloaded` 主线程同步触发，订阅者异常被隔离记录
- 防重入保护：同一场景加载/卸载过程中重复请求会被拒绝（加载抛 `GameException`，卸载告警并返回 `false`）
- 双标识查询：查询/激活/卸载接口同时接受资源地址与场景短名（短名碰撞时后注册者覆盖并告警）
- 取消语义：`LoadSceneAsync` 的 `CancellationToken` 仅放弃等待（底层加载不可中止），登记与事件由处理器在加载真正结束时收尾
- 多资源包支持：回调式 `LoadScene` 可指定 `packageName` 从指定资源包加载
- 资源后端自适应：场景加载经 `AssetService` 管线，切换 YooAsset / Addressables 后端无需修改场景代码（Addressables 需先装 `addressables` 插件）

## 核心类型

命名空间：`Moirai.Atropos.Scene`（用户面操作句柄为 `SceneHandle`；资源系统底层场景句柄 `AssetSceneHandle` 在 `Moirai.Atropos.Asset`）

| 类/接口 | 说明 |
|---------|------|
| `Moirai.Atropos.Scene.SceneService` | 场景服务静态外观（`[ProviderHandlerHost]`）。查询读面未就绪时降级返回默认值；加载/卸载/激活/解除挂起写路径世界存活但未就绪时抛 `GameException`，关停期空操作/返回默认值；`Handler` 属性懒加载从 `SceneServiceSettings` 创建处理器，配置为空时回退默认实现 `DefaultSceneBackend` |
| `Moirai.Atropos.Scene.ISceneService` | 场景服务契约：后端唯一实现契约（实现类 `: ServiceBase`）；默认实现 `DefaultSceneBackend` 经 `AssetService` 加载并管理主/子场景 |
| `Moirai.Atropos.Scene.SceneHandle` / `SceneHandleExtensions` | 用户面纯值场景操作句柄（`Id` / `Generation`，`Invalid` 表无效）及 YooAsset 风格能力面：`IsDone` / `Progress` / `Error` / `SceneName` / `SceneObject` / `UnSuspend` / `ActivateScene` / `UnloadAsync` / `Release` / `WaitAsync`；不提供 Cancel，加载一经发起不可中止 |
| `Moirai.Atropos.Scene.SceneHandleState` | 由 `ISceneService.TryGetSceneState` 产出的只读状态快照 |
| `Moirai.Atropos.Asset.AssetSceneHandle` | 资源系统场景句柄抽象，由资源后端（内置 YooAsset，或插件提供的 Addressables）适配实现，承载加载进度、激活、解除挂起与卸载 |

## 快速上手

```csharp
// 异步加载主场景（await 用法；返回操作句柄，经 SceneObject() 取场景对象）
SceneHandle handle = await GameApp.Scene.LoadSceneAsync("GameMain", LoadSceneMode.Single);
UnityEngine.SceneManagement.Scene scene = handle.SceneObject();

// 同步发起挂起加载：立即获得句柄，就绪后解除挂起
// 无调用方等待的加载同样会在底层真正完成后自动收尾登记（解除主场景在途互斥并派发事件）
SceneHandle suspended = GameApp.Scene.BeginLoadScene("GameMain", suspendLoad: true);
suspended.UnSuspend();

// 异步加载子场景并监听进度
await GameApp.Scene.LoadSceneAsync(
    "BattleMap", LoadSceneMode.Additive,
    progressCallBack: p => loadingBar.value = p);

// 回调式加载（可指定资源包名；失败回调 SceneHandle.Invalid）
GameApp.Scene.LoadScene(
    "GameMain", packageName: "main-package",
    sceneMode: LoadSceneMode.Single,
    callBack: h => { /* 加载完成，h.IsValid 为真时可用 h.SceneObject() */ },
    progressCallBack: p => Debug.Log($"进度: {p}"));

// 卸载子场景（失败返回 false 并保留登记，可重试）
bool ok = await GameApp.Scene.UnloadAsync("BattleMap");
GameApp.Scene.Unload("BattleMap", callBack: success => Debug.Log($"卸载结果: {success}"));

// 查询
string main = GameApp.Scene.CurrentMainSceneName;
bool loaded = GameApp.Scene.IsContainScene("BattleMap");
bool isMain = GameApp.Scene.IsMainScene("GameMain");
IReadOnlyCollection<string> subs = GameApp.Scene.LoadedSubSceneLocations;
```

## 进阶用法

### 挂起加载与统一激活

`suspendLoad = true` 时场景加载完毕后保持挂起，常用于过渡黑屏/Loading 场景中等待资源与逻辑全部就绪后一次性切入：

```csharp
// 发起挂起加载（子场景同理）
GameApp.Scene.LoadSceneAsync("GameMain", suspendLoad: true);

// 一切就绪后激活场景
bool activated = GameApp.Scene.ActivateScene("GameMain");   // 激活为当前活动场景
bool resumed = GameApp.Scene.UnSuspend("GameMain");         // 仅解除挂起
```

### 多子场景叠加

Additive 子场景可同时加载多个（以 `location` 为键），适合大世界分块、独立玩法房间等结构：

```csharp
await GameApp.Scene.LoadSceneAsync("ChunkA", LoadSceneMode.Additive);
await GameApp.Scene.LoadSceneAsync("ChunkB", LoadSceneMode.Additive);

// 服务关闭（Shutdown）时会自动卸载全部子场景
```

### 加载优先级

`priority` 参数透传给资源后端，用于在多个加载请求并发时调整该场景的加载优先级（默认 100）。

### 生命周期事件

主/子场景加载与卸载完成时派发事件，参数为归一化场景短名；事件在后端实例上同步触发，单个订阅者异常仅记录日志、不影响其余订阅者。事件属于各 `ISceneService` 实例（随所属 `ServiceWorld` 关闭失效），不同世界与默认世界互不串扰。

```csharp
GameApp.Scene.onMainSceneChanged += name => Debug.Log($"主场景已切换: {name}");
GameApp.Scene.onSubSceneLoaded += name => Debug.Log($"子场景已加载: {name}");
GameApp.Scene.onSubSceneUnloaded += name => Debug.Log($"子场景已卸载: {name}");
```

### 取消等待

场景加载一经发起不可中止（引擎与资源后端均无中止能力）。`LoadSceneAsync` 的 `CancellationToken` 仅取消等待与进度回调（放弃等待语义）——await 方收到 `OperationCanceledException`，加载本身仍会继续，登记与 `onSubSceneLoaded` / `onMainSceneChanged` 事件由处理器在加载真正结束时收尾：

```csharp
try
{
    await GameApp.Scene.LoadSceneAsync("BattleMap", LoadSceneMode.Additive,
        cancellationToken: timeoutToken);
}
catch (OperationCanceledException)
{
    // 等待超时/取消：场景仍在后台加载，完成后照常登记并派发事件
}
```

## 注意事项

- 场景资源需纳入资源后端收集构建（YooAsset 收集器 / Addressables 组）；编辑器下使用 YooAsset 后端时请先将 `AssetServiceSettings` 的 `PlayMode` 设为 `EditorSimulate`
- 加载失败一律抛出 `GameException`：重复加载在途中的同地址场景、重复加载已登记的子场景、主场景加载互斥（另一主场景在途）、跨模式同址（已登记为子场景又以 Single 加载，或反之）、资源服务未就绪、后端加载错误
- 回调式 `LoadScene` 不抛异常：无论成败恰好回调一次，失败时以默认场景回调，调用方须检查 `Scene.IsValid()`
- 卸载失败（后端卸载错误、句柄失效）返回 `false` / 回调 `false` 并保留登记，可安全重试；无效地址或存在在途操作时卸载不发起（告警日志）
- `Unload` / `UnloadAsync` 仅针对 Additive 子场景，主场景通过加载新的 Single 场景替换，请勿对主场景调用卸载
- 查询/激活/卸载接口同时接受资源地址与场景短名；场景短名应全局唯一——碰撞时后注册者覆盖反向索引并打 Warning，按名操作可能解析到错误对象
- `progressCallBack` 在句柄完成或失效前只在进度变化时回调（同一进度值不重复回报），回调内勿执行耗时操作；成功完成时以 1.0 收尾一次，失败不伪报完成进度
- 本服务发起的挂起加载（`suspendLoad`）必须最终 `UnSuspend`——底层加载无中止能力，挂起不解除则加载永不完成

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [UI](UI.md) · [Input](Input.md)
