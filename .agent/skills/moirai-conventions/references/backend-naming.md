# 可替换后端命名规范（Backend naming）

> 本文件是 Moirai Framework 中「可替换后端」及其配套类型的命名契约的唯一权威落点。
> 存量盘点与推进排期文档已随规范化完成清理；破坏性改名的迁移口径见 `CHANGELOG.md` 的「命名（可替换后端）」条目。

## 1. 目的与定位

框架内存在大量「同一能力、多种实现、运行时择一或并存」的组件。历史命名用 `Handler`、`Provider`、`Impl` 等多个词指称同一类对象，导致读者无法从名字判断该类型是干活的实例、装配用的声明、还是内部算法。

本规范按**功能作用**重新划分角色，为每个角色分配唯一后缀，目标是：看到类型名即可判断它在装配链中的位置与职责。

核心判定：**名字描述「它是什么」，不描述「它怎么被装配」**。`Handler` 描述处理动作，`Provider` 描述供给关系，二者都是装配关系词；可替换后端首先是一个实体——某能力背后的那套实现，故主词为 `Backend`。

## 2. 适用范围

### 2.1 纳入

- `Runtime/Services/**` 中经 settings 下拉、注册表或工厂可替换的能力实现。
- `Runtime/Foundation/Utilities/**` 中可替换的工具实现（日志、JSON、字符串、对象、时间、版本、补间）。
- 插件包中派生自框架后端契约的实现与 SDK 桥接类型（FMOD / Wwise / YooAsset 等）。
- Editor 侧的后端描述符扫描器、下拉绘制器、构建期守卫，以及引用上述类型的测试夹具。

### 2.2 不纳入

- 纯数据面类型：Entry / Lease / Request / Options / Config / Slot、枚举、事件 Args、Attribute（`Models/`）。
- 无替换点的一次性内部辅助类。
- 事件或请求链中真正逐个处理输入的类型（仍用 `Handler`，见 6.1）。
- 服务静态门面 `XxxService`、容器与生命周期机制本身。

## 3. 核心原则

| 编号 | 原则 |
|---|---|
| P1 | 名字描述实体，不描述装配关系 |
| P2 | 一个角色一个后缀，不得复用；同一类型不得承担两个角色 |
| P3 | 两层词汇：服务模块主契约是 `IXxxService`（配 `XxxServiceSettings` 经 `[SerializeReference]` 直选后端，无 Descriptor）；工具族主契约是 `IXxxBackend`（配 `XxxBackendDescriptor`） |
| P4 | 可选能力走独立接口按 `is` 探测，不进主契约 |
| P5 | 技术名只出现在实现类名，契约与描述符名保持技术中立 |
| P6 | 描述符负责「声明与创建」，实例负责「行为与生命周期」，两者不合并 |

## 4. 命名契约

### 4.1 能力边界 `IXxxBackend`

格式：`I` + 模块名 + `Backend`，例如 `IAudioBackend`、`IUIBackend`、`ISaveBackend`。

> **两层词汇**：服务模块（Audio/UI/Save/Timer…）的主契约按服务三件套口径是 `IXxxService`——静态门面 `XxxService` 面向业务代码、后端契约 `IXxxService` 面向容器与替换点、选型经 `XxxServiceSettings` 的 `[SerializeReference]` 直选，**不设 Descriptor**。本节 `IXxxBackend` + `XxxBackendDescriptor` 描述的是工具族（日志/JSON/字符串/补间…）与插件桥接的装配形态。A3「每个契约须有描述符」只对 `IXxxBackend` 成立，不覆盖 `IXxxService`。

必须：

- 声明 `Descriptor` 属性，返回对应的 `XxxBackendDescriptor`。
- 声明初始化与关停入口，由实例自身持有生命周期。
- 只包含所有后端都必须实现的核心能力。

禁止：

- 携带具体技术名或具体类型（`Unity`、`Fmod`、`Wwise`、`YooAsset`、`File`、`Cloud`）。
- 携带可选能力方法。
- 携带选型、装配或注册逻辑。

可见性：`public`；插件需要派生。

### 4.2 具体实现 `<Tech>XxxBackend`

格式：技术名 + 模块名 + `Backend`；默认实现用 `DefaultXxxBackend`。例如 `UnityAudioBackend`、`FmodAudioBackend`、`FileStorageBackend`、`UGUIBackend`。

必须：实现对应契约；名字说出所用技术；关停后不残留可观察状态。

禁止：以 `Handler`、`Impl`、`Provider`、`HandlerBase` 作为类型后缀。

可见性：框架内置实现 `internal`；插件中实现按插件包约定，至少对派生方可见。

### 4.3 身份声明 `XxxBackendDescriptor`

格式：模块名 + `BackendDescriptor`，例如 `UGUIBackendDescriptor`、`FmodAudioDescriptor`。

必须包含四要素：

| 要素 | 约定 |
|---|---|
| 标识 | `Id`，稳定且在同一模块内唯一，用于装配与诊断 |
| 显示名 | `DisplayName`，供编辑器下拉展示 |
| 能力位 | `Capabilities`，供宿主协商与降级判断 |
| 工厂 | `Create()`，产出契约实例；不得返回 null |

禁止：持有运行实例、执行业务逻辑、持有服务依赖、缓存跨实例状态。

可见性：`public`；settings 序列化与扫描器读取。

### 4.4 可选能力 `IXxxCapability`

格式：`I` + 模块名 + 能力名 + `Capability`，例如 `ISaveCloudSyncCapability`、`IAudioBankControlCapability`。

必须：单一职责；在文档中写明「缺失时的降级语义」；可被 `is` 探测。

禁止：被主契约继承；把多项能力打包进一个接口；用主契约的 `NotSupportedException` 代替能力探测。

### 4.5 内部算法 `XxxStrategy`

格式：策略内容 + `Strategy`，例如 `CompressionStrategy`、`KeyDerivationStrategy`、`AssetEncryptionStrategy`。

必须：封装一条可替换算法；由描述符或后端内部配置选择；不依赖外部服务实例。

禁止：作为用户可见的后端下拉项；持有生命周期；与契约同级暴露给消费方。

### 4.6 外部 SDK 适配 `IXxxBridge`

格式：`I` + SDK 名 + `Bridge`；桩实现 `XxxBridgeStub`，真实现 `XxxBridgeNative`，例如 `IFmodBridge`、`FmodBridgeNative`。

必须：只做第三方 API 与内部契约之间的翻译；真实现由 `*_INSTALLED` 宏门控；无框架生命周期。

禁止：出现在框架主程序集的实现代码中（接口定义除外）；承载业务规则。

### 4.7 配置槽与生成成员（`m_<Xxx>Backend` / `*Backend`）

`XxxServiceSettings` 中 `[SerializeReference]` 持有的后端实例槽，以及 `[ProviderHandlerHost]` 宿主由源生成器发射的取用成员，**一律使用 `Backend` 词**，不得使用 `Handler`：

| 元素 | 约定 | 例 |
|---|---|---|
| 配置槽字段（`[SerializeReference] private`） | `m_<Xxx>Backend`（`<Xxx>` = 契约去 `I`，或模块名） | `m_AudioBackend`、`m_SaveBackend`、`m_ConfigTableBackend` |
| 配置槽只读出口（`static` 属性） | 与槽同义的 `Backend` 词 | `AudioBackend`、`SaveBackend` |
| 工具族槽（`GameAppSettings`） | `m_<工具>Backend` | `m_LogBackend`、`m_JsonBackend`、`m_TweenBackend` |
| 后端清单（数组槽） | `m_EnabledBackends` / `EnabledBackends` | `UIServiceSettings` |
| 生成取用属性 | `Backend`（服务契约只读；类契约可读写） | `LogUtility.Backend`、`GameTime.Backend` |
| 生成默认工厂 | `CreateDefaultBackend()` | 由 `[ProviderHandlerHost(typeof(T), typeof(DefaultT))]` 第二参数驱动 |
| 约定 settings 来源方法（手写） | `GetBackendFromSettings()` | 各 `XxxService` / 工具宿主私有方法 |
| 生成写路径守卫 | `RequireBackend()` | 缓存落空走懒装配，世界未就绪 fail-fast |
| 生成只读窥视 / 测试换入 | `Internal_PeekBackend()` / `Internal_UseBackend(next)` | 测试与编辑器工具接缝 |
| 生成预热 / 失效钩子 | `WarmBackend()` / `InvalidateBackend(backend)` | 组合根预热、注销定点失效 |
| 类契约静态槽 | `s_Backend` | 工具族宿主 |

禁止：配置槽或生成成员以 `Handler` 命名（`m_XxxServiceHandler`、`Handler` 取用属性、`s_Handler`、`RequireHandler`、`WarmHandler`、`InvalidateHandler`、`CreateDefaultHandler`、`GetHandlerFromSettings` 均为 Phase 1/2 已移除的旧词，不得重新引入）。

例外：`[ProviderHandlerHost]` 特性名、`HandlerBase` / `FrameworkHandler` 基类名保留（已由 `[MovedFrom]` 与生成器/分析器常量固定）；`*Handle` 与 `*Handler` 不得在相邻概念上混用（见 4.8）。

### 4.8 句柄 `XxxHandle`

格式：`XxxHandle`（`readonly struct`，身份令牌：`Index`/`Generation` 或 `Id`/`Generation` + `Invalid` + `IsValid`），例如 `AudioHandle`、`TimerHandle`、`SceneHandle`、`UIWindowHandle`、`AssetLeaseHandle`、`SubscriptionHandle`、`MemoryPoolHandle`。

必须：值类型、不可变、可比较、带失效判据；与 `Handler` 拼写明确区分。

禁止：抽象类 / 适配器 / 可变对象以 `Handle` 结尾（`AssetSceneHandle` 这类一次加载操作的抽象适配器应为 `AssetSceneOperation`）；同名嵌套类型与公共句柄重名（`MemoryPoolRegistry.MemoryPoolHandle` 应为 `MemoryPoolSlot`）。

## 5. 场景映射

| 功能 | 新命名 |
|---|---|
| UI 多后端并存 | `IUIBackend` + `UIBackendDescriptor` + `UGUIBackend` / `UITKBackend` |
| UI 工厂 | `UIBackendDescriptor.Create()` 单点承担，不另设工厂类型 |
| Audio 内置与插件 | `IAudioBackend` + `UnityAudioBackend` / `FmodAudioBackend` + `IFmodBridge` |
| Save 四层 | `ISaveBackend` + `FileStorageBackend` / `CloudStorageBackend` + `CompressionStrategy` / `KeyDerivationStrategy` + `ISaveCloudSyncCapability` |
| Asset | `IAssetBackend` + `YooAssetBackend` + `AssetEncryptionStrategy` |
| Input | `IInputBackend` + `UnityInputSystemBackend` / `UnityInputManagerBackend` / `UIMobileInputBackend` |
| 工具层 | `ILogSink`、`IJsonSerializer`、`IStringPolicy`、`IGameTimeSource`、`IGameVersionBackend`、`ITweenEngine` |

## 6. 约束条件

### 6.1 `Handler` 的保留边界

仅当类型确实「接收一个请求或事件并产出结果、且允许多个串联」时才可使用 `Handler`。典型如事件分发处理器、按键处理器。禁止用它表示可替换的能力实现。

### 6.2 后缀唯一性

同一模块内不得同时存在表示同类能力的 `XxxHandler` 与 `XxxBackend`。存量类型在迁移完成前登记进豁免清单，清单只减不增。

### 6.3 消费方依赖方向

服务门面只依赖 `IXxxBackend`。门面不得强转到具体后端类型；需要额外能力时走 `is IXxxCapability` 协商，并在缺失时按该能力文档约定的降级语义处理。

### 6.4 生命周期归属

实例自身持有 `Initialize` / `Shutdown`；描述符只负责声明与创建。不得再设独立的「宿主层」类型来代理生命周期。

### 6.5 可见性

契约与描述符 `public`；内置实现 `internal`；插件实现按插件包约定放行。签名携带 internal 类型的成员必须显式接口实现转发，避免编译器可见性错误与公共面外扩。

### 6.6 兼容与迁移

类型全名变化会影响按全名反射的判据与 `[SerializeReference]` 资产。迁移需按推进方案分阶段进行，破坏性变更在 `CHANGELOG.md` 记录迁移口径。

## 7. 验收标准

### 7.1 机器可判定（进入 CI 门禁）

| 编号 | 判定项 |
|---|---|
| A1 | `Runtime/**` 与插件包中新增的可替换实现，类型名以 `Backend` 结尾 |
| A2 | 新增类型中不得出现 `XxxServiceHandler`、`DefaultXxxHandler` 形式（存量豁免清单冻结） |
| A3 | 每个 `IXxxBackend` 至少有一个对应的 `XxxBackendDescriptor` |
| A4 | 描述符实现四要素契约，`Create()` 返回非 null 的契约实例 |
| A5 | 主契约名与成员名不含具体技术词（`Unity`、`Fmod`、`Wwise`、`YooAsset`、`File`、`Cloud`） |
| A6 | 能力接口以 `Capability` 结尾，且不被主契约继承 |
| A7 | 策略类以 `Strategy` 结尾，且不出现在 `[ProviderDropdown]` 候选中 |
| A8 | Bridge 接口以 `Bridge` 结尾，`Native` 实现由编译宏门控 |
| A9 | settings 的选型槽持有契约或描述符，不持有具体实现类 |
| A10 | 保留 `Handler` 后缀的类型在豁免清单中登记了用途 |
| A11 | settings 的 `[SerializeReference]` 字段名不得以 `Handler` 结尾（配置槽一律 `m_<Xxx>Backend`） |
| A12 | `Runtime/**` 中以 `Handle` 结尾的类型必须是 `struct`（句柄是值类型身份令牌） |
| A13 | `Runtime/**` 中 `public enum` 以 `E` 开头（白名单：嵌套在 Attribute 内的枚举、`Option`） |
| A14 | `Runtime/**` 中 `internal`/`private` 静态字段（非 `const`）以 `s_` 开头（白名单：`Instance` 单例、`t_` 线程静态） |
| A15 | `ProviderHandlerHostGenerator` 发射的成员名不得出现 `Handler`（生成成员一律 `Backend` 词） |
| A16 | 文件名与主类型名一致（`partial` 拆分文件 `Xxx.<职责>.cs` 除外） |

### 7.2 人工评审

- 名字是否说出功能，而非装配方式或历史来源。
- 技术名是否只出现在实现层。
- 每项可选能力是否有明确的缺失降级语义。
- 描述符是否保持纯声明，无运行实例与业务依赖。

### 7.3 验证方式

静态检查脚本 `.agent/skills/moirai-conventions/scripts/check_backend_naming.py`（在推进方案 P1 交付），配合编译、分析器、测试三重门。新增违规为 error，存量违规按豁免清单降为 warning。

## 8. 反模式

| 反例 | 问题 | 正例 |
|---|---|---|
| `UIBackendRegistration` 只有 Id / Descriptor / CreateFactory | 名为处理器，实为声明，不处理任何请求 | `UIBackendDescriptor` |
| `CompressionStrategy` | Provider 只说明「提供实例」，未说明换的是算法 | `CompressionStrategy` |
| `PlayerPrefsSettingStore` | 名字未说出介质，无法区分实现 | `PlayerPrefsSettingSink` |
| `TweenEngine` 作为可替换引擎 | Handler 掩盖了「引擎」这一功能身份 | `ITweenEngine` / `PrimeTweenEngine` |
| 主契约里放 `LoadBank()`，Unity 后端返回 false | 可选能力污染主契约，插件实现被迫空实现 | `IAudioBankControlCapability` + `is` 探测 |

## 9. 术语表

| 术语 | 含义 |
|---|---|
| 后端 | 某能力背后可被整体替换的一套实现 |
| 描述符 | 后端的自描述注册项：身份、能力与创建方式 |
| 能力面 | 仅部分后端具备的附加契约，按探测取用 |
| 策略 | 后端内部可替换的一条算法 |
| 桥 | 第三方 SDK 到内部契约的翻译层 |
| 门面 | 消费方使用的稳定入口，转发到当前后端 |
