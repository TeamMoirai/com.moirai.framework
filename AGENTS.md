# Moirai Framework - AI 协作配置

## 项目概述

**Moirai Framework** 是一个 Unity 游戏开发框架，提供服务化、高性能的开发解决方案。特性全景见 [README.md](README.md) 的「核心特性」，服务清单与目录口径见下文。

## 项目结构

```
com.moirai.framework/
├── Runtime/                  # 运行时代码（Moirai.Atropos.asmdef）
│   ├── App/                  # 应用层用户面服务入口（GameApp.Timer/Audio/... 返回契约接口；唯一引用全部 Services 契约的位置）
│   ├── Kernel/               # 内核：服务注册与生命周期（容器入口 GameServices / 容器 ServiceScope / 基类 ServiceBase）+ 框架运行底座
│   │   ├── GameApp/          # 启动、帧驱动（PlayerLoop/）、运行期开关、帧时间线回放（Replay/）
│   │   ├── MemoryPool/       # C# 内存池与通用池件
│   │   ├── GameException/    # 框架异常约定
│   │   ├── FrameworkSettings/# 设置基座（FrameworkSettings<T> / FrameworkHandler / [ProviderHandlerHost] 宿主侧）
│   │   ├── GameSettings/     # 游戏设置资产
│   │   ├── Singleton/        # 单例模式
│   │   ├── Tasks/            # 任务系统（Components/、Models/ 次层）
│   │   ├── GameProfiler/     # 性能采样
│   │   └── Events/           # 事件总线（EventBus / EventChannel / GameEvent 编译期校验）
│   ├── Foundation/           # 基础支撑，不依赖服务层；按功能分组平铺，不套服务层的角色档
│   │   ├── <功能组>/         # Attributes / Constant / DataStructure / Extensions / Obfuz
│   │   └── Utilities/        # 横切工具，一个关注点一个子目录（Algorithm / Json / GameLog / Tween …）
│   └── Services/             # 各功能服务（每个服务一份文档，见 Documentation~）
│       └── <Module>/         # 模块根平铺门面四件套 + 封闭角色档（词表见下节指针）
├── Editor/                   # 编辑器代码（Kernel / Services / Tools / Utilities）
├── Tests/                    # EditorMode / PlayMode / Player 三套测试
├── SourceGenerators/         # ProviderHandlerHost 等代码生成器
├── Documentation~/           # 模块文档，一个服务一份中文文档
├── Samples~/                 # 示例（InputSystem Action Prompts）
├── Templates~/               # 代码生成模板
└── Plugins/                  # 第三方插件
```

（`~` 后缀的目录 Unity 不导入包内；工程另在 `Client/` 下，与包分开归属。）

### Runtime 层界守卫与 asmdef 拆分口径

`Runtime/Moirai.Atropos.asmdef` 是单一程序集，Kernel/Foundation/Services 三层是目录约定；层界由可执行守卫承接（`.agent/skills/moirai-conventions/scripts/check_layer_edges.py`，豁免登记在同目录 `layer-edges-debt.json`，单向棘轮——只准降不准升）：

- **Kernel/Foundation → Services**：上游不得以限定名引用 Services 类型（现有豁免仅组合根 `GameAppSettings.Services.cs` 的 `UIService.RegisterEnabledHandlers`）
- **Services → Kernel/Internal**：容器内部件（`ServiceWorld`/`ServiceScope`/`ServiceEntry`/`ContractHandleComparer`）只经容器基座（`ServiceBase`/`Context`）出借

**拆分判据（结论：三拆不可行，暂不拆）**：Foundation 的 7 个 Utility 门面回引 Kernel 的 `GameAppSettings`/`[ProviderHandlerHost]`，Kernel ⇄ Foundation 双向依赖已是事实——任何 Kernel/Foundation 分离都编不过。两拆（Core/Services）可行但前置清单不短：Services 消费 Kernel 大量 `internal`（需立框架内部 IVT 口径）、versionDefines 重分配、Editor/Tests 引用面更新、组合根搬移。触发条件（满足其一再评估）：运行时编译时长超阈值 / 对外独立发行 / 层间越界在守卫下持续增长。评估时从本段开始，不要重新发明三拆。

## 代码地图

`Runtime/Moirai.Atropos.asmdef` 是单一程序集；Kernel / Foundation / Services 是目录约定，命名空间统一为根 `Moirai.Atropos`。

| 层 | 位置 | 内容 |
|---|---|---|
| Kernel | `Runtime/Kernel/<功能>/` | 服务注册与生命周期（门面 `GameServices.cs`、容器与轮询 `Internal/ServiceScope.cs`、基类 `Objects/ServiceBase.cs`）；运行底座 `Events`（EventBus / EventChannel / GameEvent 编译期校验）、`GameApp`（启动/帧驱动/运行期开关，`PlayerLoop/`）、`MemoryPool`、`GameException`、`FrameworkSettings`（`FrameworkSettings<T>` / `FrameworkHandler` / `[ProviderHandlerHost]` 宿主侧）、`GameSettings`、`Singleton`、`Tasks`、`GameProfiler` |
| Foundation | `Runtime/Foundation/<功能>/` | 不依赖服务层，按功能分组平铺：`Attributes`（编辑器绘图/校验特性；`[ProviderHandlerHost]` 随设置基座住 Kernel）、`Constant`、`DataStructure`、`Extensions`、`Obfuz`（`OBFUZ_INSTALLED && ENABLE_OBFUZ` 门控）、`Utilities`（一个关注点一个子目录：算法 / Json / GameLog / Tween…） |
| Services | `Runtime/Services/<Module>/` | Audio / ConfigTable / Debugger / Input / Localization / ObjectPool（GameObject 实例，组合根预热注册（门面 Spawn 只读缓存不触发懒装配），后端依赖 AssetService；C# 池在 Kernel/MemoryPool，不设服务）/ Procedure / Asset / Save / Scene / Timer / UI |

各服务的用法见 `Documentation~/Index.md`；模块内的封闭角色词表见 `.agent/skills/moirai-conventions/references/coding.md`《目录与文件》。

## 框架配置首选形态（Settings + 懒加载）

- 设置资产统一继承 `FrameworkSettings<T>` + `[FrameworkSetting(title, description, order)]`，只经基类 `Instance` 加载；不另造 `Resources.Load`、静态缓存或 `ResetForTests`。缺资产由基类在编辑器自动创建到 `Assets/Settings/Framework/Resources/`，Player 回退代码默认值。
- 可插拔后端/策略用 `[SerializeReference]` 持有 `[Serializable]` 契约基类 + `[ProviderDropdown]`，Inspector 直选具体实现类；不引入按字符串 ID 查目录或额外登记层（插件提供具体子类，参照 `FairyGUIBackend`）。
- 配置项封装完整装配细节（`BackendId` / `Descriptor` / `CreateFactory()` / `CreateCollectionDispatcher()`）。`XxxServiceHost` 只做「读设置 → 构建 → 注册」，不引用具体后端命名空间；无专属落地器返回 `null`，由生成代码回退到 `IListView.SetItemCount` 水位语义。
- 按配置装配的服务同样走 `static partial class XxxService` + `[ProviderHandlerHost]`：装配决策在 `GetHandlerFromSettings`（复用已登记实例 → 否则按 settings 构建），注册由生成宿主 `WarmHandler` 完成并进入 `BuiltinServiceRegistration` 预热清单。
- 用户面服务入口统一为 `GameApp.Xxx`（返回契约接口，`AppServiceCache<T>` 按容器绑定版本失效，未就绪抛 `InvalidOperationException`，不做懒装配与逐方法降级）；`GameApp.Get<T>/TryGet<T>/IsAvailable<T>` 供动态/容错读取。`XxxService` 收敛为 internal 注册描述符（settings 解析、预热、测试接缝），源生成器只发射装配/缓存/测试接缝，不再生成契约转发或读写路径语义。框架内部服务互调经 `Context.GetRequiredService<T>()` 字段缓存，不调用 `GameApp.Xxx`。服务调试面板由后端实现 `IServiceDebuggerPanels` 声明、调试器按作用域自动发现，后端不依赖 `IDebuggerService`。
- 默认实现取启用清单首项，不在设置里另设「默认后端 ID / 默认策略 ID」；显式覆盖只放构建器或测试入口（如 `WithDefaultBackendId`）。

## 编码规范

细则（`### 命名规范`、`### XML 文档注释` 及其分级条款）的权威落点在 `.agent/skills/moirai-conventions/references/coding.md`，本文不复述第二套。

执行等级只有一个含义：Mandatory 违反要打回，Prefer 性能敏感区必须、非热路径可放宽，Reference 逐步优化遗留。

可见性口径：框架非公开 API 不向外扩到 `public`；外部插件要用的接缝走契约基类上的 `protected internal`（类型则嵌成嵌套类型，如 `LogSink.ELogLevel`），`InternalsVisibleTo` 仅开放框架自身编辑器与测试程序集、不逐插件放行（守卫：`check_facade_seams.py` R4）——细则见 `.agent/skills/moirai-conventions/references/coding.md`《公开面收敛》。

## 测试规范

完整细则在 `Documentation~/Testing.md`；代理用的硬约束摘要在 `.agent/skills/moirai-conventions/references/testing.md`（该摘要自身也指向前者）。出口四门：编译 0 error → L1 全量 0 失败 → L2 全量 0 失败 → L3 `Run all in Player` 0 失败；覆盖率不是发布门禁。

## AI 测试流程

六步流程与两条验证环路的权威落点在 `.agent/skills/moirai-conventions/references/verification.md`。

硬条件：一次只投一单（`test status` 为 `no_tests`）；结论取 `summary.total/failed` 计数；0 失败才算通过。

## AI Skills

项目提供以下 Skills（通过 `/` 命令调用）：

| 命令 | 功能 |
|------|------|
| `/new-service` | 创建新服务 |
| `/new-ui` | 创建新 UI |
| `/review` | 代码审查 |
| `/explain` | 解释代码 |
| `/refactor` | 重构代码 |
| `/fix-bug` | 修复 Bug |
| `/add-event` | 添加事件 |
| `/generate-docs` | 生成文档 |
| `/test` | 生成和运行测试 |
| `/optimize` | 性能优化 |
| `/migrate` | 代码迁移 |

### 自动触发的技能（`.agent/skills/`）

由 AI 按各自 `SKILL.md` 的 `description` 选用，无需 `/` 命令：

| 技能 | 用途 |
|---|---|
| `moirai-conventions` | 本包编码/测试/验证/发布规范的细则层；改代码或收尾前加载对应块，本文只留硬约束与指针 |
| `odin-inspector` / `odin-validator` | Odin 检视面板与校验器的本仓写法（写回走 `ValueEntry`、布局优先属性驱动）；两者都以「先量装机版读数再下笔」为前提 |
| `unity-async` / `unity-unitask-design` | Unity 异步与生命周期策略、UniTask 设计规则 |
| `unity-script` / `unity-scriptableobject` / `unity-yaml-editing` | 脚本增删改与编译排错、ScriptableObject 资产、Unity YAML 手工编辑（最后手段） |
| `unity-cli` | 命令行驱动编辑器：安装/许可、构建、测试、场景与资产操作 |

技能头部骨架以 `.agent/skills/yaml-editing/SKILL.md` 为基线；跨文件指针一律用包根为基座的反引号全路径，形态见 `.agent/skills/moirai-conventions/SKILL.md`《指针形态》。

## 开发流程

新功能：`/new-service` 建骨架 → 实现 → `/review` → `/test`；Bug：`/fix-bug` 定位根因 → 修复 → `/test`；优化：`/optimize` 找瓶颈 → 改动 → `/review`（性能改动须有实测收益证据）。判绿口径见《测试规范》《AI 测试流程》。

### 提交时的文档与 CHANGELOG

提交、文档与 CHANGELOG、发版与 PR 的权威落点在 `.agent/skills/moirai-conventions/references/release.md`。

口径：提交信息 = `type(scope): 中文摘要` + 至多 3 行要点，整条 100 字以内；CHANGELOG 只写净结果与现行事实，破坏性变更前置 ⚠ 给迁移口径，版本号与 Release 由工作流写入。

## 依赖项

| 类别 | 依赖 | 说明 |
|---|---|---|
| 运行时核心 | UniTask / YooAsset / Luban | 异步、资源（默认后端）、构建期配表生成（运行时消费生成代码） |
| 可选框架能力 | HybridCLR（`HYBRIDCLR_INSTALLED`）/ R3（`R3_INSTALLED`）/ Obfuz 等 | 版本 defines 见 `Runtime/Moirai.Atropos.asmdef`；未装照常编译，缺的是宏而非 GUID 引用（Unity 惯例静默跳过） |
| 开发工具 | Odin Inspector / TextMesh Pro | 编辑器增强与文本渲染 |

三方兼容后端不在框架本体，各有 `Moirai.Plugin.*` 插件支：日志、字符串、补间、网络对象、资源、音频、存档。装了插件才出现在 settings 的 Provider 下拉。

宏分两档：插件自供（`ZSTRING_INSTALLED` / `LITMOTION_INSTALLED` / `ADDRESSABLES_INSTALLED` / `UNITY_LOGGING_INSTALLED` / `UNITY_CLOUD_SAVE_INSTALLED` / `ZLOGGER_INSTALLED`）与工程手写（`SERILOG_INSTALLED` / `FMOD_INSTALLED` / `WWISE_INSTALLED` / `FUSION2` / `PRIME_TWEEN_INSTALLED` / `MEMORYPACK_INSTALLED` / `MESSAGEPACK_INSTALLED` / `PROTOBUF_INSTALLED`）。`PRIME_TWEEN_INSTALLED` 手写是因为插件的 `.asmref` 扩展编进 `PrimeTween.Runtime`，看不见本插件 asmdef 的宏。

两处例外仍是硬依赖：`com.unity.nuget.newtonsoft-json`（`NEWTONSOFT_JSON_INSTALLED` 留在框架 asmdef；事件基类 `[JsonIgnore]`、任务基类、事件调试器与存档迁移无守卫地用，外置的只是 `JsonSerializer` 实现）与 `com.tuyoogame.yooasset`（资源默认后端，不发行插件）。

## 代码定位

先按符号/类型检索再读文件，结论必须落到亲读的真实代码；禁止凭猜测写路径、接口名或调用关系。检索工具不可用时用仓内搜索与逐文件读取替代，不因工具缺席跳过核实。目录与角色词表见《代码地图》及 `.agent/skills/moirai-conventions/references/coding.md`《目录与文件》；编辑器/测试验证的投单形状见 `.agent/skills/moirai-conventions/references/gates/bridge-protocol.md`。

## 持久化类型身份（硬规则）

1. 被 `[SerializeReference]` 持有的类型（含后端内部嵌套持有的：存储后端、压缩与密钥提供方、资源加密器等）以**类型全名**为持久化身份。改名、挪命名空间、挪程序集必须带 `[MovedFrom]`，否则发布构建被 `SerializationBaselineBuildValidator` 阻断；新增类型直接通过。
2. 运行期不得按类型全名解析后端：配置一律引用直选，注册一律走 `[RegisterSerializer]` 源生成工厂或 `SaveSerializerRegistry.Register(backendId, factory)`。`AssemblyUtility` 的类型扫描入口与 `ReflectionUtility.ResolveImplType` 已标记过时，只供编辑器、诊断与一次性迁移。
3. 存档后端的持久化身份是 2 字节 `BackendId`，一经发行不得重排；框架保留区 0–255 不接受外部注册，项目自定义后端从 1000 起。
4. 基线 `Assets/Settings/Framework/Editor/serialization-manifest.baseline.json` 随**宿主工程**入库（路径常量 `SerializationManifestScanner.BASELINE_PATH`）。改动被持有类型、存档后端、`[SaveData]` 块或迁移器后，经菜单 `Moirai/Serialization/Regenerate Serialization Baseline` 重建并随同一提交入库；纯新增差异在出包前由 `SerializationBaselineBuildValidator` 自动重建（存在未受保护删除或迁移器 ID 缩小时绝不自动重建，照常阻断）。
5. 存档线格式有意变更时另起语料版本目录（`Tests/Fixtures~/Save/<版本>/`），旧目录原样保留；回归语料只读，不得为让用例转绿而重建。
6. 迁移历史以 `ISaveMigrator.MigratorId` 对账，不存类型全名；同边同级的多个迁移器必须显式声明 ID。基线登记过的迁移器 ID 不得消失，`[SaveData]` 块键删除会在出包前告警。
7. 热更程序集内不得放存档序列化器实现（热更构建被 `SerializationCompatibilityGate` 阻断）：实现移入 AOT 程序集，或在 AOT 侧显式 `SaveSerializerRegistry.Register(backendId, factory)`。
8. 云镜像类存储后端（派生 `SaveStorageBackend` 带下沉远端）的同步原语本地提交**必须登记待同步意图，且意图先于数据落盘**（追加式日志 + `RecoverInterruptedWrites` 加载复原）；后台回传任务归处理器持有（`RunTrackedAsync` 在途登记纳入关停排空），不得在后端内部自持后台任务。
8. 已发行的后端 ID 用 `SaveSerializerRegistry.MarkDeprecated` 下线（历史块仍可读、新写入 fail-fast），不要 `Unregister`。

## 异步关闭（硬规则）

1. 持有 `CancellationTokenSource`、缓存后台 `UniTask` / `Task` 或启动 Timer 的服务必须实现 `IAsyncShutdownService`；`Runtime/` 源码禁止 `async void`。守卫：`AsyncShutdownContractTests`。
2. `OnShutdownAsync` 的同步段只做两件事——停止接收新任务、取消服务令牌；异步段等在途操作；排空预算读宿主配置（`GameAppSettings.ServiceShutdownTimeout`），服务不得自行约定。预算耗尽由容器取消传入的 `CancellationToken`（实现方与自有令牌链接，在途 await 据此协作退出）；随后的同步 `OnShutdown` 只做收尾。
3. 服务的每个异步入口都要经统一的在途登记（关闭后同步抛出）并把调用方令牌与服务令牌链接；新增异步 API 接入同一收口（存档为 `SaveBackend.RunTrackedAsync`），不得绕开。
4. 允许复活（`AllowsRevival`）的服务：一次性关闭标记须随 `OnInit` 轮换，带 `Disposed` 进新世界后必须能再次工作。
5. 能 `await` 的退出流程走 `GameApp.QuitAsync()` / `GameApp.ShutdownAsync()`；`Application.quitting` 无法等待，只作同步兜底。禁止常规卸载路径只调同步 `Shutdown()` 而跳过在途 IO。

细则见 `Documentation~/Kernel.md`〈异步关闭〉与 `Documentation~/Save.md`〈关闭语义〉。

## 世界隔离（硬规则）

1. 服务注册描述符（`XxxService`）不持有静态槽：读面只认默认世界的 App 绑定（生成的 `Internal_PeekHandler()` → `AppServiceCache<T>`，按 `ServiceWorld.AppBindingVersion` 判失效）。`AppServiceCache<T>` 只由 `GameServices` 与生成代码使用，手写代码不得直接引用，也不得另造描述符级静态缓存。
2. 注册描述符只面向契约接口：描述符文件引用具体 `XxxBackend` / `XxxSettings` 类型报 MA1005（`[ProviderHandlerHost]` 特性参数、`CreateDefaultHandler` / `GetHandlerFromSettings` 工厂体与 XML 文档注释豁免）；读设置经 `GetHandlerFromSettings`（复杂取数可收进各域 `XxxSettingsPolicy` 静态政策容器）。
3. 框架内部服务互调走 `Context.GetRequiredService<T>()`：后端不得调用兄弟服务的 `GameApp.Xxx` 入口，也不得经 `GameServices.GetService` 解析。守卫：`BackendDependencyGuardTests`。
4. 换服务后端只走生成的 `Internal_UseHandler(next)`（替换默认世界 App 绑定、返回旧绑定，桩须派生 `ServiceBase`）；`GameServices.SetAppServiceForTests` 不得手写调用。守卫：`FacadeTestSeamTests`。
5. 作用域订阅用 `EventBus.SubscribeScoped`：台账随世界实例化，世界销毁只清理本世界登记；多世界共存必须用带 `ServiceWorld` 的重载以避免误删对方订阅，但事件通道仍是进程全局静态单例，台账**不隔离消息投递**——需要消息级隔离须另用实例事件通道或按世界路由。守卫：`ScopedEventIsolationTests`。
6. 注册描述符文件不得声明业务静态字段（`s_Warned*` 一次性诊断闩与 `static readonly` 除外）：运行态归描述符外的域内容器（如 `AssetMaintenanceState`、`LocalizationPreviewState`）。守卫：`BackendDependencyGuardTests`。
7. 世界关闭中（`ServiceWorld.IsShuttingDown`）`GameApp.Xxx` 读面降级为未绑定（抛 `InvalidOperationException`），清理路径经 `GameApp.TryGet<T>` 容错；容器拒绝关闭中注册。守卫：`FacadeAppScopeTests`、`AppServiceCacheTests`。

细则见 `Documentation~/Kernel.md`〈ProviderHandlerHost 服务架构〉〈世界隔离与作用域订阅〉。

## 线程模型与 IO 韧性（硬规则）

1. 服务门面、后端与 `GameServices` 的公共 API 仅限 Unity 主线程调用；`GameServices` 入口有 `EnsureMainThread` 守卫（编辑器与开发构建断言）。后台线程只能经 `MainThreadDispatcher.Post/Send` 切回，不得直接调用。守卫：`GameServicesThreadAffinityTests`。
2. 后端在工作线程完成 IO 后，回调进入框架前必须切回主线程（事件派发走 `MainThreadDispatcher`）；工作线程段只操作纯 .NET 数据，不触达 Unity 主线程 API。
3. 写入默认不自动重试：写失败如实抛出，由上层决定是否重试；后端经 `ISaveIdempotentCapability.IsWriteIdempotent` 声明幂等，未声明按不幂等处理。守卫：`SaveWriteNoRetryTests`、`SaveIdempotenceTests`。
4. 不新增统一重试器与后端调用级熔断器：超时与有限次重试由各后端自行实现并声明，熔断复用服务轮询与 PlayerLoop 订户两级既有面（裁定见 `Documentation~/IoResilience.md`）。
5. 写路径能力缺失必须 fail-fast（`GameException` 带接入指引），不得静默跳过写入；读路径与非关键 sidecar（截图）才按未就绪同款降级。用户面 `GameApp.Xxx` 未就绪/关闭中抛 `InvalidOperationException`；清理路径与组件生命周期回调经 `GameApp.TryGet<T>` 容错。守卫：`SaveFacadeCapabilityTests`、`TimerHandleExtensionsTests`。
6. 遥测只产生结构化事件：服务初始化失败、异步关闭超预算、存档迁移结果三类必须上报事件经 `GameServices.ReportTelemetry` 发出，通道由宿主经 `GameServices.SetTelemetrySink` 注入（`ITelemetrySink`，须线程安全且不抛出）；未注册通道时空操作，框架不绑定任何分析 SDK。守卫：`GameServicesTelemetryTests`。

细则见 `Documentation~/Threading.md` 与 `Documentation~/IoResilience.md`。

## 环境与平台

- Unity 2022.3+ 为包地板，6000.3 为工程验证基线；API Compatibility Level 必须为 .NET Standard 2.1（`apiCompatibilityLevel: 6`）——服务契约依赖接口默认方法（DIM），.NET Framework 4.x profile 不支持。
- 平台：Windows、macOS（Standalone——L3 玩家验收基座，IL2CPP 实测）、Android、iOS、WebGL、微信小游戏。

## 常见问题

### Q: 如何添加新服务？
A: 使用 `/new-service` 命令，按照模板创建服务；服务契约接口与后端基座的口径见 [Kernel 文档](Documentation~/Kernel.md)。

### Q: 如何进行热更新？
A: 见 [安装与运行](Documentation~/Install.md) 的打包运行流程；热更 DLL 构建命令在 `HybridCLR/Build` 菜单。

### Q: 如何优化性能？
A: hot-path 判据与优化手法见 `.agent/skills/moirai-conventions/references/coding.md`，可用 `/optimize` 辅助分析。

### Q: 如何修复 Bug？
A: 测试与判绿流程见 `.agent/skills/moirai-conventions/references/verification.md`，可用 `/fix-bug` 辅助定位。

## 相关资源

- [Moirai Framework GitHub](https://github.com/TeamMoirai/com.moirai.framework)
- [YooAsset 文档](https://www.yooasset.com/)
- [HybridCLR 文档](https://hybridclr.doc.code-philosophy.com/)
- [Luban 文档](https://focus-creative-games.github.io/luban-doc/)
- [UniTask 文档](https://github.com/Cysharp/UniTask)
