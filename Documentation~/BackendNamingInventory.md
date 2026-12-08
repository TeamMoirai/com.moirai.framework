# 可替换后端存量清单与角色映射

> P0 / T0.2 交付物。生成于 2026-12-08，数据来源为 `.agent/skills/moirai-conventions/scripts/inventory_backend_types.py`。
> 规范正文见 `.agent/skills/moirai-conventions/references/backend-naming.md`，推进路径见 `BackendNamingRollout.md`。
> 下表「建议角色」为启发式结果，**复核结论以第 4 节为准**。本文件由人工维护，重新生成表格时不要覆盖复核结论。

## 1. 盘点口径

- 范围：`Runtime/**` 下顶层 `public`/`internal` 类型声明，名字以 `Descriptor` / `Backend` / `Handler` / `Provider` / `Bridge` / `Strategy` / `Capability` / `Engine` 结尾。
- 去重：同名类型只计一项，partial 文件数记入文件列。
- 排除：`Source` / `Sink` / `Serializer` 等泛用词单独命中不入选；显式判定为非替换点的类型见第 5 节。
- 局限：脚本只读声明、不判断行为；「是否真的是可替换点」由人工复核决定。

## 2. 汇总

| 分类 | 数量 |
|---|---|
| 候选类型总数 | 87 |
| 已是目标角色（无需改名） | 20 |
| 需人工复核 | 67 |

复核后分为四组：后端宿主与实现改名、工具层功能改名、算法策略改名、保留或排除项。逐项结论见第 4 节。

## 3. 类型清单

| 类型 | 文件 | 可见性 | 种类 | 基类/接口线索 | 建议角色 | 需复核 |
|---|---|---|---|---|---|---|
| `DefaultLogHandler` | `Runtime/Foundation/Utilities/GameLog/Handler/DefaultLogHandler.cs` | internal | class | : LogHandler | DefaultLogSink | 是 |
| `LogHandler` | `Runtime/Foundation/Utilities/GameLog/LogHandler.cs` | public | class | : FrameworkHandler | ILogSink | 是 |
| `GameTimeHandler` | `Runtime/Foundation/Utilities/GameTime/GameTimeHandler.cs` | public | class | : FrameworkHandler | IGameTimeSource | 是 |
| `DefaultGameTimeHandler` | `Runtime/Foundation/Utilities/GameTime/Handler/DefaultGameTimeHandler.cs` | internal | class | : GameTimeHandler | DefaultGameTimeSource | 是 |
| `DefaultVersionHandler` | `Runtime/Foundation/Utilities/GameVersion/Handler/DefaultVersionHandler.cs` | internal | class | : VersionHandler | DefaultGameVersionProvider | 是 |
| `VersionHandler` | `Runtime/Foundation/Utilities/GameVersion/VersionHandler.cs` | public | class | : FrameworkHandler | IGameVersionProvider | 是 |
| `DefaultJsonHandler` | `Runtime/Foundation/Utilities/Json/Handler/DefaultJsonHandler.cs` | internal | class | : JsonHandler, IBufferJsonHandler | DefaultJsonSerializer | 是 |
| `IBufferJsonHandler` | `Runtime/Foundation/Utilities/Json/JsonHandler.cs` | public | interface |  | IJsonBufferCapability（能力面） | 是 |
| `JsonHandler` | `Runtime/Foundation/Utilities/Json/JsonHandler.cs` | public | class | : FrameworkHandler | IJsonSerializer | 是 |
| `UnityObjectHandler` | `Runtime/Foundation/Utilities/Object/Handler/UnityObjectHandler.cs` | internal | class | : ObjectHandler | UnityObjectPolicy | 是 |
| `ObjectHandler` | `Runtime/Foundation/Utilities/Object/ObjectHandler.cs` | public | class | : FrameworkHandler | IObjectPolicy | 是 |
| `DefaultStringHandler` | `Runtime/Foundation/Utilities/String/Handler/DefaultStringHandler.cs` | internal | class | : StringHandler | DefaultStringPolicy | 是 |
| `StringHandler` | `Runtime/Foundation/Utilities/String/StringHandler.cs` | public | class | : FrameworkHandler | IStringPolicy | 是 |
| `DefaultTweenHandler` | `Runtime/Foundation/Utilities/Tween/Handler/DefaultTweenHandler.TweenState.cs（另 2 个 partial 文件）` | internal | class |  | DefaultTweenEngine | 是 |
| `TweenHandler` | `Runtime/Foundation/Utilities/Tween/TweenHandler.BezierPath.cs（另 2 个 partial 文件）` | public | class |  | ITweenEngine | 是 |
| `FrameworkHandler` | `Runtime/Kernel/FrameworkSettings/FrameworkHandler.cs` | public | class | : HandlerBase | 保留 Handler（基类或回调契约） | 是 |
| `IFixedUpdateHandler` | `Runtime/Kernel/GameApp/PlayerLoop/PlayerLoopHandlers.cs` | public | interface |  | 保留 Handler（基类或回调契约） | 是 |
| `ILateUpdateHandler` | `Runtime/Kernel/GameApp/PlayerLoop/PlayerLoopHandlers.cs` | public | interface |  | 保留 Handler（基类或回调契约） | 是 |
| `IUpdateHandler` | `Runtime/Kernel/GameApp/PlayerLoop/PlayerLoopHandlers.cs` | public | interface |  | 保留 Handler（基类或回调契约） | 是 |
| `GameSettingHandler` | `Runtime/Kernel/GameSettings/GameSettingHandler.cs` | public | class | : FrameworkHandler | IGameSettingStore（基类，复核后定名） | 是 |
| `PersistentSettingHandler` | `Runtime/Kernel/GameSettings/Handler/PersistentSettingHandler.Serializer.cs（另 2 个 partial 文件）` | internal | class |  | TechXxxBackend（具体实现，需复核） | 是 |
| `PlayerPrefsSettingHandler` | `Runtime/Kernel/GameSettings/Handler/PlayerPrefsSettingHandler.cs` | internal | class | : GameSettingHandler | TechXxxBackend（具体实现，需复核） | 是 |
| `AssetRecordHostHandler` | `Runtime/Services/Asset/AssetRecordHostHandler.cs` | public | class | : AssetServiceHandler, IAssetRecordHost | TechXxxBackend（具体实现，需复核） | 是 |
| `AssetServiceHandler` | `Runtime/Services/Asset/AssetServiceHandler.cs` | public | class | : ServiceBase, IServiceTickable, IAssetService, IAssetLeaseSource, IAssetServiceBackend | IXxxBackend（宿主形态，需复核） | 是 |
| `FileOffsetEncryptorHandler` | `Runtime/Services/Asset/Handler/YooAsset/YooAssetEncryptorHandler.FileOffset.cs` | internal | class | : YooAssetEncryptorHandler | TechXxxBackend（具体实现，需复核） | 是 |
| `FileStreamEncryptorHandler` | `Runtime/Services/Asset/Handler/YooAsset/YooAssetEncryptorHandler.FileStream.cs` | internal | class | : YooAssetEncryptorHandler | TechXxxBackend（具体实现，需复核） | 是 |
| `YooAssetEncryptorHandler` | `Runtime/Services/Asset/Handler/YooAsset/YooAssetEncryptorHandler.cs` | public | class |  | TechXxxBackend（具体实现，需复核） | 是 |
| `YooAssetHandler` | `Runtime/Services/Asset/Handler/YooAsset/YooAssetHandler.cs` | internal | class | : AssetRecordHostHandler | TechXxxBackend（具体实现，需复核） | 是 |
| `IAssetServiceBackend` | `Runtime/Services/Asset/IAssetServiceBackend.cs` | internal | interface |  | IXxxBackend（主契约） | 否 |
| `IAudioMiddlewareBridge` | `Runtime/Services/Audio/Handler/Middleware/IAudioMiddlewareBridge.cs` | public | interface |  | IXxxBridge（SDK 适配） | 否 |
| `MiddlewareAudioHandler` | `Runtime/Services/Audio/Handler/Middleware/MiddlewareAudioHandler.cs` | public | class | : ServiceBase, IServiceTickable, IAudioService | TechXxxBackend（具体实现，需复核） | 是 |
| `UnityAudioHandler` | `Runtime/Services/Audio/Handler/UnityAudioHandler.cs` | internal | class | : ServiceBase, IServiceTickable, IAudioService, IAudioFadeTarget | TechXxxBackend（具体实现，需复核） | 是 |
| `DefaultConfigTableHandler` | `Runtime/Services/ConfigTable/Handler/DefaultConfigTableHandler.cs` | internal | class | : ServiceBase, IConfigTableService | DefaultXxxBackend（默认实现） | 是 |
| `DefaultDebuggerHandler` | `Runtime/Services/Debugger/Handler/DefaultDebuggerHandler.cs` | internal | class | : ServiceBase, IServiceTickable, IDebuggerService | DefaultXxxBackend（默认实现） | 是 |
| `UIMobileInputHandler` | `Runtime/Services/Input/Handler/UIMobileInputHandler.cs` | internal | class | : ServiceBase, IInputService | TechXxxBackend（具体实现，需复核） | 是 |
| `UnityInputManagerHandler` | `Runtime/Services/Input/Handler/UnityInputManagerHandler.cs` | internal | class | : ServiceBase, IInputService | TechXxxBackend（具体实现，需复核） | 是 |
| `UnityInputSystemHandler` | `Runtime/Services/Input/Handler/UnityInputSystemHandler.cs` | internal | class | : ServiceBase, IInputService | TechXxxBackend（具体实现，需复核） | 是 |
| `ConfigTableLocalizationHandler` | `Runtime/Services/Localization/Handler/ConfigTableLocalizationHandler.cs` | internal | class | : LocalizationServiceHandler | TechXxxBackend（具体实现，需复核） | 是 |
| `LocalizationServiceHandler` | `Runtime/Services/Localization/LocalizationServiceHandler.cs` | public | class | : ServiceBase, ILocalizationService, IAsyncShutdownService | IXxxBackend（宿主形态，需复核） | 是 |
| `DefaultObjectPoolHandler` | `Runtime/Services/ObjectPool/DefaultObjectPoolHandler.cs` | internal | class | : ServiceBase, IServiceTickable, IObjectPoolService, IObjectPoolInternals | DefaultXxxBackend（默认实现） | 是 |
| `DefaultProcedureHandler` | `Runtime/Services/Procedure/Handler/DefaultProcedureHandler.cs` | internal | class | : ServiceBase, IServiceTickable, IProcedureService | DefaultXxxBackend（默认实现） | 是 |
| `AESEncryptedSaveHandler` | `Runtime/Services/Save/Handler/AESEncryptedSaveHandler.cs` | internal | class | : SaveServiceHandler | TechXxxBackend（具体实现，需复核） | 是 |
| `PlainSaveHandler` | `Runtime/Services/Save/Handler/PlainSaveHandler.cs` | internal | class | : SaveServiceHandler | TechXxxBackend（具体实现，需复核） | 是 |
| `ISaveBackendCloudSyncCapability` | `Runtime/Services/Save/ISaveServiceBackend.cs` | internal | interface |  | IXxxCapability（可选能力） | 否 |
| `ISaveBackendEntityRestoreCapability` | `Runtime/Services/Save/ISaveServiceBackend.cs` | internal | interface |  | IXxxCapability（可选能力） | 否 |
| `ISaveBackendScreenshotCapability` | `Runtime/Services/Save/ISaveServiceBackend.cs` | internal | interface |  | IXxxCapability（可选能力） | 否 |
| `ISaveBackendSyncBlockWriteCapability` | `Runtime/Services/Save/ISaveServiceBackend.cs` | internal | interface |  | IXxxCapability（可选能力） | 否 |
| `ISaveServiceBackend` | `Runtime/Services/Save/ISaveServiceBackend.cs` | internal | interface |  | IXxxBackend（主契约） | 否 |
| `CloudSaveStorageBackend` | `Runtime/Services/Save/Internal/Cloud/CloudSaveStorageBackend.cs` | public | class | : SaveStorageBackend | TechXxxBackend（具体实现） | 否 |
| `GZipCompressionProvider` | `Runtime/Services/Save/Internal/Compression/GZipCompressionProvider.cs` | public | class | : SaveCompressionProvider | XxxStrategy（内部算法） | 是 |
| `ICompressionProvider` | `Runtime/Services/Save/Internal/Compression/ICompressionProvider.cs` | public | interface |  | XxxStrategy（内部算法） | 是 |
| `SaveCompressionProvider` | `Runtime/Services/Save/Internal/Compression/SaveCompressionProvider.cs` | public | class | : ICompressionProvider | XxxStrategy（内部算法） | 是 |
| `SaveBlockDescriptor` | `Runtime/Services/Save/Internal/Container/SaveBlockDescriptor.cs` | internal | class | <T> | 非后端描述符（排除） | 是 |
| `HKDFPerUserSaveKeyProvider` | `Runtime/Services/Save/Internal/Encryption/HKDFPerUserSaveKeyProvider.cs` | public | class | : SaveKeyProvider | XxxStrategy（内部算法） | 是 |
| `ISaveKeyProvider` | `Runtime/Services/Save/Internal/Encryption/ISaveKeyProvider.cs` | public | interface |  | XxxStrategy（内部算法） | 是 |
| `PassphraseSaveKeyProvider` | `Runtime/Services/Save/Internal/Encryption/PassphraseSaveKeyProvider.cs` | public | class | : SaveKeyProvider | XxxStrategy（内部算法） | 是 |
| `SaveKeyProvider` | `Runtime/Services/Save/Internal/Encryption/SaveKeyProvider.cs` | public | class | : ISaveKeyProvider | XxxStrategy（内部算法） | 是 |
| `StaticSaveKeyProvider` | `Runtime/Services/Save/Internal/Encryption/StaticSaveKeyProvider.cs` | public | class | : SaveKeyProvider | XxxStrategy（内部算法） | 是 |
| `FileSaveStorageBackend` | `Runtime/Services/Save/Internal/Storage/FileSaveStorageBackend.cs` | public | class | : SaveStorageBackend | TechXxxBackend（具体实现） | 否 |
| `SaveStorageBackend` | `Runtime/Services/Save/Internal/Storage/SaveStorageBackend.cs` | public | class | : ISaveStorage, ISaveIdempotentBackend | TechXxxBackend（具体实现） | 否 |
| `ISaveIdempotentBackend` | `Runtime/Services/Save/Models/ISaveIdempotentBackend.cs` | public | interface |  | IXxxCapability（能力标记，复核） | 是 |
| `SaveServiceHandler` | `Runtime/Services/Save/SaveServiceHandler.Archive.cs（另 10 个 partial 文件）` | public | class |  | IXxxBackend（宿主形态，需复核） | 是 |
| `DefaultSceneHandler` | `Runtime/Services/Scene/Handler/DefaultSceneHandler.cs` | internal | class | : ServiceBase, ISceneService | DefaultXxxBackend（默认实现） | 是 |
| `DefaultTimerHandler` | `Runtime/Services/Timer/Handler/DefaultTimerHandler.cs` | internal | class | : ServiceBase, IServiceTickable, IServiceFixedTickable, IServiceLateTickable, ITimerService | DefaultXxxBackend（默认实现） | 是 |
| `FrameTimerEngine` | `Runtime/Services/Timer/Internal/TimerEngine/FrameTimerEngine.cs` | internal | class | : ITimerEngine | ITimerEngine 家族（按功能定名，复核） | 是 |
| `ITimerEngine` | `Runtime/Services/Timer/Internal/TimerEngine/TimerEngineContract.cs` | internal | interface |  | ITimerEngine 家族（按功能定名，复核） | 是 |
| `WheelTimerEngine` | `Runtime/Services/Timer/Internal/TimerEngine/WheelTimerEngine.cs` | internal | class | : ITimerEngine | ITimerEngine 家族（按功能定名，复核） | 是 |
| `ILocalizationProvider` | `Runtime/Services/UI/Binding/Converters/ILocalizationProvider.cs` | public | interface |  | 待复核（可能非替换点） | 是 |
| `EUIBackendCapability` | `Runtime/Services/UI/Contracts/EUIBackendCapability.cs` | public | enum | : uint | 能力位枚举（已合规，非接口） | 是 |
| `IUIBackendDescriptor` | `Runtime/Services/UI/Contracts/IUIBackendDescriptor.cs` | public | interface |  | XxxBackendDescriptor（声明） | 否 |
| `UIBackendDescriptor` | `Runtime/Services/UI/Contracts/UIBackendDescriptor.cs` | public | class | : IUIBackendDescriptor | XxxBackendDescriptor（声明） | 否 |
| `IUIListReorderHandler` | `Runtime/Services/UI/Contracts/UIListReorder.cs` | public | interface |  | 保留 Handler（基类或回调契约） | 是 |
| `UIWindowDescriptor` | `Runtime/Services/UI/Contracts/UIWindowDescriptor.cs` | public | struct |  | 非后端描述符（排除） | 是 |
| `IUIBackend` | `Runtime/Services/UI/Core/IUIBackend.cs` | public | interface |  | IXxxBackend（主契约） | 否 |
| `IUITransitionProvider` | `Runtime/Services/UI/Core/IUITransition.cs` | public | interface |  | 待复核（可能非替换点） | 是 |
| `IUIHostProvider` | `Runtime/Services/UI/Core/IUIViewQueries.cs` | public | interface |  | 待复核（可能非替换点） | 是 |
| `DefaultUIHandler` | `Runtime/Services/UI/DefaultUIHandler.cs` | public | class | : ServiceBase, IUIService, IServiceTickable, IAsyncShutdownService | DefaultXxxBackend（默认实现） | 是 |
| `UISceneEventBridge` | `Runtime/Services/UI/Support/UISceneEventBridge.cs` | internal | class |  | IXxxBridge（SDK 适配） | 否 |
| `UGUIBackend` | `Runtime/Services/UI/UGUI/UGUIBackend.cs` | public | class | : IUIBackend, IUILayerAware, IUIViewCamera, IUIHostProvider | TechXxxBackend（具体实现） | 否 |
| `UGUIBackendDescriptor` | `Runtime/Services/UI/UGUI/UGUIBackendDescriptor.cs` | public | class | : UIBackendDescriptor | XxxBackendDescriptor（声明） | 否 |
| `UGUIBackendHandler` | `Runtime/Services/UI/UIBackendHandler.cs` | public | class | : UIBackendHandler | XxxBackendDescriptor（纯声明，历史名） | 是 |
| `UIBackendHandler` | `Runtime/Services/UI/UIBackendHandler.cs` | public | class |  | XxxBackendDescriptor（纯声明，历史名） | 是 |
| `UIFakeBackend` | `Runtime/Services/UI/UIFakeBackend.cs` | public | class | : IUIBackend | TechXxxBackend（具体实现） | 否 |
| `UIFakeBackendDescriptor` | `Runtime/Services/UI/UIFakeBackendDescriptor.cs` | public | class | : UIBackendDescriptor | XxxBackendDescriptor（声明） | 否 |
| `UITKBackend` | `Runtime/Services/UI/UITK/UITKBackend.cs` | public | class | : IUIBackend, IUILayerAware, IUIHostProvider | TechXxxBackend（具体实现） | 否 |
| `UITKBackendDescriptor` | `Runtime/Services/UI/UITK/UITKBackendDescriptor.cs` | public | class | : UIBackendDescriptor | XxxBackendDescriptor（声明） | 否 |
| `UITKBackendHandler` | `Runtime/Services/UI/UITK/UITKBackendHandler.cs` | public | class | : UIBackendHandler | XxxBackendDescriptor（纯声明，历史名） | 是 |

合计：87 项（需人工复核 67 项）。

## 4. 人工复核结论（草案，待规范 Owner 签字）

### 4.1 UI

- `UIBackendHandler` / `UGUIBackendHandler` / `UITKBackendHandler`：纯声明类（Id / Descriptor / CreateFactory），与已有的 `UIBackendDescriptor` / `UGUIBackendDescriptor` / `UITKBackendDescriptor` 职责重复 → 合并进 Descriptor，删除 Handler 三支。
- `IUIBackend` / `UGUIBackend` / `UITKBackend` / `UIFakeBackend` 及四支 Descriptor：已合规，不改名。
- `EUIBackendCapability`：能力位枚举，已合规。
- `IUIListReorderHandler`：列表重排请求处理，保留 Handler（豁免）。
- `UISceneEventBridge`：UI 场景事件转发，非 SDK 适配 → 排除。
- `ILocalizationProvider` / `IUITransitionProvider` / `IUIHostProvider`：能力提供者，非可替换后端 → 排除。

### 4.2 Audio

- `UnityAudioHandler` → `UnityAudioBackend`；`MiddlewareAudioHandler` → `MiddlewareAudioBackend`，插件 FMOD / Wwise 派生同步。
- `IAudioMiddlewareBridge` 已合规；插件侧 `XxxBridgeStub` / `XxxBridgeNative` 按规范补齐。

### 4.3 Save

- `SaveServiceHandler` → `SaveBackend`（含 10 个 partial 文件同步改名）。
- `PlainSaveHandler` → `PlainSaveBackend`；`AESEncryptedSaveHandler` → `AESEncryptedSaveBackend`。
- `ISaveServiceBackend` → `ISaveBackend`；四个 `ISaveBackend*Capability` 已合规。
- `SaveStorageBackend` / `FileSaveStorageBackend` / `CloudSaveStorageBackend`：已合规。
- `ICompressionProvider` / `SaveCompressionProvider` / `GZipCompressionProvider` → `ICompressionStrategy` / `CompressionStrategy` / `GZipCompressionStrategy`。
- `ISaveKeyProvider` / `SaveKeyProvider` / `StaticSaveKeyProvider` / `PassphraseSaveKeyProvider` / `HKDFPerUserSaveKeyProvider` → `IKeyDerivationStrategy` 及其实现。
- `ISaveIdempotentBackend`：幂等能力标记 → 归为能力面（定名 `ISaveIdempotentCapability`）。
- `SaveBlockDescriptor`：数据块描述符，非后端声明 → 排除。

### 4.4 Asset / Input / 其余服务

- `AssetServiceHandler` → `AssetBackend`；`AssetRecordHostHandler` 作为共用基类重命名为 `AssetBackendBase`（待复核）。
- `YooAssetHandler` → `YooAssetBackend`；`YooAssetEncryptorHandler` → `AssetEncryptionStrategy`，两支实现改为 `FileStreamEncryptionStrategy` / `FileOffsetEncryptionStrategy`。
- `UnityInputSystemHandler` / `UnityInputManagerHandler` / `UIMobileInputHandler` → 对应的 `*InputBackend`。
- `ConfigTableLocalizationHandler` → `ConfigTableLocalizationBackend`；`LocalizationServiceHandler` → `LocalizationBackend`。
- 各 `DefaultXxxHandler` → `DefaultXxxBackend`：ConfigTable、Debugger、ObjectPool、Procedure、Scene、Timer、UI 共 7 支。

### 4.5 工具层（Foundation / Utilities）

按功能身份定名，不使用 `Backend` 后缀：

| 现状 | 目标 |
|---|---|
| `LogHandler` / `DefaultLogHandler` | `ILogSink` / `DefaultLogSink` |
| `JsonHandler` / `DefaultJsonHandler` | `IJsonSerializer` / `DefaultJsonSerializer` |
| `IBufferJsonHandler` | `IJsonBufferCapability` |
| `StringHandler` / `DefaultStringHandler` | `IStringPolicy` / `DefaultStringPolicy` |
| `ObjectHandler` / `UnityObjectHandler` | `IObjectPolicy` / `UnityObjectPolicy` |
| `GameTimeHandler` / `DefaultGameTimeHandler` | `IGameTimeSource` / `DefaultGameTimeSource` |
| `VersionHandler` / `DefaultVersionHandler` | `IGameVersionProvider` / `DefaultGameVersionProvider` |
| `TweenHandler` / `DefaultTweenHandler` | `ITweenEngine` / `DefaultTweenEngine` |
| `GameSettingHandler` | `IGameSettingStore` 家族（基类，待复核） |
| `PersistentSettingHandler` / `PlayerPrefsSettingHandler` | `PersistentSettingStore` / `PlayerPrefsSettingStore` |

### 4.6 Timer 内部引擎

`ITimerEngine` / `FrameTimerEngine` / `WheelTimerEngine` 名字已说出功能，保留 `Engine` 后缀并登记豁免；若按规范 4.5 归为策略，则改为 `ITimerStrategy` / `FrameTimerStrategy` / `WheelTimerStrategy`。由规范 Owner 在 P0 裁定。

## 5. 豁免清单草案（T0.3）

| 类型 | 保留理由 | 依据 |
|---|---|---|
| `HandlerBase` / `FrameworkHandler` | 共用基类，不是替换点 | 规范 6.1 |
| `IUpdateHandler` / `IFixedUpdateHandler` / `ILateUpdateHandler` | PlayerLoop 阶段回调契约，逐个调用 | 规范 6.1 |
| `IUIListReorderHandler` | 列表重排请求处理，可多个串联 | 规范 6.1 |
| `ITimerEngine` 家族 | 名字已表达功能身份，非关系词（待裁定） | 规范 P1 |
| `EUIBackendCapability` | 能力位枚举，非接口 | 规范 4.4 |
| `SaveBlockDescriptor` / `UIWindowDescriptor` | 数据描述符，非后端声明 | 规范 2.2 |
| `ILocalizationProvider` / `IUITransitionProvider` / `IUIHostProvider` | 能力提供者，非可替换后端 | 规范 2.2 |
| `UISceneEventBridge` | 事件转发，非 SDK 适配 | 规范 4.6 |

清单只减不增；新增豁免需规范 Owner 单独批准并记入 `CHANGELOG.md`。

## 6. P0 裁定记录（2026-12-08）

用户授权「按文档推进直至完成落地」，以下裁定由推进执行器作出，用户保留最终复核权：

1. 规范签字：第 4 节复核结论与第 5 节豁免清单**已冻结**，作为 P1–P4 执行基线。
2. Timer 引擎家族：**保留 `Engine` 后缀**，登记豁免。理由：名字已表达功能身份（帧计时 / 时间轮），符合规范 P1；改 `Strategy` 不增加信息量。
3. GameSetting 家族：`GameSettingHandler` → `GameSettingStore`（基类契约），`PersistentSettingHandler` → `PersistentSettingStore`，`PlayerPrefsSettingHandler` → `PlayerPrefsSettingStore`。
   - **执行期修正（P3）**：P0 草案曾定 `IGameSettingStore`，但该类是 `[Serializable]` 抽象基类（非接口）且经 `[SerializeReference]` 持有，`I` 前缀在 C# 中约定为接口，违反规范 P1「名字表达是什么」；按工具层同类处理（`LogSink` / `GameTimeSource` 等抽象基类不加 `I`），最终定名 `GameSettingStore`。
4. 责任人：按推进文档角色矩阵执行，用户为最终验收人；P0 出口达成，进入 P1。

### 6.1 落地技术依赖（实测）

- `SourceGenerators/Source~/ProviderHandlerHost/ProviderHandlerHostAnalyzer.cs` 的 MA1005 以 `EndsWith("Handler")` / `EndsWith("Settings")` 判断门面内具体类型引用；实现类改名后必须同步扩展该白名单，否则批量误报。
- `ProviderHandlerContract.cs` 硬编码 `Moirai.Atropos.FrameworkHandler` 全名作为工具处理器生命周期基座；该类属豁免清单，不改名。
- 生成器发出的成员名 `Handler` / `CreateDefaultHandler` / `GetHandlerFromSettings` / `Internal_UseHandler` 属装配机制词汇，不在本次改名范围（规范 6.1）。
