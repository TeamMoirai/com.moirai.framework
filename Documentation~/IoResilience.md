# IO 类后端韧性边界

> 状态：**契约口径**（重构方案 W9.2）。读写超时 / 重试 / 幂等声明与结果语义的权威口径；由文末契约测试固定。
> 适用范围：存档（`Save` 域）、资源（`AssetService` 底层 YooAsset）、云存档（`CloudSaveStorageBackend`：管线级云同步的推送重试与超时口径见 `Save.md` 云存档节）三类 IO 后端。

## 超时与重试口径

| 操作 | 超时 | 重试 | 依据 |
|------|------|------|------|
| 读取（含云镜像裁决读） | 可配置（后端自行实现，框架不代管） | 有限次、可配置、仅幂等操作 | 读重试无副作用，可安全重放 |
| 写入（upsert / 改名） | 可配置（后端自行实现） | **默认不自动重试** | 未声明幂等的写入重放可能放大损伤（重复扣费、重复追加） |
| 幂等删除 / 清理（本地文件与目录） | 后端自定 | 有限次退避重试（内建文件后端 `DELETE_RETRY_COUNT` 次） | 删除终态一致、重放无副作用；应对杀毒软件/云同步短时锁文件 |
| 元数据查询（`Exists` / 写时查询） | 可配置 | 有限次可配置 | 纯只读，天然幂等 |

- 框架层**不新增**统一重试器：内建 `FileSaveStorageBackend` 为本地进程内 IO，不存在网络级超时/重试语义；云后端引入时由后端自行实现并在其文档声明，消费口径按本表。
- 「默认不自动重试」只约束**单次写入不重放**（upsert / 改名的重复执行会放大损伤）；幂等删除与临时文件清理允许后端有限次退避重试，二者不矛盾。写失败仍如实抛出，由上层决定是否重放业务写操作。
- 写入失败必须显式告知调用方：块 / 组件 / 实体写入口抛 `GameException` 并派发 `SaveFailedEvent`，读 / 删类裸名 API 返回 `SaveResult<T>` / `SaveError` / `bool`；由上层决定是否重试——禁止框架内静默重放或静默跳过写操作。

## 幂等声明

- 契约：`ISaveIdempotentBackend`（`Runtime/Services/Save/Models/`），`IsWriteIdempotent` 能力位。
- **未声明者按不幂等处理**：未实现该接口的后端，上层与重试器不得自动重试其写入。
- 内建 `SaveStorageBackend` 基类声明 `IsWriteIdempotent => true`（本地写经原子替换 / 日志位中转，任一时刻主档完整或旧档完整可恢复，重复写入终态一致）；云镜像类派生按真实语义覆写。

## 熔断复用（裁定）

后端调用级熔断**不新增独立实现**，复用既有两级熔断面：

| 层级 | 机制 | 位置 | 粒度 |
|------|------|------|------|
| 服务轮询熔断 | 连续失败达 `DEFAULT_TICK_TRIP_THRESHOLD` 摘出轮询列表 + 历史标记 | `ServiceScope`（`TrippedFromPoll`） | 逐服务逐帧 |
| PlayerLoop 订户熔断 | 订阅异常分级 + 连续失败摘除 | `PlayerLoopDriver` | 逐订户 |

- 后端 IO 调用发生在存档管线工作线程内联段与 `SaveServiceHandler` 串行门内，失败经 `SaveError` / `SaveFailedEvent` 显式返回——不存在「重复调用已熔断后端」的热路径；调用级熔断器无既有消费者，遵循「不新造框架已有抽象」暂不落地。
- 云后端（W5 方案 B 启用时）引入「切换中」状态后，随真实消费点一并复议本裁定。

## 结果语义映射（现状 → 口径）

四类结果语义不与表示编程错误的 `GameException` 混用；现状映射如下：

| 语义 | 现状载体 | 说明 |
|------|----------|------|
| 后端未就绪 | `SaveError.HandlerNotReady`（`SaveResult`） | 读路径降级语义（处理器未就绪或读能力缺失同款）；写路径不降级，处理器未就绪时抛 `GameException` |
| 切换中 | ——（W5 方案 B 未启用，不存在） | 启用后随方案 B 定义专用枚举值 |
| 超时 | `TimeoutException`（仅关闭预算路径，`ShutdownBudget`） | IO 读超时为后端自管职责，结果仍归 `SaveResult` |
| 取消 | `OperationCanceledException` / `CancellationToken`（UniTask 口径） | 调用方主动取消，非故障 |

- 编程错误（空引用、非法参数、契约违例）仍走 `GameException`；数据故障（损坏、校验失败）走 `SaveError` 枚举——两族语义不再合并。
- 后端未实现门面写路径所需的能力契约属契约违例：`SaveBlock` / `SaveMetadata` / `SaveComponentsAsync` / `SaveEntitiesAsync` fail-fast 抛带接入指引的 `GameException`；读路径与截图 sidecar 缺失才按未就绪同款降级（会话级告警一次）。
- 专用「后端不可用 / 切换中」枚举待云后端落地时随消费点新增，避免制造无消费者的抽象。

## 契约测试

| 用例 | 层级 | 固定内容 |
|------|------|----------|
| `SaveWriteNoRetryTests` | L1 | 存储写失败只尝试一次并如实抛出；上层显式重试可落地 |
| `SaveIdempotenceTests` | L1 | 内建本地后端声明写幂等；派生可覆写为不幂等 |
| `SaveFacadeCapabilityTests` | L1 | 写路径能力缺失 fail-fast；读路径与非关键 sidecar 缺失降级 |

## 相关类型

| 类型 | 位置 | 职责 |
|------|------|------|
| `ISaveIdempotentBackend` | `Runtime/Services/Save/Models/` | 写幂等声明（未声明按不幂等） |
| `SaveStorageCapabilities` | `Runtime/Services/Save/Internal/Storage/` | 后端能力自描述（原子改名 / 真异步 / 易失） |
| `SaveError` / `SaveResult` | `Runtime/Services/Save/Models/` | 数据故障结果语义 |
| `SaveFileGate` | `Runtime/Services/Save/Internal/Storage/` | 同路径串行门（写互斥） |
| `ServiceScope` 轮询熔断 | `Runtime/Kernel/Internal/` | 服务级连续失败摘除与恢复 |
