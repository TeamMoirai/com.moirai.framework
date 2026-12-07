# Changelog

格式遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，版本号遵循 [SemVer](https://semver.org/lang/zh-CN/)。

本文件只留 `[Unreleased]` 一段，按**后覆盖**维护：只记尚未发行的净结果，发版时该段定名后移到 [GitHub Releases](https://github.com/TeamMoirai/com.moirai.framework/releases) 并清空。被后续变更推翻的中间态不留条目——同一件事被推翻时改掉或删掉原条目。排版：段首可写一段摘要（第一个 `###` 之前，发版时进 Release notes 的 `>` 引言之后、也是 release commit 的 body）；`###` 是变更类型，段内 `####` 按模块分组，一条只说一个事实、写成一行不折行，发版时整段进 `<details>` 详细日志。面向外部读者压缩精简，只写净结果与迁移口径，诊断与来龙去脉不进本文件。标记 ⚠ 的是破坏性变更。

## [Unreleased]

### Added

#### UI

- 发布硬化：新增 `UISettingsBuildValidator`（出包前核对后端启用清单的空清单/空槽位/重复标识/描述符与工厂抬错，`MOIRAI_UI_SETTINGS_STRICT` 可显式开严或关严）；`GameProfiler` 采样补齐 `UI.Open`/`UI.Close`/`UI.Navigate`（`UI.Tick` 既有）；Player 量具新增停放重开零事件与导航往返预算，并补快速开关、系统返回逐层关闭、低内存、关停四个运行期场景。

- 列表拖拽排序与下拉刷新：`UGUIListDragReorder`（长按进入、插入指示、边缘自动滚动、`IUIListReorderHandler` 裁决与提交/回滚）与 `UGUIListPullRefresh`（顶部下拉阈值触发、阻尼距离回调）两个可挂载组件；`UGUIListView` 增补 `IndexAtContentPoint`/`GetRowTop`/拖拽偏移与插入指示定位。

- 诊断快照与调试面板：`IUIService.CaptureSnapshot()` 返回只读 `UISnapshot`（窗口身份/状态/层级/深度/停放剩余/导航归属/绑定、导航当前页、模态/栈顶/焦点、Loading/Toast、累计计数与最近开窗失败）；`UIDiagnostics` 增有界事件环（32 条，编辑器/开发构建）与最近错误；游戏内调试器与菜单 `Moirai/UI/UI 诊断` 共用只读渲染，Close/Close All/Trim Cache/System Back 走正式 API（`TrimCache` 提为公开操作）。

- 列表三后端：`UITKListView` 接原生 `ListView` 虚拟化（多模板、`Columns` 网格行分组、状态视图、增量落地，固定行高），FairyGUI `FairyGUIListView` 接 `GList` 虚拟列表（模板标识→资源 URL、`Columns` 网格、状态视图、增量落地，条目尺寸取模板资源）；集合落地器下沉为后端无关的 `UIListViewBindDispatcher`（`UGUICollectionBindDispatcher` 继承保留），UITK/FairyGUI 后端配置项按它下发结构化增量。

- 业务列表：`UIListDataController<TItem>` + `IUIPageSource<TItem>` 承担分页时序（首屏/游标、并发去重、跨页稳定键去重、刷新推进版本并丢弃旧页、`Dispose` 取消全部在途请求）；`IUIListItem`/`UIListItemToken`/`UIPageResult<TItem>`/`EUIListState` 提供稳定键、迟到结果校验与状态视图；UGUI `UGUIListView` 新增虚拟化模式（多模板、网格列数、可变行高、可见区间回收、模板分桶回收与 `IObjectPoolService` 优先、状态视图、`onLoadMoreRequested` 底部预取）与 `IUIListViewVirtualization` 能力契约，缺省仍为旧水位语义。

- Loading 服务 `IUILoadingService`：`Acquire` 同步返回幂等 `IUILoadingLease`，引用计数归零且最短展示满足才收起视觉；超时自动释放、调用方取消、`ReleaseOwner` 页面级联与关停兜底四路收口；展示经 `IUILoadingPresenter` 能力缝。

- 子视图/页签内核：`UIWidget`、`UIWidgetTree`、`UITabWidget` 统一窗口内子视图的创建、激活/停用与级联销毁；`IUIWidgetHost` 由后端实现（UGUI `UGUIHost.CreateWidgetAsync`），模板与挂载槽位经 `UIWidgetLoadRequest` 表达；Tab 支持懒加载、KeepAlive 与 `MaxCachedTabs` 最久未用淘汰，装载中父销毁的迟到视图一律丢弃；`UIWindowContext` 追加 `WidgetHost` 与 `LifetimeToken`（仅最终销毁取消，停放不取消），`EUIBackendCapability` 追加 `Widget`。

- Toast 服务 `IUIToastService`：同 Key 合并刷新、同屏上限、优先级挤占与排队；DismissAll 按作用域（Screen/Layer/Owner）；到期计时随 UI 服务 `Tick`（暂停冻结、假时间可注入），主场景切换/关停清空全部；展示经 `IUIToastPresenter` 能力缝。

- 对话框服务 `IUIDialogService`：Alert/Confirm/Prompt 经 `ShowAsync(UIDialogRequest)` 表达，Stack/Queue/Replace 三策略与系统返回消费（`AllowBackCancel`）；按钮/Back/Shutdown 三路结果恰好完成一次；展示经 `IUIDialogPresenter` 能力缝（Core 无视觉资源，视觉由应用/Samples 提供）；`EUIErrorCode` 追加 `Shutdown/Unsupported`。


### Changed

#### UI

- ⚠ 生命周期钩子改为 `UIWindow` 基类 `protected virtual` 空实现（Core 仍经 `IUIWindowLifecycle`/`IUIWindowActivation` 接口派发，顺序唯一）；`BindView` 迁入新契约 `IUIWindowBinding`，仅绑定窗口创建 BindingContext，轻量中介/MVP/MVC 开窗零绑定分配；`UIWindow` 公开面收敛（`Initialize/SetView/SetBindingScope/SetModal/ReleaseBindingScope` 转 internal）。
- ⚠ 删除 `UIAccess` 与 `ShowUISync/CloseUISync`：对象交互查询并入 `IUIService` 实例（`IsUIObjectInteractable/IsBlockedByModal/IsInteractionBlockedByModal/Close(windowId)/CloseAll`），服务入口统一 `UIServiceHost.Service`，窗口自助关窗 `this.CloseSelfAsync()`；`UIOpenResult.Window` 转 internal，外部用 `TryGetWindow<TWindow>`；新增 `UIWindowContext`（Core 开窗注入 `Context.UI/Handle`）。

架构评审落地：发布保障与故障可观测性一批；服务层重构：异步关闭带预算、存档兼容门与迁移稳定 ID；静态门面收口与依赖反转；契约测试、遥测与韧性口径。

### Changed

#### UI

- 停放缓存 TTL 接入服务 `Tick`：`CacheTimeToDestroy` 大于 0 停放并在到期销毁（假时间可注入），等于 0 关闭即销毁，小于 0 永久停放；新增 `UIServiceSettings.TransitionTimeoutSeconds`（默认 2 秒），开/关转场超时 Snap 到终态并记诊断。
- UI 服务接入平台钩子：主场景切换与低内存清空停放缓存，运行期订阅应用暂停（成对注销）；`GameProfiler` 采样 `UI.Tick`。
- 新增 `IUIWindowActivation`（Activated/Deactivated/WindowDisposed）：Core 在开启、停放、销毁时调用，窗口转发自身 ViewModel；导航 `Back` 对停放/销毁目标按历史参数恢复重建。
- 相机/命中/宿主改经可选能力接口（`IUIViewCamera`/`IUIViewHitTesting`/`IUIHostProvider`）：`UIService.UICamera` 与模态豁免不再引用具体后端类型；新增安全区适配（Tick 检测分辨率/安全区变化推送各宿主）；`UIWindow.IsPersistent` 常驻窗口豁免 TrimCache。

### Fixed

#### UI

- UGUI 后端描述符补齐 `Widget` 能力位：此前宿主已实现 `IUIWidgetHost` 但未声明，声明该能力的窗口会被误判 `BackendCapabilityMissing`；顺带删除 `UGUIListView` 里未使用的销毁助手（消除 CS0108）。

- 同 Key 并发开窗共享同一次装载：等待者独立取消、最后一个离开才取消装载，装载中的窗口不再被当作已开启返回；参数类型不匹配显式返回 InvalidRequest，不再静默吞参。
- 关窗任务在窗口终止（停放/销毁）时结算：重复关闭共享同一完成源且生命周期钩子不重入，调用方取消不再撤销已提交的关闭。
- 服务关停清理全部状态窗口（含停放与装载中），不再只处理 Opened；导航 Replace 改为目标页提交后再关旧页，目标失败保留原页与历史。

### Changed

- `#### UI`
  - ⚠ UIToolkit 后端并入框架内置（程序集 `Moirai.Atropos`，命名空间不变）：移除 `com.moirai.framework.plugin.uitk`，`UIServiceBuilder.WithUITK()` 改为内置方法，settings 中原指向插件程序集的 `UITKBackendHandler` 需在 Provider 下拉里重新选择。
  - ⚠ UGUI 根绑定改名并通用化：`UGUIRootBinding` → `UIRootBinding`（迁到 `Moirai.Atropos.UI`，`.cs.meta` 成对搬移、GUID 不变，场景与预制体的组件引用不断）；调用点与测试夹具按新类型名改，`UGUIBackendHandler` 的 `HostMode` 字段不变。
  - ⚠ 删除 `UIRootBinding` 的 `m_Canvas` 序列化引用：宿主的 Canvas 与 EventSystem 一律从解析出的 UI 根向下查找，预制体上残留的 `m_Canvas` 连线被 Unity 忽略、下次保存自动清掉。
  - ⚠ UI 后端父对象统一走 `UIRootBinding` 三档解析（已挂绑定 → 同名 `UIRoot` 的激活场景根 → 自建兜底），胜出者 `DontDestroyOnLoad`：UI 根与其下宿主/安全区跨场景存活；场景里再放第二个根时后到者只报警不被认领，也不被销毁。
  - ⚠ UITK/FairyGUI 宿主接入模式默认由 `OwnRoot` 改为 `Auto`（此前配置写 `OwnRoot` 而宿主仍挂场景根）：`Auto` 挂 UI 根并在缺根时兜底新建，`OwnRoot` 才保持独立顶层根。
  - ⚠ UITK 宿主新增 UI 层与共享 `PanelSettings` 配置：宿主/文档壳默认放到 `UI(5)` 层（须被 UI 相机 culling mask 包含），`PanelSettings` 须带主题样式表，否则运行期不渲染。
  - ⚠ UI 层收敛为 `UIServiceSettings.UILayer` 统一配置（默认 `UI(5)`）：服务在下发后统一设置 UGUI 宿主/安全区/视图预制体与 UITK 宿主/文档壳；`UGUIBackendHandler`/`UITKBackendHandler` 不再各自持有层字段。
- `#### Editor`
  - ⚠ UGUI 生成器设置的四项策略（标识符格式化器、资源路径解析器、脚本代码生成器、脚本文件写入器）改为 `[SerializeReference]` 引用直选：旧的类型全名字段作废，自定义实现须在设置面板重新选择，缺失项取内置默认实现。
  - 新增分析器 MA1005（Warning）：静态门面引用具体 Handler / Settings 类型即告警（`[ProviderHandlerHost]` 特性参数、`CreateDefaultHandler` / `GetHandlerFromSettings` 工厂体与 XML 文档注释豁免）；号位复用——原「服务后端仍继承 FrameworkHandler」过渡提示退役，改由 MA1003 判红。
  - ⚠ EventBus 分析器 `[GameEvent]` 契约诊断独立为 MA7004/MA7005/MA7006（原与订阅规范共用 MA7001–MA7003，同 ID 两种含义）：自定义过 `.editorconfig` 调级的项目须把对应 ID 改到新号位。
- `#### Save`
  - ⚠ 存档默认序列化后端改为 `[SerializeReference]` 引用直选（字段 `m_DefaultSerializer`，原类型全名字段作废）：引用为 null 时取用直接报错，不再静默回退 JSON；已有设置资产须在 Provider 下拉里重新选择默认后端。
  - 序列化后端注册改为登记工厂：`[RegisterSerializer]` 由源生成器在模块初始化器登记构造工厂，首次用到才构造；撞号与重复登记不再从模块初始化器抛出，改为记 Fatal 并保留先到的一份。
  - `SaveSerializerRegistry.Register(ushort, Type)` 标记过时：改用 `Register(backendId, factory)`，`[RegisterSerializer]` 登记的工厂不再反射构造后端实例。
  - 出包前新增 `[SaveData]` 块后端自检：声明的后端未注册、或二进制后端（MessagePack / MemoryPack / Protobuf）缺类型标注时告警，发布构建阻断（严格开关同 `MOIRAI_SAVE_SETTINGS_STRICT`）。
  - ⚠ 存档关闭语义定版：`SaveServiceHandler` 实现 `IAsyncShutdownService`，全部异步入口（块读写 / 删块 / 删档 / 迁移 / 枚举 / 组件块 / 截图）登记在途并链接服务令牌，关闭请求后调用同步抛 `GameException`（此前关闭后仍可调用）；未过提交点的在途写入被取消且原档不变，已过提交点的照常落盘并回报成功，均不留临时文件；处理器复活后恢复可用。
  - 迁移历史改记迁移器稳定 ID（`ISaveMigrator.MigratorId`，未声明回落 `{From}>{To}#{Priority}`），不再存类型全名：新格式 `{起始}->{目标}|{ID}|{UTC ticks}|ok`，旧格式记录原样保留、按不透明串读取。
  - ⚠ 字段级迁移操作（`RenameField` / `RetypeField`）命中二进制后端块时由告警跳过改为判迁移失败并中止整条链；整块迁移走 `TransformBlock<T>`。
  - 新增后端废弃通道 `SaveSerializerRegistry.MarkDeprecated`：历史块仍可读、新写入 fail-fast，内置线格式与组件捕获格式不可废弃，`Unregister` 连废弃标记清除。
  - 序列化清单升 v3：`serialization-manifest.baseline.json` 另收录存档后端、`[SaveData]` 块与迁移器稳定 ID；出包前对账新增「迁移器 ID 消失」阻断与「`[SaveData]` 块键删除」告警，重建基线走菜单 `Moirai/Serialization/Regenerate Serialization Baseline`。
  - ⚠ 序列化基线改随宿主工程入库：路径迁至 `Assets/Settings/Framework/Editor/serialization-manifest.baseline.json`（原 `Packages/com.moirai.framework/Editor/Serialization/` 下不再保留），各项目按自身声明面迭代；升级后把旧基线文件手工挪到新路径首次提交即可。
  - 出包前基线对账带自动重建：无阻断级问题且差异仅为新增时，`SerializationBaselineBuildValidator` 自动把基线补齐到当前声明面（告警提示随变更提交）；存在未受保护删除或迁移器 ID 缩小时不重建、照常阻断。
  - 热更 DLL 构建前跑 `SerializationCompatibilityGate`：同一套清单对账，加 `SaveBackendAotGate` 阻断位于热更程序集内的存档序列化器实现。
  - ⚠ `ISaveServiceBackend` 拆为核心契约与可选能力（`ISaveBackendScreenshotCapability` / `ISaveBackendSyncBlockWriteCapability`），门面经 `TryGetCapability` 协商可选能力：写路径能力缺失 fail-fast 并给接入指引，读路径与截图按未就绪降级（会话级告警一次）。
  - 云存档接入管线级同步（此前配置云后端后块存档行为与本地文件后端相同）：同步原语落镜像时登记待回传意图（先记意图后落数据，追加式日志 `<数据根>/.cloud-sync.pending`，强退/崩溃后启动补传），处理器后台泵 1 秒合并窗并趟回传、远端失败指数退避（上限 60 秒）、关停收尾直通回传（超预算留待下次启动）；新增 `SaveService.SynchronizeAsync()` 显式对账（先推后拉，按数据根全命名空间列键对账、不限默认文件夹，持文件门逐档裁决）。**注意：清空全部存档（`DeleteAllSaveFiles`）现会传播删除远端整个存档命名空间。**
  - `ISaveServiceBackend` 可选能力新增 `ISaveBackendCloudSyncCapability`（云同步对账）；缺失时 `SaveService.SynchronizeAsync` 按未就绪降级空完成。
- `#### Foundation`
  - `AssemblyUtility` 程序集清单改为实时枚举（热更后加载的程序集可见），类型查找带界缓存并新增 `InvalidateTypeCache()`；类型扫描入口与 `ReflectionUtility.ResolveImplType` 标记过时，只供编辑器与诊断使用。
- `#### Kernel`
  - ⚠ 异步关闭带预算：`GameAppSettings` 新增单作用域总预算（默认 5 秒）与单服务预算（默认 2 秒），`ShutdownAsync` / `DisposeAsync` 超时记 Fatal 后放行同步兜底，服务不得自行约定预算。
  - 服务异步关闭阶段结束后容器冲刷 `MainThreadDispatcher` 积压（新增 `FlushPending`）：在途操作入队的主线程回调先于同步 `OnShutdown` 派发，不再出现关闭后回调。
  - 新增 `GameApp.ShutdownAsync()` / `GameApp.QuitAsync()` 优雅退出入口；`Application.quitting` 无法等待，仍走同步兜底。
  - 守卫：持有 `CancellationTokenSource` / 缓存后台任务 / Timer 字段的服务必须实现 `IAsyncShutdownService`，`Runtime/` 源码禁止 `async void`；`UIService` 与本地化处理器接入异步关闭。
  - ⚠ 服务门面不再持有静态槽：读面统一走 `AppServiceCache<T>`（默认世界引用 + `ServiceWorld.AppBindingVersion` 判失效），只认 App 级注册实例，Gameplay/Scene 同名覆盖不影响门面；服务门面的 `Handler` 改为只读，未就绪读的一次性告警随静态槽移除（工具处理器宿主保留）。
  - ⚠ 换门面后端改走生成的 `Internal_UseHandler(next)`（委托 `GameServices.SetAppServiceForTests`：替换默认世界 App 绑定并返回旧绑定，桩须派生 `ServiceBase`）；`Handler` setter 与世界清槽回调退役。
  - 新增 `GameServices.GetAppService<T>()` / `GetRequiredAppService<T>()`（App-only 解析）；世界关闭中（`ServiceWorld.IsShuttingDown`）拒绝懒装配，不再把后端注册回正在销毁的世界。
  - `UIServiceHost` 改为非 static 宿主：不进组合根预热清单，首次取用才装配，并一并注册 `IUIService` 与 `UIService` 双契约。
  - 作用域订阅台账实例级化：`EventBus.SubscribeScoped` 登记进世界实例，新增带 `ServiceWorld` 的重载，世界销毁只清理本世界登记的订阅。
  - 框架内部依赖反转：`DefaultSceneHandler`、`ConfigTableLocalizationHandler`、`UnityAudioHandler` 经容器上下文取兄弟服务，不再经门面静态转发；新增守卫 `HandlerDependencyGuardTests`（Handler 不调兄弟门面、门面不声明业务静态字段、门面不经 `GameServices.GetService` 解析）。
  - 轮询优先级口径定版：同优先级服务的轮询顺序不作保证，内置服务方法面即时互调不依赖同帧先后（`ServicePriorityProbeTests`）。
  - 门面只面向契约：`AssetService` / `SaveService` / `DebuggerService` / `ConfigTableService` / `AudioService` / `LocalizationService` 内残留的设置读取迁入各域 `XxxSettingsPolicy`（新增 `AssetSettingsPolicy` / `SaveSettingsPolicy` / `DebuggerSettingsPolicy` / `ConfigTableSettingsPolicy`），门面不再引用具体 Settings 类型。
  - 门面不再持有业务静态字段：资源卸载 / GC 维护驱动状态归 `AssetMaintenanceState`，本地化编辑器预览状态归 `LocalizationPreviewState`；守卫 `HandlerDependencyGuardTests` 移除存量白名单。
  - 外部 asmdef 可用 `[ProviderHandlerHost]`：生成代码直呼的框架面放宽为 public（`AppServiceCache<T>` 读/失效面、`GameServices.SetAppServiceForTests` / `EnsureFacadeAssemblyAllowed`、`HandlerBase.InitializationLock`、`FrameworkHandler.Internal_Init` / `Internal_Shutdown`；业务代码仍不得直呼，门面 API 是唯一入口），新增无 IVT 样例程序集 `Tests/ExternalHostSample` 常驻编译与行为用例作门禁——游戏侧自定义服务宿主不再报 CS0122。
- `#### Audio`
  - 前后台切换订阅迁入 `UnityAudioHandler` 实例（`OnInit` 建立、`OnShutdown` 摘除）；`AudioService.AttachPauseSubscription` / `DetachPauseSubscription` 静态入口移除。
  - `AudioService` 门面按职责拆为 partial 文件（`Playback` / `Voice` / `Mix` / `Settings` / `Cache` / `Middleware`），公共 API 与行为不变。
- `#### Localization`
  - 门面静态债务迁入域内容器：构建期渠道语言缓存归 `LocalizationSettingsPolicy`，挂起本地化器队列归 `LocalizerBase`，`LocalizationService` 不再持有业务静态字段。

### Fixed

- `#### Save`
  - ⚠ 出包前占位存档密钥与默认序列化后端配置检查改为发布构建（非 Development 包）默认开严——配置瑕疵直接挡包（破坏性行为变更：CI 出包未显式设置 `MOIRAI_SAVE_SETTINGS_STRICT=0` 时，占位密钥或后端配错将从警告升级为构建失败；升级后首次出包前请先替换存档密钥或在 CI 显式关严）。开发构建保持只告警；环境变量为显式覆写通道：1 强制开严、0 强制关严。
  - `JsonSaveSerializer` 补 `[Serializable]`：经 `[SerializeReference]` 序列化时不再每次落盘告警。
- `#### Asset`
  - ⚠ 出包前资源设置检查同口径开严（`MOIRAI_RESOURCE_SETTINGS_STRICT` 为显式覆写通道；坏配置从警告升级为构建失败）。
- `#### Audio`
  - ⚠ 出包前音频后端能力分叉检查同口径开严（`MOIRAI_AUDIO_SETTINGS_STRICT` 为显式覆写通道）。
- `#### Kernel`
  - 组合根初始化失败即回滚：先关停服务世界（未激活桶兜底关闭）再复位启动面，然后才广播 `onBootFailed`——半初始化世界不再带着 PlayerLoop 继续轮询。
  - 服务 `OnInit` 抛异常时立即摘出轮询列表再上抛，未完成初始化的服务不再被逐帧驱动；世界销毁时未激活桶兜底关闭语义保持不变。
  - 服务轮询异常日志限流：同一服务同一轮询类别仅首错 Fatal 带栈记录，后续失败静默计数，熔断摘除仍汇总告警一次——连续故障不再逐帧刷屏。
  - 熔断外显：服务诊断信息新增 `TrippedFromPoll` 标记，服务内核调试窗口的服务行以 `T` 标志展示——「在位但停转」对排障者可见。
- `#### UI`
  - `UIService` 服务间调用改经当前上下文按契约解析（Input/Debugger/ConfigTable/Localization）：隔离世界不再经静态门面误路由到默认世界，软消费语义保持（未注册时调用降级为空操作）；依赖守卫扩展到 UI 模块根目录。
  - 服务关停路径的调试器解析从 `GetRequiredService` 改为 `GetService`（可选）：世界销毁兜底对未激活服务驱动关停时，调试服务可能已先被拆走，不再抛解析异常。
  - 组合根预热清单不再混入 UI 宿主：`BuiltinServiceRegistrationTests.RegisterAll_WarmsExactlyProviderContractHosts` 恢复通过（UI 宿主改非 static 后不进清单）。
- `#### 文档`
  - 修正 Install.md 的 .NET 版本要求（.NET 4.x → .NET Standard 2.1）、README 目录名漂移（Resource/Pooling → Asset/ObjectPool）、源生成器 README 的 MA2001/MA2002 严重级别标注，以及规范层四处悬空路径指针。
- `#### Editor`
  - `ProviderDropdown` 集合元素行的删除竖条改按元素盒实测高度定高——Odin 菜单窗（FrameworkSettings 等）展开 SerializeReference 集合不再撑满整窗。
  - `ProviderDropdown` 集合元素行不再显示「字段 [n]」式自动标签，行内只呈现类型下拉。
  - `ProviderDropdown` 集合样式对齐 Odin 原生列表：分组盒（含折叠态）与元素行去实心底/叠加改细描边与平铺，＋/✕ 改幽灵图标去除自绘边框。
  - 设置资产在期望路径缺失时不再另建配置：同目录改名自动同步文件名，异目录复制一份到期望路径并保留原件；多份候选由 Framework Settings 窗口选一份复制，加载器不自动挑、不删任何配置。
  - `ProviderDropdown` 控件列不随层级缩进（对齐 `EditorGUI.PrefixLabel`）：有标签时缩进只落在标签上，无标签的集合元素行只缩左缘。
  - Odin 嵌套缩进不再塌回首层：`PushIndentLevel` 改传当前层级 + 1 逐层累加（`ExpandAttributeDrawer` 与 `ProviderDropdown`）。
  - `ProviderDropdown` 折叠箭头随层级缩进：带标签行箭头贴齐缩进后的字段名，集合根行箭头与字段名整体缩进。

### Added

- `#### Editor`
  - 序列化身份守卫：`serialization-manifest.baseline.json` 固定 `[SerializeReference]` 可达类型清单（含处理器内嵌持有的后端），`SerializationBaselineBuildValidator` 在发布构建中阻断未带 `[MovedFrom]` 的类型消失与设置资产必填后端引用为 null（开发构建告警，`MOIRAI_SERIALIZATION_STRICT` 覆写）。
  - AOT 覆盖门禁：`SerializationAotCoverageValidator` 核对基线候选类型所在程序集是否被有效 link.xml 覆盖，`.backup` / `.bak` 等非生效文件不计。
  - 存档回归语料 `Tests/Fixtures~/Save/v1`（明文 / 加密压缩 / 含迁移历史 / 截断 / 坏块 / 未知后端 / 未知压缩标识）与只读回归用例；重建走 `SaveCorpusGeneratorTests` 显式执行。
- `#### 文档`
  - UI 文档收敛为单一 `Documentation~/UI.md`（五段结构，与其他模块一致）：并入 QuickStart / Architecture / Binding / BindingWorkflow / BindingDiagnostics 五篇，删除 `Documentation~/UI/` 子目录与模块级 CHANGELOG；同步修正 `.agent/commands/new-ui.md`（旧 `UGUIWindow`/`UIWidget`/静态门面 API 已随 UI v2 退场）与 Samples 的文档指针。
  - 新增 `Threading.md`（线程模型硬规则）与 `IoResilience.md`（IO 韧性契约口径）。
- `#### Kernel`
  - 服务诊断信息与拦截器接入熔断状态（见 Fixed）。
  - 新增遥测接缝 `ITelemetrySink`（`GameServices.SetTelemetrySink`）：服务初始化失败、异步关闭超预算、存档迁移结果三类必须上报事件，未注册通道时空操作、通道异常就地隔离；`GameServices.GetDiagnosticsSnapshot()` 公开服务诊断快照（含各类轮询连续失败计数）。
  - 新增契约用例 `GameServicesThreadAffinityTests`：后台线程直接调用门面在编辑器与开发构建下断言失败。
- `#### Foundation`
  - `LogUtility.onFatalLogged` 公共遥测接缝：Fatal 级日志通过过滤后触发，供宿主接崩溃/异常上报；订阅方异常就地隔离不影响日志管线。
- `#### Asset`
  - 新增 `TMPSpriteReference` 图文混排引用（TMP 图集弱引用 + 精灵下标）与检视绘制器：弱引用一行复刻 `AssetReferenceDrawer` 口径（对象字段、Package 下拉、GUID 悬空报错），下标滑动条按图集精灵数钳制（图集未配置退回整数字段），64px 精灵预览紧贴字段左侧。
  - `AssetReferenceDrawer` 兜底加固：Unity 属性路径解析落到非树目标（Odin 分组/深层路径包装对象）时回退默认绘制，不再把选值写入包装对象。
- `#### Save`
  - 新增 `ISaveIdempotentBackend` 写幂等声明：未声明按不幂等处理，内建 `SaveStorageBackend` 声明幂等。
  - 新增 `SaveWriteNoRetryTests`：存储写失败只尝试一次并如实抛出，上层显式重试可落地。
  - 四类后端参数化契约套件（序列化器 / 存储后端 / 压缩提供方 / UI 后端）：扫描内建与插件实现跑同一组契约，插件接入无需改测试。

### CI

  - PR 门禁新增 convention-guards 作业：层界棘轮与门面接缝两条可执行守卫进 CI（config-surface 守卫的 B/C/D 段量具在无前端装配的环境取不到声明集，暂不上 CI，本地跑继续承担）。
