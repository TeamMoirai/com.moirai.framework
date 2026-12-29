# 线程模型

> 状态：**硬规则**。违反即缺陷；由 `GameServicesThreadAffinityTests`（L1）固定。

## 规则

1. **主线程限调用**：用户面服务入口 `GameApp.Xxx`、服务注册描述符（`XxxService`）与 Handler 的公共 API 仅限 Unity 主线程调用。
   内核在注册/解析入口有 `GameServices.EnsureMainThread` 守卫（编辑器与开发构建断言，发布构建内联为无操作）；
   轮询回调（`Tick` / `FixedTick` / `LateTick`）由 `ServiceWorld` 在主线程 PlayerLoop 驱动，不存在后台 Tick。
2. **后台线程切回**：后台线程只能经 `MainThreadDispatcher`（`Runtime/Foundation/Utilities/Threading/`）切回主线程后，再触达框架 API；
   不得在后台线程直接调用 `GameApp.Xxx`、Handler、`GameServices`，或发布需要即时处理的框架事件。
3. **后端回调亲和性**：后端（`ISaveSerializer`、存档存储 / 压缩 / 云后端等）若在后台线程完成 IO，回调进入框架前必须切回主线程。

## 现状说明

- 存档管线的工作线程段（序列化 / 压缩 / 加密 / 落盘）只操作纯 .NET 数据，不触达 Unity 主线程 API；
  文件级串行门在调用线程进入、释放落在线程池（`Leave` 不假设主线程，见 `SaveBackend.RunWriteOnThreadPool`）。
- UniTask 切线程的续体回到主线程后，方可调用服务 API（UniTask 切换语义见框架异步规范）。
- IO 类后端的超时 / 重试 / 熔断口径见 [IoResilience](IoResilience.md)（契约文档，由 `SaveWriteNoRetryTests` / `SaveIdempotenceTests` 固定）。

## 契约测试

| 用例 | 层级 | 固定内容 |
|------|------|----------|
| `GameServicesThreadAffinityTests` | L1 | 后台线程直接调用门面入口抛断言异常；主线程调用放行 |
| `MainThreadDispatcherTests` | L1 | 后台线程经 `Post` / `Send` 切回主线程的正向路径 |

## 相关类型

| 类型 | 位置 | 职责 |
|------|------|------|
| `MainThreadDispatcher` | `Runtime/Foundation/Utilities/Threading/` | 后台 → 主线程调度入口 |
| `GameServices.EnsureMainThread` | `Runtime/Kernel/GameServices.cs` | 注册 / 解析入口的主线程守卫（编辑器 / 开发构建断言） |
| `ServiceWorld.Tick` | `Runtime/Kernel/Internal/ServiceWorld.cs` | 主线程 PlayerLoop 驱动的服务轮询 |
