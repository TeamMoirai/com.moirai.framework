# Changelog

格式遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，版本号遵循 [SemVer](https://semver.org/lang/zh-CN/)。

本文件只留 `[Unreleased]` 一段，按**后覆盖**维护：只记尚未发行的净结果，发版时该段切出定名到 [GitHub Releases](https://github.com/TeamMoirai/com.moirai.framework/releases) 后整份重置为空白模板，不在文件内累积已发布历史（否则无限膨胀到无法维护）。被后续变更推翻的中间态不留条目——同一件事被推翻时改掉或删掉原条目。排版：段首可写一段摘要（第一个 `###` 之前，发版时进 Release notes 的 `>` 引言之后、也是 release commit 的 body）；`###` 是变更类型，段内 `####` 按模块分组，一条只说一个事实、写成一行不折行，发版时整段进 `<details>` 详细日志。面向外部读者压缩精简，只写净结果与迁移口径，诊断与来龙去脉不进本文件。标记 ⚠ 的是破坏性变更，发版时必须递增主版本号。

## [Unreleased]

### Added

#### Service Access

- ⚠ 新增用户面服务入口 `GameApp` 属性（`Timer` / `Audio` / `Asset` / `UI` / `Scene` / `ObjectPool` / `Procedure` / `Localization` / `Input` / `Save` / `ConfigTable` / `Debugger`）与 `Get<T>` / `TryGet<T>` / `IsAvailable<T>`：直接返回契约接口，缓存按容器绑定版本失效，未就绪抛 `InvalidOperationException`，不做懒装配与逐方法降级；`Asset` 例外为编辑器非播放态返回只读直读兜底实例，供预览与编辑器工具共用同一 API。
- ⚠ 移除服务静态门面的公开调用面与源生成契约转发、`WritePathAttribute`、`ServiceInternalAttribute`、`Internal_LiveHandler` 与 `GameServices.IsFacadeTeardownWindow`；`XxxService` 收敛为 internal 注册描述符（只保留 settings 解析、预热与测试接缝），框架内部服务互调改用 `Context.GetRequiredService<T>()` 字段缓存，用户面统一走 `GameApp.Xxx`。

#### Debugger

- 新增可选能力接口 `IServiceDebuggerPanels`（`RegisterDebuggerPanels` / `UnregisterDebuggerPanels`）：服务后端实现后由调试器按作用域自动登记与注销其调试面板，插件后端同样适用。

#### Asset

- 取用族（`TryLoadAsset*` / `TryGetLocationFromGuid` / `TryGetAssetPathFromGuid`）改为 `IAssetService` 实例扩展方法实现；编辑器预览与运行时统一经 `GameApp.Asset`。
- ⚠ `GameApp.Asset` 在编辑器非播放态无服务世界时返回只读直读兜底实例，取用族自动分流到 `AssetDatabase`，调用方无需判断播放态或写 `#if UNITY_EDITOR`；随包模板与编辑器工具统一经 `GameApp.Asset.XX`，不再依赖内部 `AssetService` 或友元程序集放行。
- 新增 `[ProviderExclude]`：`ProviderCatalogIndex.CompiledCandidates` 排除标注类型，编辑态直读兜底不再出现在 ProviderDropdown 可选后端清单。
- 新增编辑态资源直读安全入口：`TryLoadAssetByGuid<T>`（及按类型、按名子资产重载）、`TryLoadAssetByName<T>` / `TryLoadAssetByNameAsync<T>`、`TryGetAssetPathFromGuid`，调用方无需判断播放或初始化状态，编辑态统一经 GUID/路径直读 `AssetDatabase`。
- 新增编辑器资源地址索引（`Editor/Services/Asset/EditorAssetAddressIndex`）：按包从 YooAsset 收集器配置构建 location ↔ GUID 缓存，收集器设置变更、撤销重做与 `projectChanged` 时失效。

#### PackageManager

- 插件宿主目录新增带尾 `~` 的写法（`<id>~/`，与 `<id>/` 并存，清单文件名不变）：Unity 忽略这类目录，分支被整条检出成嵌入包时它们不参与编译；包管理器照常装卸，安装落点仍是 `Packages/<检出目录名>.<id>/`，不带 `~`。
- `<id>/` 与 `<id>~/` 同时在场按同 id 多目录判冲突；`可更新` 判定与反向同步落点跨目录改名兼容，纯改名不改内容不报可更新。

### Changed

#### Asset

- `TryLoadAsset` / `TryLoadAssetAsync` 编辑态改为优先直读 `AssetDatabase`（地址经编辑器地址索引换算 GUID，完整资产路径直通）；⚠ Play 中服务未初始化时返回 `false` / `null`，与真机行为一致，不再从 `AssetDatabase` 偷读。
- ⚠ `TryGetLocationFromGuid` 编辑器非播放态改为经收集器地址索引解析（可寻址包返回寻址地址、非可寻址包返回资产路径）；未收录的 GUID 返回 `false`，不再回退资产路径。
- `AssetReference` / `SpriteReference` / `LocalizerBase` 的编辑器预览加载统一委托 `GameApp.Asset`（`SpriteReference.LoadEditorSubSprite` 保留签名改为委托）。
- `IAssetService.PlayMode` 改为显式实例成员（`AssetBackend` 映射设置资产，不再由接口默认成员暗写全局设置）；`IsInitialized` 默认只依赖 `IAssetServiceBackend.IsInitialized`。

#### Debugger

- 服务调试面板改经 `IServiceDebuggerPanels` 能力接口发现：调试器初始化时扫描各作用域已激活服务，并经生命周期拦截器跟进运行期注册、注销与关停；计时器、对象池、流程、资源、音频、本地化、存档与 UI 后端移除 `IDebuggerService` 依赖，注册描述符移除调试器钩子。

#### Timer

- ⚠ `ITimerService` / `TimerHandleExtensions` / `TimerDebugInfo.TimerHandle` 的计时器句柄由 `ulong` 改为纯值结构体 `TimerHandle`（`Index` / `Generation` / 内部 `Lane`，`Invalid` 表无效）；双引擎删除 `ulong[] Handles` 与位打包布局、改以 `Versions[]` 为代次唯一真源，调用侧旧 `0UL` 判定迁移为 `TimerHandle.Invalid` / `IsValid`。

#### Scene / Procedure

- ⚠ `ISceneService` 的 `onMainSceneChanged` / `onSubSceneLoaded` / `onSubSceneUnloaded` 与 `IProcedureService` 的 `onProcedureChanged` 改为后端实例事件（抽象接口成员）：删除 `SceneService` / `ProcedureService` 静态事件与跨世界清空钩子；订阅跟随所属 `ServiceWorld`，世界关停只清理自身订阅、不同世界互不串扰。UI 服务经自身上下文解析场景服务并订阅实例事件。
- ⚠ 新增纯值 `SceneHandle`（`Id` / `Generation`，`Invalid` 表无效）与 `SceneHandleExtensions`（YooAsset 风格 `IsDone` / `Progress` / `Error` / `SceneName` / `SceneObject` / `UnSuspend` / `ActivateScene` / `UnloadAsync` / `Release` / `WaitAsync`，不提供 Cancel）；`ISceneService.BeginLoadScene` 同步发起即返回句柄以支撑挂起加载，新增句柄版 `ActivateScene` / `UnSuspend` / `UnloadAsync` / `Unload` / `TryGetSceneState`，`LoadSceneAsync` 返回 `UniTask<SceneHandle>`、`LoadScene` 回调改为 `Action<SceneHandle>`（失败回调 `Invalid`），既有 location 查询与事件保留。

#### Audio

- ⚠ `IAudioService` / `AudioServiceExtensions` / `AudioHandleExtensions` 与 `AudioHandleRegistry` 的声部句柄由 `ulong` 改为纯值结构体 `AudioHandle`（`Index` / `Generation`，`Invalid` 表无效，防 ABA 且与 `TimerHandle` 类型隔离）；`AudioFadeScheduler` 过渡表改以 `AudioFadeTarget`（`Voice` / `Master` / `Track` 判别式纯值键）索引，声部与总线过渡不再共用 `ulong` 打包键；调用侧旧 `0UL` 判定迁移为 `AudioHandle.Invalid` / `IsValid`。

#### Input

- 输入门控收拢为三个后端共享的 `InputBackend` 基座（改为 `public` 契约基座，外部后端可继承复用门控、焦点、会话复位与计数锁）与 `InputGate` 核心：应用焦点、会话重置与关停失效登记只在基座接线一次，注册描述符不再持有静态状态。
- 新增带所有权的计数锁 `InputService.AcquirePlayerLock()` / `AcquireUILock()`（返回 `IDisposable` 作用域），`PreventInputOnEnable` 改为持锁而非回写标志位（首场景早于组合根装配启用时于 `Start` 补取）；`LockPlayerController` / `PreventInteractionUI` 保留读有效值、写裸标志的口径；会话复位后旧计数锁句柄释放为空操作，不扣减新世代持有者的计数。
- ⚠ 重绑覆写的持久化改为 Input System 原生 JSON 整体存档（单键 `Setting.Input.BindingOverrides`，按绑定 id 还原），不再读取按动作拆分的旧键 `Setting.Input.Rebind.{Group/Name}`。
- ⚠ `InputRebindOptions.ExcludeMouse` 改为 `IncludeMouseAndTouch`（缺省 `false` 屏蔽，与结构体 `default` 一致）：删除原 `ExcludeMouse = true` 写法；需要鼠标触屏参与重绑匹配时显式置 `IncludeMouseAndTouch = true`。
- 重绑落点按设备选择（部件名 > `InputRebindOptions.TargetDevice` 显式设备 > 候选控件所属设备布局 > 首条普通绑定；同设备类别内精确布局名优先于继承关系命中）；`ERebindConflictPolicy` 追加 `Swap`，`InputRebindOptions` 追加 `TargetDevice` / `TimeoutSeconds` / `ConflictOnNestedControls`（父子控件缺省不判冲突），`InputBindingData` 追加 `BindingIndex`；复合部件重绑的期望控件类型按复合定义推导（2DVector 部件可绑轴/摇杆）。
- Input System 后端查询改为一次字典查找加槽内判断（动作所属上下文在解析时记入槽位），运行期替换动作资产改经 `ReloadActions()`（internal）显式接管。
- 按键提示系统在绑定覆写变化后重建动作索引，并经 `InputDevicePromptSystem.OnBindingsChanged` 通知已显示的提示刷新。

#### Localization

- `LocalizationBackend` 收敛为薄适配基座：只声明 `LoadLanguageCodes` / `LoadLanguageColumn` / `LoadLanguageColumnAsync` 三个数据源扩展点，装载、切换、重注入与广播由内置引擎承接；引擎是随会话复位的普通对象，不再寄生在 `[SerializeReference]` 实例里。
- 词条统一按列装载：常驻语言头与当前语言的一列，切换只装目标列，目标列取不到时拒绝切换并保持当前语言。
- ⚠ 自定义数据源的扩展点全部更换：`SelfReportedLanguageCodes` / `LoadLocalizedData` / `LoadLocalizedTextBatch` / `LoadLocalizedTextBatchAsync` / `SupportsPerLanguageLoad` / `LoadLanguageHeader` / `LoadLanguageColumn(Language)` 移除，派生类按「语言自报 + 按语言码取一列（`null` 表示未就绪）」重写。
- ⚠ `ILocalizationService` 契约收敛为当前语言读数、语言切换与文本查询：`ActivatePreviousLanguage` / `ActivateNextLanguage` / `LanguageCount` / `GetTextFromIdLanguage` / `GetDictionaryFromId` / `GetAllIds` / 四个泛型 `GetTextFromId` 重载 / `ExportedLanguageCodes` 移除；循环切换用 `LoadedLanguages` 加 `ChangeLanguage(int)` 自行实现，按其他语言读值改用编辑器预览 `LocalizationService.ResolvePreviewText`，语言候选取 `ExportedLanguages`。
- ⚠ 运行时覆盖层 `SetStringOverlay` / `ClearStringOverlay` / `ClearAllStringOverlays` / `StringOverlayLayerCount` 移除：热改文案改由数据源供数，下发后调 `ReloadTexts()`。
- ⚠ 缺译计数 `MissingKeyCount` / `MissingKeyEventCount` / `GetMissingKeys` / `ClearMissingKeys` 与调试面板「MISSING KEYS」区移除：缺译仍每 key 告警一次，巡检改看日志。
- ⚠ 句柄式订阅 `SubscribeLanguageChanged` 移除：改用静态事件 `LocalizationService.onLanguageChanged`，服务关闭时订阅表整体清空。
- 带参取文只保留 `GetTextFromId(id, params object[])` 一条路径，格式化文化统一跟随游戏语言；需要不装箱格式化时改用 `StringUtility.Format(LocalizationService.GetTextFromId(id), ...)`。
- 数据未就绪时的自动重试按时间节流（默认 1 秒一次），不再每次查询重试；未就绪与取数失败的日志各只报一次，读表出错与「没生成配置」分开提示。
- 语言偏好检测链收进引擎并在每次语言操作前重走，不再有描述符向处理器的偏好交接；`LocalizationBackend` 不再依赖 `IConfigTableService`，该依赖移到默认后端 `ConfigTableLocalizationBackend`。
- 描述符 `LocalizationService` 不再强转具体后端：预览与诊断读数经 `ILocalizationEngineAccess` 协商取引擎；内部描述符钩子改名 `Internal_NotifyHandlerInitialized` / `Internal_NotifyHandlerShuttingDown`。
- 缺译告警只在编辑器与开发构建生效，发布构建不再追踪缺译。
- 编辑器预览的资源加载统一委托 `AssetService`（按 GUID 直读，不要求后端已初始化或资产已收录）。

#### ConfigTable

- `IConfigTableService` 收敛为纯注册契约：查表能力拆成 `IConfigTableLocalizationCapability`（语言自报与按语言取列）、`IConfigTableUIWindowCapability`（窗口地址）与 `IConfigTableSpriteCapability`（图标）三个能力接口，外观、UI 开窗、本地化与资产服务按需协商。
- ⚠ `IConfigTableService` 原成员 `GetAllLocalizedStrings` / `GetLocalizationLanguageCodes` / `SupportsPerLanguageLocalizationLoad` / `GetLocalizedStringsByLanguage` / `LoadSpriteByID` / `GetUIWindowLocation` 移出契约：游戏侧后端改为实现对应的能力接口，窗口地址改写为 `TryGetUIWindowLocation(id, out location)`。
- ⚠ `ConfigTableService` 移除 `GetAllLocalizedStrings` / `GetLocalizationLanguageCodes` / `SupportsPerLanguageLocalizationLoad` / `GetLocalizedStringsByLanguage` 与编辑器入口 `GetAllLocalizedStringsForEditor`：编辑器直读改用 `GetLocalizationLanguageCodesForEditor` / `GetLocalizedStringsByLanguageForEditor`，运行期取数经容器按能力接口协商。
- `DefaultConfigTableBackend` 不再实现任何查表方法、不再声明 `IAssetService` 依赖：它不提供任何能力，查询返回 `null` 并只提示一次（原每次调用一条 `Generate Config first!` Error），带能力的后端接管后提示闸门复位。
- 配置表后端不提供窗口地址能力时，UI 开窗回退窗口自身地址并提示一次原因，不再按「窗口不存在」处理。
- 转表模板与产物 `LubanBackend` 删除整批多语言形态（`GetAllLocalizedStrings` / `BuildAllLocalizedStrings` / `SupportsPerLanguageLocalizationLoad`），改为实现 `IConfigTableService` 与三个能力接口。
- 转表模板 `tables.sbn` 生成框架装载入口 `FromByteSource`（把带扩展名的数据文件名交给字节来源取原始字节构造，路线与扩展名封在模板里）：`LubanBackend` 不再按构造器反射建表，读表不再逐张打 Info 日志；多语言表按语言各建一份 `L10nTables`（懒加载，只装用到的表）。
- ⚠ `--load=eager` / `LAZY_LOAD=false` 改用 `Templates/Client_Eager/<codeTarget>/tables.sbn`（与懒加载版同一装载入口 `FromByteSource`），`gen.sh` 缺加载类型模板时直接失败而不再静默退回内置模板：已有配置工程从 `Templates~/Config/Templates/Client_Eager` 补拷两份模板。
- 转表模板分两层：新增 `Templates/Shared`（`bean` / `table` / `enum`，按 code target 分目录）接管 Luban 内置模板，`Client_<加载类型>` 只保留 `tables.sbn`；`gen.sh` 把两层都经 `--customTemplateDir` 传入，任一模板缺失即失败：已有配置工程从 `Templates~/Config/Templates/Shared` 补拷后整批重新转表。
- 生成代码在 `namespace` 下缩进 4 格并去掉首尾多余空行，成员注释按框架注释规范收为单行内联（类型与方法仍为三行式），逻辑与标识符不变；语言常量 `L10nLanguages.cs` 与同批生成码同编码同行尾（UTF-8 无 BOM、行尾取 `code.lineEnding`），重新转表后产物的差异只有空白、注释形状与 BOM。
- ⚠ Luban 钉到 v5.3.0：表定义 `__tables__.xlsx` 的 `input` 指定 sheet 时须写 `Sheet@目录/File.xlsx`，旧的 `目录/Sheet@File.xlsx` 会被判未找到输入文件；改写后重新转表，数据不变。
- 编辑态 `ConfigTableService.LoadSpriteByID` 在服务未注册时改走设置配置的后端预览（`PreviewHandler`），可返回图标；⚠ 非播放态不再因服务未初始化直接返回 `null`。
- 转表模板与产物 `LubanBackend.LoadSpriteByID` 改走 `GameApp.Asset.TryLoadAssetByNameAsync<T>`，编辑器预览与运行时同一入口（WebGL 不再走单独租约分支）。

#### Naming

- ⚠ 转表模板与产物 `LubanHandler` / `LubanHandler_Init` 合并为单文件 `LubanBackend`（同命名空间 `Moirai.GameProto.Config`，保留 `[MovedFrom]`）：`config.ini` 的 `CONFIG_SCRIPT_SOURCE/TARGET` 指向 `Templates/LubanBackend.cs`，`CONFIGINIT_SCRIPT_SOURCE/TARGET` 移除，`gen.sh` 只拷这一份；已有配置工程与序列化基线须同步改名并重新转表。
- ⚠ `[ProviderHandlerHost]` 生成成员改用 `Backend` 词：自取用属性 `Handler` 改为 `Backend`、静态槽 `s_Handler` 改为 `s_Backend`、`RequireHandler` 改为 `RequireBackend`、`CreateDefaultHandler` 改为 `CreateDefaultBackend`、`GetHandlerFromSettings` 改为 `GetBackendFromSettings`、`WarmHandler` 改为 `WarmBackend`、`InvalidateHandler` 改为 `InvalidateBackend`、`Internal_PeekHandler` 改为 `Internal_PeekBackend`、`Internal_UseHandler` 改为 `Internal_UseBackend`；调用点随生成代码更新，手写 `GetHandlerFromSettings` 改为 `GetBackendFromSettings`。
- ⚠ 设置槽字段与只读出口统一 `Backend` 词：`m_AssetServiceHandler` / `m_AudioServiceHandler` / `m_ConfigTableServiceHandler` / `m_DebuggerServiceHandler` / `m_InputServiceHandler` / `m_LocalizationServiceHandler` / `m_ObjectPoolServiceHandler` / `m_ProcedureServiceHandler` / `m_SaveServiceHandler` / `m_SceneServiceHandler` / `m_TimerServiceHandler` 改为 `m_*Backend`，`m_EnabledHandlers` 改为 `m_EnabledBackends`，`GameAppSettings` 七个工具槽同步改名；只读出口 `*ServiceHandler` 改为 `*Backend`，`EnabledHandlers` / `WithEnabledHandlers` / `OverrideEnabledHandlersForTests` / `InjectConfigTableHandler` 同步改名；已有设置资产须同步改 YAML 键名（`m_*Handler` 改为 `m_*Backend`），否则槽位反序列化为空、回退默认后端。
- 命名守卫 `check_backend_naming.py` 增加 A11–A16：settings 槽不得以 `Handler` 结尾、`Handle` 结尾类型必须是 struct、`public enum` 以 `E` 开头、`internal`/`private` 静态字段以 `s_` 开头、生成器不得发射 `Handler` 词成员、文件名与主类型名一致；存量债务按 warning 列示（当前 42 项），新增违规为 error。

### Fixed

#### Scene / Procedure

- `BeginLoadScene` 发起的场景加载（含挂起加载解除挂起后）在底层真正完成后由后台续体收尾登记：解除主场景在途互斥并派发 `onMainSceneChanged` / `onSubSceneLoaded`，不再让无等待方的加载永久停在在途态、使后续主场景加载被 `MainLoadInFlight` 拒绝。

#### Asset

- 编辑器资源地址索引在收集器处于未保存编辑态时按当前配置实时重建，不再停留在首次进入脏态时清空后的旧快照（连续修改地址规则也能立即生效）。

#### Save

- `GameApp.Save.SaveBlockAsync` 少参调用命中解析 `[SaveData]` 的实例默认重载：按声明选择序列化后端与数据版本，并在成功后执行 `m_CaptureScreenshotOnSave` 截图联动（原始 7 参重载显式传后端/版本，元数据镜像回写不递归）；`SaveAsync` 同步恢复自动截图。
- 组件/实体/截图/云同步存档扩展（`SaveComponentsAsync` / `LoadComponentsAsync` / `SaveEntitiesAsync` / `RestoreEntitiesAsync` / `CaptureScreenshotAsync` / `SynchronizeAsync`）统一操作传入的 `ISaveService` 实例，不再回落默认世界；补公开 `SynchronizeAsync` 实例扩展。

#### Kernel

- `EventChannel` 退订/Clear/发布收尾时整段清空快照缓存（原仅清尾部，`RemoveAt` 移位后前段仍残留已退订委托，导致已退订回调及其捕获对象被静态通道长期强引用）；新增 `SnapshotResidentCount` 诊断并以确定性断言守护。
- `DelayTask.GetPooled` 在 Timer 服务未就绪或关停时返回句柄 0 的池化任务，不再抛 `InvalidOperationException` 或将已租用对象滞留在池外。

- 运行时注册的服务在 `OnInit` 前注入 `IServiceContext`，与两阶段注册路径一致，后端在 `OnInit` 中可经上下文解析依赖。

#### Timer

- 计时器句柄扩展（`Cancel` / `Pause` / `Resume` / `IsDone` / `GetLeftTime` / `GetLeftFrames` / `WaitAsync`）服务未就绪或世界关停时降级为空操作/默认值，不再抛 `InvalidOperationException`（清理路径如 `DelayTask.Reset`、池化对象 Dispose 取消句柄不再中断）。

#### Input

- 应用失焦不再改写 `Enabled`：回焦只撤掉焦点这一项，不覆盖失焦期间业务的显式设置。
- 多设备动作在手柄上重绑只改手柄绑定，不再覆盖键盘绑定。
- 复合绑定多个部件的重绑全部落盘并在重启后还原；冲突处置（含显式解绑）随整体覆写落盘，重启后冲突不复现。
- 撞键检测识别布局别名与派生设备布局（如 `<DualShockGamepad>` 与 `<Gamepad>` 的同一按键），不再只做路径字符串全等比较。
- Cancel 冲突策略的事件终态由 `Cancelled` 改为 `Conflict`，与任务结果一致。
- 模态打开或输入被禁用时设置页仍能读取覆写、执行重置。
- 按键提示索引随重绑 / 重置 / 读档还原的覆写重建；复合部件重绑后带修饰符的标签按生效部件取图标。
- 会话入口（BeforeSceneLoad）统一归位输入门控状态：修复 Domain Reload 关闭时上一 Play 会话的启用与压制状态残留到新会话；后端初始化保留调用方预设的启用与压制状态。
- 预取消令牌的重绑会话立即终结（不进入监听、不遗留禁用动作），跨线程取消在主线程派发器关停时以异常终结等待任务而非悬挂。
- 重绑终态事件订阅者抛异常不再使等待任务悬挂；交互监听期压制翻转解除后目标动作保持禁用（修复重绑输入泄漏进 gameplay 查询）。
- 按键提示动作标签忽略首尾空白后匹配；相邻复合绑定的字形聚合按复合头结算，不再把相邻复合串成一条路径。
- 虚拟输入组件禁用时清理按住与摇杆偏移状态，重新启用不恢复残留值；注册表支持组件改名后精确注销旧键。

#### Localization

- `LocalizationService.onLanguageChanged` 在服务就绪之后才订阅的回调从不触发、摘除也不生效（门面挂上的是初始化那一刻的委托快照）：改为中继派发，订阅与摘除在任何时刻都有效。
- 表里发行的自定义语言按语言码切换、或按存档恢复时落到默认语言：语言头就位后先按语言头认身份，内置语言与自定义语言一视同仁。
- 播放态编辑器预览数据未就绪（含异步装载在途）时返回 `Unavailable` 且不触发懒装载，不再把未装载错分成「表内无此 ID」或「该语言留空」。
- 编辑器预览语言按语言头认身份：数据源自报的自定义语言也能被编辑器语言选中并预览，不再只认内置语言。
- `LocalizationService.onLanguageChanged` 与后端 `onLanguageChanged` 逐订阅者异常隔离：一个订阅者抛出只记一条 Error，其余订阅者仍收到这次变更，也不冒泡到切换或查询的调用方。
- 同一语言的列再次换入时扣回旧列的常驻字符，`ResidentChars` 不再重复累计。

#### ConfigTable

- `ConfigTableServiceSettings` 在设置资产未就绪时读取后端不再空引用：返回 `null`，由外观回退默认后端（与本地化设置同口径）。
- 配置表缺失或资源系统未就绪时，`LubanBackend` 抛带完整路径的 `GameException`（`Config asset is missing or not loadable yet`），不再空引用。
- 多语言插件工程文件 `Extensions/Moirai.Luban.Localization/Moirai.Luban.Localization.csproj` 随 `Templates~/Config` 交付（此前缺失且被 `.gitignore` 的 `*.csproj` 规则吞掉，`build-luban` 产不出插件 dll）。
- 懒加载表的 getter 在解引用依赖表失败时撤掉未完成解引用的缓存再抛出，下次访问照常重试，不再把半初始化表留在缓存里。

#### UI

- 开窗、停放复用、导航前进/后退与关窗在同步完成时走非 async 快路径（异步装载与过渡仍由独立续体结算）：稳态开/关窗往返、停放重开不再产生托管分配（`GC.Alloc` 事件 0），导航往返每轮不超过 4 次事件；异常维持 faulted 任务语义。
