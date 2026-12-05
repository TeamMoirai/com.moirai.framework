# Moirai Framework - AI 协作配置

## 项目概述

**Moirai Framework** 是一个 Unity 游戏开发框架，提供服务化、高性能的开发解决方案。特性全景见 [README.md](README.md) 的「核心特性」，服务清单与目录口径见下文。

## 项目结构

```
com.moirai.framework/
├── Runtime/                  # 运行时代码（Moirai.Atropos.asmdef）
│   ├── Kernel/               # 内核：服务注册与生命周期（门面 GameServices / 容器 ServiceScope / 基类 ServiceBase）+ 框架运行底座
│   │   ├── GameApp/          # 启动、帧驱动（PlayerLoop/）、运行期开关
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
│       └── <Module>/         # 模块根平铺门面四件套 + 封闭角色档（见《目录与文件》）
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

## 核心服务

### Runtime Services
- **AudioService** - 音频管理
- **ConfigTableService** - 配置表（Luban）读写与本地化表查询
- **DebuggerService** - 调试工具
- **InputService** - 输入系统
- **LocalizationService** - 本地化
- **ObjectPoolService** - 对象池（GameObject 实例，opt-in 注册，依赖 AssetService）；C# 对象池在 Kernel/MemoryPool，不设服务
- **ProcedureService** - 流程管理
- **AssetService** - 资源管理
- **SaveService** - 存档系统
- **SceneService** - 场景管理
- **TimerService** - 定时器
- **UIService** - UI 框架

服务注册与生命周期由 `Runtime/Kernel` 承接：门面 `GameServices.cs`（+ `GameServices.DiagnosticInfo.cs`）、容器与轮询 `Internal/ServiceScope.cs`、服务基类 `Objects/ServiceBase.cs`。同目录还收拢了框架运行底座（`Events/` 事件总线、`GameApp/` 启动与帧驱动、`MemoryPool/` 内存池、`GameException/`、`FrameworkSettings/` 设置基座、`GameSettings/`、`Singleton/`、`Tasks/`、`GameProfiler/`）。

### Kernel 运行底座
按功能分组平铺在 `Runtime/Kernel/<功能>/`（不含服务层角色档；命名空间仍统一为根 `Moirai.Atropos`）：
- **Events** - 事件总线（`EventBus` / `EventChannel` / `GameEvent` 编译期校验；调试器仅编辑器）
- **GameApp** - 启动、帧驱动与运行期开关（`PlayerLoop/` 次层）
- **MemoryPool** - 内存池与通用池件
- **GameException** - 框架异常约定
- **FrameworkSettings** - 框架设置基座（`FrameworkSettings<T>`、`FrameworkHandler`、`[ProviderHandlerHost]` 宿主侧）
- **GameSettings** - 游戏设置与落盘读回
- **Singleton** - 单例模式
- **Tasks** - 任务系统（`Components/`、`Models/` 次层）
- **GameProfiler** - 性能采样

### Foundation 基础支撑
按功能分组平铺在 `Runtime/Foundation/<功能>/`（没有层级壳，也不用服务层的角色档）：
- **Attributes** - 自定义特性（`BooleanButtonAttribute`、`ConditionAttribute`、`CustomLabelAttribute` 等编辑器绘图/校验用特性；`[ProviderHandlerHost]` 不在这一组，它随设置基座住 `Kernel/FrameworkSettings/`）
- **Constant** - 常量
- **DataStructure** - 数据结构
- **Extensions** - 扩展方法
- **Obfuz** - 混淆虚拟机初始化（`OBFUZ_INSTALLED && ENABLE_OBFUZ` 门控）
- **Utilities** - 工具类（算法、随机、JSON、Tween、日志 `LogUtility` 等；一个关注点一个子目录）

## 框架配置首选形态（Settings + 懒加载）

框架设置资产统一继承 `FrameworkSettings<T>` 并标注 `[FrameworkSetting(title, description, order)]`，只经基类 `Instance` 加载；不要在设置类里另造 `Resources.Load`、静态缓存或自定义 `ResetForTests`。编辑器缺资产时由基类自动创建到 `Assets/Settings/Framework/Resources/`，Player 下回退代码默认值。

可插拔后端/策略用 `[SerializeReference]` 持有 `[Serializable]` 契约基类，并加 `[ProviderDropdown]`，由 Inspector 直接选取具体实现类；内置 `UGUIBackendHandler` / `UITKBackendHandler`，插件各自提供具体子类（参照 `FairyGUIBackendHandler`），不引入按字符串 ID 查目录或额外登记层。

配置项负责封装完整装配细节：`UIBackendHandler` 同时提供 `BackendId` / `Descriptor` / `CreateFactory()` / `CreateCollectionDispatcher()`。`XxxServiceHost` 只做“读设置 → 构建 → 注册”，不得引用任何具体后端命名空间或后端专属适配件；无专属落地器时返回 `null`，由绑定生成代码回退到 `IListView.SetItemCount` 水位语义。

需要按配置装配的服务优先采用非 static `[ProviderHandlerHost(typeof(IXxxService))]` 懒加载宿主：`GetHandlerFromSettings` 从设置解析具体实例并交给生成链注册；测试、Mod 或宿主已提前注入 Handler / 契约注册时直接复用，不再按配置构建。非 static 宿主不进入 `BuiltinServiceRegistration` 预热清单，保持首次取用才装配。

默认实现从启用清单首项推导，不在设置里另设“默认后端 ID / 默认策略 ID”字段；显式覆盖只放在构建器或测试入口（如 `WithDefaultBackendId`）。

## 编码规范

细则（`### 命名规范`、`### XML 文档注释` 及其分级条款）的权威落点在 `.agent/skills/moirai-conventions/references/coding.md`，本文不复述第二套。

执行等级只有一个含义：Mandatory 违反要打回，Prefer 性能敏感区必须、非热路径可放宽，Reference 逐步优化遗留。

可见性口径：框架非公开 API 不向外扩到 `public`；外部插件要用的接缝走契约基类上的 `protected internal`（类型则嵌成嵌套类型，如 `LogHandler.ELogLevel`），`InternalsVisibleTo` 不逐插件放行——细则见 `coding.md` 的《公开面收敛》。

## 测试规范

细则（分层与归属、命名与结构、夹具与隔离、确定性、反射政策、日志断言、基准、公共 API 变更口径、覆盖率与出口准则、可执行守卫）的权威落点在 `.agent/skills/moirai-conventions/references/testing.md`，本文不复述第二套。出口准则以「0 失败才算通过」为准。

## AI 测试流程

六步流程与两条验证环路（pipeline 测试通道、pipeline 状态通道）的权威落点在 `.agent/skills/moirai-conventions/references/verification.md`。

三行硬条件：一次只投一单（`test status` 为 `no_tests`）；结论取 `summary.total/failed` 计数；0 失败才算通过。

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

### 自动触发的技能（Agent Skills，`.agent/skills/`）

上表是显式 `/` 命令；`.agent/skills/` 下有技能，由 AI 按各自 `SKILL.md` 的 `description` 自动选用。
下面的两个是本仓自建，各自带 `references/`（按需加载）与 `scripts/`：

| 技能 | 管什么 |
|------|--------|
| `odin-inspector` | Odin 属性与自定义抽屉做检视面板；写回必须走 `ValueEntry`、布局优先属性驱动 |
| `odin-validator` | Odin Validator 校验器与规则：基类取舍、注册两型、`ref` 报告面、窗口/配置生效值、CI 驱动 |

两份知识都以"先量装机版读数再下笔"为前提——官方文档站描述最新版，dll 里自带的模板原文也不是可编译证据。

**SKILL.md 头部规范（各技能统一，基线 = `.agent/skills/yaml-editing/SKILL.md`）**：骨架固定为 frontmatter →
（仅面向可调用命令面的技能带一段中性引导块）→ `## Triggers` → `# H1`。`## Triggers` 是入口索引而非正文，
写成英文 2–4 条 + 一条中文合并条目（用「、」分隔、不加「触发词：」前缀）；触发信息不在 `description` 里重复，
`description` 统一英文、命令/工具型追加 `Use when …`。跨文件指针一律用包根为基座的反引号全路径（形态见
`.agent/skills/moirai-conventions/SKILL.md` 的指针形态节），不写指向本包不存在文件的相对链接。

## 开发流程

### 1. 新功能开发
1. 确定功能需求
2. 设计服务结构
3. 使用 `/new-service` 创建服务
4. 实现功能逻辑
5. 使用 `/review` 审查代码
6. 使用 `/test` 生成测试

### 2. Bug 修复
1. 使用 `/fix-bug` 分析问题
2. 定位根本原因
3. 实施修复
4. 使用 `/test` 验证修复

### 3. 代码优化
1. 使用 `/optimize` 分析性能
2. 识别瓶颈
3. 实施优化
4. 使用 `/review` 验证优化

### 4. 提交时的文档与 CHANGELOG

提交、文档与 CHANGELOG、发版与 PR 的权威落点在 `.agent/skills/moirai-conventions/references/release.md`。

口径：提交信息 = `type(scope): 中文摘要` + 至多 3 行要点，整条 100 字以内；CHANGELOG 只写净结果与现行事实，破坏性变更前置 ⚠ 给迁移口径，版本号与 Release 由工作流写入。

## 依赖项

### 运行时核心依赖（Client 实装）
- **UniTask** - 异步编程
- **YooAsset** - 资源管理
- **Luban** - 配置表生成器（构建期工具，运行时消费其生成的表代码）

### 可选依赖（`*_INSTALLED` 宏门控，未装也能编译）
- **HybridCLR** - 热更新（`HYBRIDCLR_INSTALLED`）
- **R3** - 响应式编程（`R3_INSTALLED`）
- 其余可选包见 Runtime asmdef 的 versionDefines（Unity UI 两档/Mathematics/Newtonsoft.Json/TextMeshPro/Timeline/R3/HybridCLR/Obfuz）。asmdef 对未安装包的 GUID 引用按 Unity 惯例静默跳过（部分引用在 Client 未装而照常编译）——引用缺失不报错，缺的是宏。
- **三方兼容后端整批不在框架里**：日志（Serilog / Unity Logging / ZLogger）、字符串（ZString / Newtonsoft.Json）、补间（LitMotion / PrimeTween）、对象（Photon Fusion）、资源（Addressables）、音频（FMOD / Wwise）、存档（MemoryPack / MessagePack / protobuf-net / Unity Cloud Save）——插件目录各发行一支，程序集 `Moirai.Plugin.*`，框架只留默认/内置后端；装了对应插件才会出现在 settings 的 Provider 下拉里。门控宏分两档：`ZSTRING_INSTALLED`/`LITMOTION_INSTALLED`/`ADDRESSABLES_INSTALLED`/`UNITY_LOGGING_INSTALLED`/`UNITY_CLOUD_SAVE_INSTALLED`/`ZLOGGER_INSTALLED` 由插件的 versionDefines 定义，`SERILOG_INSTALLED`/`FMOD_INSTALLED`/`WWISE_INSTALLED`/`FUSION2`/`PRIME_TWEEN_INSTALLED`/`MEMORYPACK_INSTALLED`/`MESSAGEPACK_INSTALLED`/`PROTOBUF_INSTALLED` 是工程侧手写档（`PRIME_TWEEN_INSTALLED` 手写的原因：插件目录里那份经 `.asmref` 编进 `PrimeTween.Runtime` 的扩展看不见本插件 asmdef 的宏）。两处例外：`com.unity.nuget.newtonsoft-json` 仍是 `package.json` 硬依赖且 `NEWTONSOFT_JSON_INSTALLED` 仍留在框架 asmdef（事件基类 `[JsonIgnore]`、任务基类、事件调试器与存档迁移的 JSON 改写都无守卫地用它，外置的只是 `JsonHandler` 实现类）；`com.tuyoogame.yooasset` 同理，YooAsset 是资源默认后端、不发行插件。

### 开发工具
- **Odin Inspector** - 编辑器增强
- **TextMesh Pro** - 文本渲染

## 硬性工具调用规范（不可违反）
任何代码分析、定位函数、查找类、追踪调用链路、寻找实现文件、新增功能开发，**第一步必须优先调用 CodeGraph MCP 工具**，禁止跳过 CodeGraph 直接读取文件、禁止 glob 遍历文件。

执行标准流程：
1. 收到需求 → 使用 `codegraph_search` / `codegraph_context` 检索符号、模块、业务代码
2. 根据 CodeGraph 返回结果，按需读取对应文件
3. 基于检索到的真实代码进行修改、方案设计

禁止行为：
❌ 跳过 CodeGraph 直接批量读取文件
❌ 凭空猜测项目内函数、路径、接口定义
❌ 优先使用原生 search codebase 代替 codegraph

工具选择建议：
- 查找函数/类定义：`codegraph_search`
- 梳理调用关系、依赖：`codegraph_context`
- 项目架构概览：`project_overview`

只有当 CodeGraph 检索信息不足时，才允许补充读取文件。

## 持久化类型身份（硬规则）

1. 被 `[SerializeReference]` 持有的类型（含后端内部嵌套持有的：存储后端、压缩与密钥提供方、资源加密器等）以**类型全名**为持久化身份。改名、挪命名空间、挪程序集必须带 `[MovedFrom]`，否则发布构建被 `SerializationBaselineBuildValidator` 阻断；新增类型直接通过。
2. 运行期不得按类型全名解析后端：配置一律引用直选，注册一律走 `[RegisterSerializer]` 源生成工厂或 `SaveSerializerRegistry.Register(backendId, factory)`。`AssemblyUtility` 的类型扫描入口与 `ReflectionUtility.ResolveImplType` 已标记过时，只供编辑器、诊断与一次性迁移。
3. 存档后端的持久化身份是 2 字节 `BackendId`，一经发行不得重排；框架保留区 0–255 不接受外部注册，项目自定义后端从 1000 起。
4. 改动被持有类型、存档后端、`[SaveData]` 块或迁移器后，经菜单 `Moirai/Serialization/Regenerate Serialization Baseline` 重建基线 `Editor/Serialization/serialization-manifest.baseline.json`，并随同一提交入库。
5. 存档线格式有意变更时另起语料版本目录（`Tests/Fixtures~/Save/<版本>/`），旧目录原样保留；回归语料只读，不得为让用例转绿而重建。
6. 迁移历史以 `ISaveMigrator.MigratorId` 对账，不存类型全名；同边同级的多个迁移器必须显式声明 ID。基线登记过的迁移器 ID 不得消失，`[SaveData]` 块键删除会在出包前告警。
7. 热更程序集内不得放存档序列化器实现（热更构建被 `SerializationCompatibilityGate` 阻断）：实现移入 AOT 程序集，或在 AOT 侧显式 `SaveSerializerRegistry.Register(backendId, factory)`。
8. 已发行的后端 ID 用 `SaveSerializerRegistry.MarkDeprecated` 下线（历史块仍可读、新写入 fail-fast），不要 `Unregister`。

## 异步关闭（硬规则）

1. 持有 `CancellationTokenSource`、缓存后台 `UniTask` / `Task` 或启动 Timer 的服务必须实现 `IAsyncShutdownService`；`Runtime/` 源码禁止 `async void`。守卫：`AsyncShutdownContractTests`。
2. `OnShutdownAsync` 的同步段只做两件事——停止接收新任务、取消服务令牌；异步段等在途操作；排空预算读宿主配置（`GameAppSettings.ServiceShutdownTimeout`），服务不得自行约定。随后的同步 `OnShutdown` 只做收尾。
3. 服务的每个异步入口都要经统一的在途登记（关闭后同步抛出）并把调用方令牌与服务令牌链接；新增异步 API 接入同一收口（存档为 `SaveServiceHandler.RunTrackedAsync`），不得绕开。
4. 允许复活（`AllowsRevival`）的服务：一次性关闭标记须随 `OnInit` 轮换，带 `Disposed` 进新世界后必须能再次工作。
5. 能 `await` 的退出流程走 `GameApp.QuitAsync()` / `GameApp.ShutdownAsync()`；`Application.quitting` 无法等待，只作同步兜底。禁止常规卸载路径只调同步 `Shutdown()` 而跳过在途 IO。

细则见 `Documentation~/Kernel.md`〈异步关闭〉与 `Documentation~/Save.md`〈关闭语义〉。

## 世界隔离（硬规则）

1. 服务门面（`XxxService`）不持有静态槽：读面只认默认世界的 App 绑定（生成的 `Internal_PeekHandler()` → `AppServiceCache<T>`，按 `ServiceWorld.AppBindingVersion` 判失效）。`AppServiceCache<T>` 只由 `GameServices` 与生成代码使用，手写代码不得直接引用，也不得另造门面级静态缓存。
2. 静态门面只面向契约接口：门面文件引用具体 `XxxHandler` / `XxxSettings` 类型报 MA1005（`[ProviderHandlerHost]` 特性参数、`CreateDefaultHandler` / `GetHandlerFromSettings` 工厂体与 XML 文档注释豁免）；门面读设置经各域 `XxxSettingsPolicy` 静态政策容器。
3. 框架内部服务互调走 `Context.GetRequiredService<T>()`：Handler 不得调用兄弟服务的静态门面，门面不得经 `GameServices.GetService` 解析。守卫：`HandlerDependencyGuardTests`。
4. 换门面后端只走生成的 `Internal_UseHandler(next)`（替换默认世界 App 绑定、返回旧绑定，桩须派生 `ServiceBase`）；服务门面的 `Handler` 只读，`GameServices.SetAppServiceForTests` 不得手写调用。守卫：`FacadeTestSeamTests`。
5. 作用域订阅用 `EventBus.SubscribeScoped`：台账随世界实例化，世界销毁只清理本世界登记；隔离世界必须用带 `ServiceWorld` 的重载。守卫：`ScopedEventIsolationTests`。
6. 门面文件不得声明业务静态字段（`s_Warned*` 一次性诊断闩与 `static readonly` 除外）：运行态归门面外的域内容器（如 `AssetMaintenanceState`、`LocalizationPreviewState`）。守卫：`HandlerDependencyGuardTests`。
7. 世界关闭中（`ServiceWorld.IsShuttingDown`）不得再懒装配后端——`GameServices.EnsureFacadeAssemblyAllowed` 判红，避免退出途中把后端注册回正在销毁的世界。守卫：`FacadeAppScopeTests`。

细则见 `Documentation~/Kernel.md`〈ProviderHandlerHost 服务架构〉〈世界隔离与作用域订阅〉。

## 线程模型与 IO 韧性（硬规则）

1. 服务门面、Handler 与 `GameServices` 的公共 API 仅限 Unity 主线程调用；`GameServices` 入口有 `EnsureMainThread` 守卫（编辑器与开发构建断言）。后台线程只能经 `MainThreadDispatcher.Post/Send` 切回，不得直接调用。守卫：`GameServicesThreadAffinityTests`。
2. 后端在工作线程完成 IO 后，回调进入框架前必须切回主线程（事件派发走 `MainThreadDispatcher`）；工作线程段只操作纯 .NET 数据，不触达 Unity 主线程 API。
3. 写入默认不自动重试：写失败如实抛出，由上层决定是否重试；后端经 `ISaveIdempotentBackend.IsWriteIdempotent` 声明幂等，未声明按不幂等处理。守卫：`SaveWriteNoRetryTests`、`SaveIdempotenceTests`。
4. 不新增统一重试器与后端调用级熔断器：超时与有限次重试由各后端自行实现并声明，熔断复用服务轮询与 PlayerLoop 订户两级既有面（裁定见 `Documentation~/IoResilience.md`）。
5. 门面写路径能力缺失必须 fail-fast（`GameException` 带接入指引），不得静默跳过写入；读路径与非关键 sidecar（截图）才按未就绪同款降级。守卫：`SaveFacadeCapabilityTests`。
6. 遥测只产生结构化事件：服务初始化失败、异步关闭超预算、存档迁移结果三类必须上报事件经 `GameServices.ReportTelemetry` 发出，通道由宿主经 `GameServices.SetTelemetrySink` 注入（`ITelemetrySink`，须线程安全且不抛出）；未注册通道时空操作，框架不绑定任何分析 SDK。守卫：`GameServicesTelemetryTests`。

细则见 `Documentation~/Threading.md` 与 `Documentation~/IoResilience.md`。

## 注意事项

1. **Unity 版本**：推荐 Unity 2022.3.x
2. **.NET 版本**：API Compatibility Level 为 .NET Standard 2.1（`apiCompatibilityLevel: 6`）；服务契约依赖接口默认方法（DIM），.NET Framework 4.x profile 不支持
3. **平台支持**：Windows、macOS（Standalone——L3 玩家验收基座，IL2CPP 实测）、Android、iOS、WebGL
4. **热更新**：使用 HybridCLR 进行热更新
5. **资源管理**：使用 YooAsset 管理资源

## 常见问题

### Q: 如何添加新服务？
A: 使用 `/new-service` 命令，按照模板创建服务；服务契约接口与 Handler 基座的口径见 [Kernel 文档](Documentation~/Kernel.md)。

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
