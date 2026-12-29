# UI 服务

> 商业化 UI 框架：纯 C# Core（窗口栈、模态压制、页面导航、开/关窗协调器）+ 公开后端契约 + 零反射窗口注册 + MVVM 绑定源生成。内置 UGUI 与 UIToolkit 后端；FairyGUI 为可选后端插件。

UI 源码位于 `Runtime/Services/UI`，全部并入主程序集 `Moirai.Atropos`（无独立 asmdef，层界由目录约定与源码级守卫承接）。分层约束保留为代码评审口径：`Models/` 与 `Internal/` 不引入 Unity 渲染类型，开/关窗主干、窗口栈、导航不依赖呈现层，可在 IL2CPP 玩家域裸跑。

服务形态为**注册描述符 + 用户面入口 + 实例后端**：`UIService`（internal 注册描述符，按设置预热）→ `GameApp.UI`（`IUIService` 契约）→ `DefaultUIBackend`（`ServiceBase` 后端）。组合根只做装配，开/关窗主干在 `UIOpenCoordinator`/`UICloseCoordinator`，栈与模态在 `UIWindowLedger`，导航在 `UINavigationService`。

| 命名空间 | 职责 |
|---|---|
| `Moirai.Atropos.UI` | 注册描述符 `UIService`、装配面 `UIBackendAssembly`、UI 设置政策 |
| `Moirai.Atropos.UI.Contracts` | 公开接口、值类型、错误码、能力标记、`[Window]`/`[Route]` 特性 |
| `Moirai.Atropos.UI.Core` | `IUIService` 契约、窗口状态机、共享栈、模态租约、导航、开/关窗协调器、后端目录与解析器 |
| `Moirai.Atropos.UI.Runtime` | 服务后端（`DefaultUIBackend`）、构建器、假后端测试替身 |
| `Moirai.Atropos.UI.UGUI` | 内置 UGUI Host（自建 Canvas/Camera/Raycaster）、视图状态落地、控件适配与一键生成 |
| `Moirai.Atropos.UI.UITK` | 内置 UIToolkit 后端：独立 Host、视图状态落地、控件桥与 UXML 收集 |
| `Moirai.Atropos.UI.Binding` | MVVM 绑定：ViewModel、可观察属性/集合、命令、`BindingContext` |
| `Moirai.Atropos.UI.Controls` | 控件契约接口（`ITextView`/`IImageView`/`IButtonView`/`IInputView`/`IListView`）与列表虚拟化能力 `IUIListViewVirtualization` |
| `Moirai.Atropos.UI.Lists` | 业务列表数据层：分页、稳定键去重、数据版本与条目令牌（`UIListDataController<TItem>`） |
| `Moirai.Atropos.UI` | 跨模块便利查询 `UIRootBinding` |

## 目录与域边界

模块根只放描述符与契约：`UIService.cs`（注册描述符）、`IUIService.cs`（主契约）、`UIServiceSettings.cs`、`UIServiceDebuggerWindow.cs`、`UISettingsPolicy.cs`。其余按角色档归位：

| 档 | 内容 |
|---|---|
| `Backend/` | 可换后端缝：`IUIBackend` / `IUIBackendFactory` / `IUIBackendDescriptor` / `UIBackendDescriptor` / `BackendAttribute` / `EUIBackendCapability`、默认后端 `DefaultUIBackend`、装配声明 `UIBackendRegistration`、构造器 `UIServiceBuilder`；两支内置后端各自成目 `Backend/UGUI/`、`Backend/UITK/`（宿主、视图状态落地、控件适配与绑定适配随腿存放）；假后端族归 `Backend/Fake/` |
| `Models/` | 对外契约与数据面：窗口/视图/宿主/导航/绑定接口、`[Window]`/`[Route]` 特性、枚举、打开/关闭/路由结果等值类型；`Models/Controls/` 收控件契约 `I*View` |
| `Objects/` | 项目侧继承的基类：`UIWindow`、`UIWidget` |
| `Internal/` | 模块私有机制：开/关窗协调器、窗口账本与注册表、导航实现、焦点/输入协调、CTS 池、诊断采集、后端目录与解析器，以及装配面 `UIBackendAssembly` |
| `Support/` | 挂 GameObject 的运行时配套件：`UIRootBinding`、`UISceneEventBridge`、`UIDiagnosticsDrawer` |
| `Extension/` | 扩展方法面：`UIWindowExtensions` |

**域目录**（子框架，自带内部结构，边界只在本节声明）：`Binding/`（MVVM 绑定）、`Dialogs/`、`Toast/`、`Loading/`、`Lists/`（列表数据层）、`Widgets/`（Widget 宿主与树）。域内文件若属上述角色档，仍按档归位；域目录不另立第二套目录词表。

## 核心特性

- **零反射窗口注册**：`[Window]` 由 `UIWindowCodegen` 编译期登记进 `UIWindowRegistry`（模块初始化器），运行期不碰 `Activator`；形状非法（非窗口派生、抽象、缺无参构造、private 嵌套）编译期报错（`UIWINDOWGEN001-005`）
- **结构化失败契约**：开/关窗的预期失败一律经 `UIOpenResult`/`EUIErrorCode` 返回，不抛异常；同步路径要求同步完成否则抛 `UIException`
- **共享窗口栈 + 模态租约**：自顶向下「上方存在模态即压制」；`UIInteractionLease` 只管压制纪律——模态总是取得并取代，非模态不抢占，只有持有者能释放（陈旧句柄释放被拒）
- **页面导航**：Push/Replace/Back/Reset 历史栈 + 代次取消，被后续导航取代的在途操作回滚并返回 `Cancelled`
- **动态路由**：`[Route]` 由 `UIRouteCodegen` 编译期登记，运行期查表；`UIOpenRequest<TArgs>` 直接透传强类型参数，无字符串反射解析
- **多后端与能力矩阵**：`UIBackendCatalog` 公开自注册，`UIBackendResolver` 按「空 Id→InvalidRequest、未注册→BackendUnavailable、能力缺失→BackendCapabilityMissing」返回结构化结果；窗口 `RequiredCapabilities` × 后端能力矩阵前置校验
- **永久停放档 0GC**：`cacheTimeToDestroy < 0` 的窗口关窗转 `Parked` 保留实例，重开**零装载零分配**（复用窗口 + 视图实例，跳过后端装载）；预热后的开/关稳态 0 个 `GC.Alloc` 事件（Player 量具）
- **MVVM 绑定源生成**：`[ViewModel]` + `[Bind]/[Command]/[CollectionBind]` 由 `UIBindingCodegen` 编译期产出绑定入口，更新热路径零反射零装箱；Prefab 一键生成 Binder（节点命名约定）
- **绑定默认接本地化**：生产 `BindingContext` 默认接入 Moirai 本地化服务；`Localized` 仅接受 OneWay/OneTime 且源与目标都为字符串
- **服务生命周期齐备**：关停取消在途装载、关闭已打开窗口、清理焦点与导航历史；后端初始化失败返回 `BackendUnavailable` 并关停失败实例

## 核心类型

### Contracts（`Moirai.Atropos.UI.Contracts`）

| 类型 | 说明 |
|---------|------|
| `UIWindow` | 窗口抽象基类：身份（`Handle`/`WindowId`）、注册元数据（`WindowLayer`/`AssetLocation`/`FromResources`/`FullScreen`/`IsModal`）、后端视图槽位（`View`）、绑定作用域（`BindingScope`）、运行期状态（`Runtime`）与过渡代次守卫（`EpochGuard`）；`RequiredCapabilities` 可覆写声明必需后端能力 |
| `UIWindowHandle` | 窗口句柄（`int Id` + `ushort Generation` 双字段）；`IsValid` 为正编号与非零代次 |
| `UIOpenResult` | 开窗结果：`IsSuccess`/`ErrorCode`/`Window`/`WindowHandle`；失败时 `Window` 恒为 `null` |
| `UIOpenOptions` / `UICloseOptions` | 开/关窗选项；`UIOpenOptions` 可携带显式 `BackendId` |
| `EUIErrorCode` | 结构化错误码：`None`/`InvalidRequest`/`BackendUnavailable`/`BackendCapabilityMissing`/`ViewAssetMissing`/`WindowNotFound`/`LoadFailed`/`Timeout`/`Cancelled`/`DynamicBindingUnavailable` |
| `EUIWindowState` / `UIWindowRuntimeState` | 窗口状态机枚举与引用类型运行态（经 `UIWindow.Runtime` 原位迁移） |
| `IUIListItem` / `UIPageResult<TItem>` / `UIListItemToken` / `EUIListState` | 列表条目契约（稳定键与模板）、分页返回、条目令牌（代次 + 索引 + 稳定键）与列表状态（空/首载/加载更多/错误/无更多） |
| `EUILayer` / `EUIModal` | 窗口层级（`Bottom`/`UI`/`Popup`/`Tips`/`System`）与模态三态（`Inherit`/`Modal`/`NonModal`） |
| `WindowAttribute` | 窗口特性（窗口类必标）：层级、取法档、全屏、模态与停放档；不声明面板地址 |
| `RouteAttribute` | 路由特性：`[Route(routeId, windowType, viewModelType, argsType)]`；ViewModel 类型可暂缺 |
| `UIOpenRequest<TArgs>` | 动态路由请求：路由标识 + 可选显式后端 + 强类型参数（`TArgs : IUIParameterSet`） |
| `UIEmptyArgs` | 空参数集（`IUIParameterSet`） |
| `IUIBackendDescriptor` / `EUIBackendCapability` / `EUIHostMode` / `IUILayerAware` | 后端契约族：能力位、宿主接入模式与 UI 层下发接缝 |
| `IUIView` / `IUIHost` / `IUIBackend` / `IUIBackendFactory` | 后端视图状态落地、宿主、后端生命周期与工厂 |
| `EUIBackendCapability` | 后端能力位（Window/Text/Image/Button/Input/List/DragDrop/Tooltip/KeyboardNavigation/GamepadNavigation/SafeArea/Transition/Pooling/Diagnostics） |
| `EUIHostMode` | 宿主接入模式：`OwnRoot` 自带相机与 Canvas 根、`SharedRoot` 挂合成根、`Overlay` 只叠渲染不参与拾取 |
| `UIDepth` | 深度合成口径：逻辑深度 = 层级 × 2000 + 层内序 × 100（`LAYER_DEEP`/`WINDOW_DEEP`，与旧版同值） |
| `UIException` | UI 异常：携带 `EUIErrorCode`，仅同步路径与非法迁移使用 |
| `IBindingScope` | 绑定作用域契约：聚合绑定生命周期，由窗口 Core 统一释放 |
| `IUIWindowLifecycle` | 窗口生命周期契约：`OnViewReady`/`OnDataFill`/`OnOpened`/`OnClosing`/`OnParked`/`OnDestroyed`/`OnOpenFailed`，Core 经接口唯一派发，顺序见〈窗口生命周期〉 |
| `IUIWindowBinding` | 响应式绑定窗口契约：`BindView(view, scope)`，仅实现的窗口才创建 `BindingContext`；静态填充用 `OnDataFill`，不改本契约 |

### Core（`Moirai.Atropos.UI.Core`）

| 类型 | 说明 |
|---------|------|
| `UIWindowRegistry` | 零反射窗口注册表（编译期工厂，重复登记 fail-fast）；创建窗口时按类型名初始化身份，开窗协调器可携带实际资产位置重写 |
| `UIRouteRegistry` | 路由注册表（`UIRouteCodegen` 登记） |
| `UIWindowLedger` | 共享窗口栈（层级稳定插入）+ 停放表 + 交互态重算；栈变更同步后端视图深度与交互态 |
| `UIInteractionLease` | 模态压制租约 |
| `UIOpenCoordinator` / `UICloseCoordinator` | 开/关窗主干：能力校验前置、失败回滚、诊断计数、停放复用 |
| `UINavigationService` | 页面导航（Push/Replace/Back/Reset + 代次取消）；`Depth`/`Contains(handle)` 查询 |
| `IUIPageSource<TItem>` | 分页数据源契约：`LoadPageAsync(cursor, pageSize, ct)` 返回 `UIPageResult<TItem>`；首屏游标为 `null`，`HasMore` 为假后不再请求 |
| `UIBackendCatalog` / `UIBackendResolver` | 公开后端目录（自注册）与能力解析器 |
| `UIFocusCoordinator` / `UIInputCoordinator` | 焦点协调：焦点目标必须声明所属窗口，输入只投递给顶层可交互窗口的焦点 |
| `UIDiagnostics` | 诊断计数与最近错误；开发构建另持有有界事件环（`EVENT_CAPACITY = 32`，新事件在前） |
| `UISnapshot` / `UIWindowSnapshot` / `UIDiagnosticsSnapshot` / `UIDiagnosticEvent` | 只读诊断快照：窗口（身份/状态/层级/深度/停放剩余/导航归属/绑定）、导航/Loading/Toast/栈顶/模态/焦点、计数与事件 |
| `IUINavigationOpener` | 导航开窗缝：导航经服务本体开/关窗 |

### Runtime（`Moirai.Atropos.UI.Runtime`）

| 类型 | 说明 |
|---------|------|
| `DefaultUIBackend` | 服务后端（`ServiceBase` + `IUIService` + `IServiceTickable`）：开/关窗、查询、系统返回、导航、诊断、后端生命周期 |
| `UIService` | internal 注册描述符（`static partial class`，`Moirai.Atropos.UI`）；用户面为 `GameApp.UI`（`IUIService`），未就绪/关停中抛 `InvalidOperationException` |
| `UIServiceBuilder` | 组装构建器：`WithUGUI()`/`WithUITK()`/`WithBackend(factory)`/`WithFakeBackend(capabilities)`/`WithSettings(settings)`/`WithEnabledHandlers(handlers)`/`WithDefaultBackendId(id)`/`WithBindingScopeFactory(factory)`/`WithCollectionDispatcher(dispatcher)` → `Build()` |
| `UIBackendRegistration` | 可序列化的「启用哪支后端」配置项（内置 `UGUIBackendRegistration`（含 `HostMode`）/`UITKBackendRegistration`，插件各自提供具体子类）：封装 `BackendId` / `Descriptor` / `CreateFactory()` / `CreateCollectionDispatcher()`；由 `UIServiceSettings.EnabledHandlers` 消费，**首项即默认后端** |
| `UIServiceSettings` | 框架配置资产（`FrameworkSettings<UIServiceSettings>`，统一由 `Assets/Settings/Framework/Resources/UIServiceSettings.asset` 加载）：启用清单（同一后端标识至多一项，重复项装配时抬错；编辑器新增菜单不提供已在清单中的类型）、内置资源窗父目录、统一 UI 层（`UILayer`，默认 UI(5)）；不另设默认后端字段 |
| `UIFakeBackend` / `UIFakeBackendFactory` / `UIFakeView` | 假后端测试替身：可注入能力矩阵与装载失败 |

#### 过渡（契约在内核，实现不入框架）

开/关窗过渡的**契约**在 Core：`IUITransition`（`Play(open, ct)` / `Snap(open)`）与 `IUITransitionProvider`（窗口实现它即启用过渡，不实现即瞬时档）。契约后端无关，协调器只按接口探测。

**框架不自带过渡实现**。预设档、缓动编排、预制体组件属项目侧选择（且强依赖具体后端：UGUI 用 `RectTransform`+`CanvasGroup`，UITK 用 `style.opacity/translate/scale`，FairyGUI 用 `GObject.alpha/xy/scale`）。

参考实现见示例包：`Samples~/UITransitionPreset/`（UGUI 版，含档位表与换后端的改写要点）。导入方式见该目录 `README.md`。

#### 列表（`Moirai.Atropos.UI.Lists`）

| 类型 | 说明 |
|---------|------|
| `UIListDataController<TItem>` | 列表数据控制器：`RefreshAsync` 推进数据版本并取消旧请求，`LoadMoreAsync` 按游标串行并跨页去重（稳定键），`RetryAsync` 按当前状态重试；状态经 `onStateChanged` 发布，`Dispose` 取消全部分页请求 |
| `UIListDefaults` | 列表共享缺省值（`DEFAULT_TEMPLATE_ID`），数据层与各后端视图同源 |

### UGUI（`Moirai.Atropos.UI.UGUI`）

| 类型 | 说明 |
|---------|------|
| `UGUIBackend` / `UGUIBackendDescriptor` / `UGUIBackendFactory` | 内置 UGUI 后端（标识 `ugui`，全量能力矩阵）；默认 `Auto`：按 `UIRootBinding` 三档解析 UI 根并认领其下 `Canvas` 与相机，根下无画布时在根之下自建 |
| `UGUIHost` | 独立宿主：`Auto` 认领 UI 根下画布，`OwnRoot` 自建 Canvas/Camera/Raycaster/安全区 |
| `UGUIView` | 视图状态落地：可见性 → 根节点 + Canvas 启用态，深度 → `sortingOrder`，可交互 → Raycaster + CanvasGroup |
| `UIBindComponent` | 绑定组件基座：生成 Binder 派生它；Widget 根节点以此识别 |
| `UGUIControlAdapterFactory` | 控件适配器工厂：`TryCreate(component, out adapter)` 把 `Text/Image/Button/InputField/UGUIListView` 适配为控件契约 |
| `UGUIListView` | 列表控件：缺省保持数量水位 + 项容器占位语义；`Virtualize = true` 时提供多模板、网格列数、可变行高、可见区间回收、状态视图与底部预取加载（`onLoadMoreRequested`） |
| `UGUICollectionBindDispatcher` | 集合绑定增量落地器 |
| `UIRootBinding` | UI 根绑定（`Moirai.Atropos.UI`）：挂上即声明「后端往这里编组」，胜出者跨场景存活；`TryResolve` 只查不建、`ResolveOrCreate` 带兜底新建、`FindInRoot<T>` 取根下画布/EventSystem |

### UITK（`Moirai.Atropos.UI.UITK`）

| 类型 | 说明 |
|---------|------|
| `UITKBackend` / `UITKBackendDescriptor` / `UITKBackendFactory` / `UITKBackendRegistration` | 内置 UIToolkit 后端（标识 `uitk`；窗口/文本/图片/按钮/输入/列表/安全区）；共享 `PanelSettings` 由 handler 配置（编辑器下为空或缺少主题样式表时自动在 `Assets/Settings/UITK` 生成并回写），层由服务级 `UILayer` 统一下发 |
| `UITKHost` | 独立宿主：自建 `UIDocument` + `PanelSettings`；UXML 经 `Resources` 或 `AssetService` 装载 |
| `UITKView` | 视图状态落地：显隐、深度（`sortingOrder`）、交互拾取、停放与销毁 |
| `UITKTextView` / `UITKImageView` / `UITKButtonView` / `UITKInputView` | UITK 元素到控件契约的桥接 |
| `UITKListView` | 列表桥：封装原生 `ListView` 虚拟化，支持多模板、网格行分组（`Columns`）、状态视图与增量落地；`Virtualize = false` 保持旧水位语义 |
| `UXMLCollector`（`Moirai.Atropos.UI.UITK.Editor`） | 按元素名与类型收集可绑定元素，与 UGUI 生成工作流共用 `UIBindData` 形状 |

### Binding（`Moirai.Atropos.UI.Binding`）

| 类型 | 说明 |
|---------|------|
| `ViewModelBase` | ViewModel 三段生命周期：`Activate`/`Deactivate`/`Dispose` |
| `ObservableProperty<T>` | 可观察属性：等值去重、泛型直传零装箱、订阅句柄幂等 Dispose；通知逆序执行，订阅者可自摘除 |
| `ObservableList<T>` | 可观察集合：IList 标准操作 + `AddRange`/`Move`；结构化 `CollectionChange<T>` 增量（Add/Remove/Replace/Move/Clear），批量快照复用池化 List |
| `IUICommand` / `UICommand` / `AsyncUICommand` | 命令契约与两实现：同步命令门卫检查（`IsEnabled` + `CanExecute` 门卫）；异步命令防重入、`Cancel()`、运行态参与可用性 |
| `BindingContext` | 绑定上下文（生产 `IBindingScope`）：属性/命令/集合绑定入口，随窗口打开创建、关闭/停放成对解绑；Dispose 幂等 |
| `IBindingConverter<TSource,TTarget>` | 强类型转换器：源与目标类型不同时的转换管线 |
| `BindingAccessorCache<TSource,TValue>` | 动态访问器显式登记缓存（IL2CPP 安全） |
| `BindAttribute` / `CommandAttribute` / `CollectionBindAttribute` / `ViewModelAttribute` | 绑定声明特性族 |
| `BindingMode` | `OneWay`（VM→视图）/ `OneTime`（仅绑定时写一次）/ `TwoWay`（输入写回）/ `OneWayToSource`（仅输入写回） |
| `UIBindingDiagnostics` | 绑定诊断计数：属性/命令/集合绑定、集合增量与解绑计数 |

## 快速上手

### 1. 组装 UI 服务

框架按 `UIServiceSettings` 预热装配（与其他内置服务一致）：描述符宿主自动纳入 `BuiltinServiceRegistration`，组合根的 `RegisterAll` 构建并注册 `App` 作用域的 `IUIService`；预热未覆盖的场合（隔离世界、直接 new 的部件）经 `GameApp.UI` 访问会抛 `InvalidOperationException`（不懒装配），隔离世界经世界实例解析。

```csharp
using Moirai.Atropos.UI;

// 正常用法：用户面入口 GameApp.UI（未就绪/关停中抛 InvalidOperationException，容错读走 TryGet）
await GameApp.UI.OpenAsync<SettingsWindow, object>("settings", null);
GameApp.UI.Close("settings");

// 测试 / Mod 注入：换默认世界 App 绑定（internal 接缝，生产程序集不得调用）
GameServices.SetAppServiceForTests(typeof(IUIService), customService);   // 测试/MOD 注入
```

隔离测试仍可独立构建，不触碰全局装配：

```csharp
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Runtime;

var service = new UIServiceBuilder()
    .WithUGUI()                                  // 直登内置 UGUI 后端
    .Build();
```

- `WithBackend(IUIBackendFactory)`：登记任意后端（含第三方）。
- `WithFakeBackend(EUIBackendCapability)`：登记测试替身后端，可注入能力矩阵与装载失败。
- `WithDefaultBackendId(string)`：仅供隔离测试/代码装配显式覆盖默认后端；配置路径不设该字段，默认后端取 `m_EnabledHandlers` 首项。
- `WithCollectionDispatcher(dispatcher)`：仅供隔离测试/代码装配显式覆盖集合落地器；配置路径的落地器由启用清单中的 `UIBackendRegistration.CreateCollectionDispatcher()` 提供，宿主不再关心具体后端。
- 后端启用清单为空、含空项或重复标识时构建当场抬错；后端初始化失败返回 `BackendUnavailable` 并关停失败实例。

### 2. 定义窗口

```csharp
using Moirai.Atropos.UI.Contracts;

[Window(EUILayer.UI, fullScreen: false, cacheTimeToDestroy: -1f)]
public sealed class SettingsWindow : UIWindow
{
    // 声明必需的后端能力；缺省无必需。
    // public override EUIBackendCapability RequiredCapabilities => EUIBackendCapability.Tooltip;
}
```

`[Window]` 窗口类必标，由 `UIWindowCodegen` 编译期登记进 `UIWindowRegistry`。特性参数：`windowLayer` 层级、`fromResources` 内置资源档、`fullScreen` 全屏（隐藏其他同层级弹窗）、`modal` 模态档、`cacheTimeToDestroy` 停放档（0 = 不缓存，大于 0 = 停放转销毁秒数，小于 0 = 永久停放）。

### 3. 开窗

```csharp
var ct = this.GetCancellationTokenOnDestroy();   // 或任一 CancellationToken

// 类型化开窗：结构化结果，预期失败不抛异常。
UIOpenResult result = await service.OpenAsync<SettingsWindow, UIEmptyArgs>(
    "settings", default, default, ct);

if (result.IsSuccess
    && result.TryGetWindow<SettingsWindow>(out var window))
{
    UIWindowHandle handle = result.WindowHandle;   // (Id, Generation) 双字段
}
else
{
    EUIErrorCode code = result.ErrorCode;   // InvalidRequest / BackendUnavailable /
                                            // BackendCapabilityMissing / ViewAssetMissing / LoadFailed ...
}
```

窗口标识（`windowId`）用于栈内查重与资产地址换算：`fromResources` 档按 `UIServiceSettings.ResourcesFolder` 拼接，其余经 `GameApp.ConfigTable.GetUIWindowLocation` 解析（解析为空时回退窗口类型名）。栈内已有同名窗口时只覆盖载荷不重走装载。

开窗只走异步路径：同步方法已下线；已缓存/永久停放窗口经 `OpenAsync` 同步完成（UniTask 同步完成路径不分配状态机）。

### 4. 关窗与查询

```csharp
await service.CloseAsync(handle, default, ct);     // 永久停放档保留实例，重开零装载
await this.CloseSelfAsync();                       // 窗口内自助关闭（UIWindowExtensions）

bool exists = service.HasWindow("settings");
UIWindow found = service.GetWindow("settings");
UIWindow top = service.GetTopWindow();
UIWindow modal = service.CurrentModal;
```

### 5. 系统返回

```csharp
// 输入层每帧调用一次；优先关闭顶层非路由模态窗，其次导航 Back，空栈返回假。
if (Input.GetKeyDown(KeyCode.Escape))
{
    service.HandleSystemBack();
}
```

### 6. 页面导航

```csharp
UINavigationService navigation = service.Navigation;

await navigation.PushAsync<MainPage, UIEmptyArgs>(default, ct);        // 历史入栈
await navigation.PushAsync<DetailPage, DetailArgs>(args, ct);
await navigation.BackAsync(ct);                                       // 关当前页回上一页
await navigation.ResetAsync<MainPage, UIEmptyArgs>(default, ct);      // 清历史开根页
```

每次导航递增代次：被后续导航取代的在途操作回滚并返回 `Cancelled`。结果为 `UINavigationResult`（`Success`/`OpenFailed`/`Cancelled`/`NotFound`/`GuardRejected`）。

### 7. 动态路由

```csharp
[Route("inventory", typeof(InventoryWindow), null, typeof(InventoryArgs))]
public sealed class InventoryWindow : UIWindow { }

// 由路由标识开窗（UIRouteCodegen 编译期登记，运行期查表，不做字符串反射解析）。
await service.OpenAsync(new UIOpenRequest<InventoryArgs>("inventory", null, args), ct);
```

参数类型必须实现 `IUIParameterSet`，路由参数类型与显式后端不匹配会被拒绝。

### 8. 跨模块查询（`IUIService` 实例）

非 UI 组件统一经 `GameApp.UI`（或注入的 `IUIService`）取入口；生命周期回调等早于组合根/晚于关停的边界先经 `GameApp.TryGet<IUIService>` 判空：

```csharp
bool blocked = GameApp.UI.IsInteractionBlockedByModal;   // 全局压制位或模态遮挡
bool canInteract = GameApp.UI.IsUIObjectInteractable(gameObject);   // 逐对象交互资格（模态窗自身豁免）
GameApp.UI.CloseAll();                                   // 关闭全部窗口（含停放）
GameApp.UI.Close("settings");                            // 按标识异步关窗
Camera uiCam = (ui as UIService)?.UICamera;      // UI 专用相机；后端不提供时为空
```

## 进阶用法

### 窗口生命周期

```text
Loading -> Ready -> Opening -> Opened -> Closing -> Parked / Destroyed
        \-> Failed / Cancelled（终态无出边）
```

- `UIWindowRuntimeState` 为引用类型：经 `UIWindow.Runtime` 原位迁移，非法迁移抛 `UIException(InvalidRequest)` 且不改当前状态。
- 开窗主干（`UIOpenCoordinator`）：复用栈内/停放窗口 → 能力校验（`UIWindow.RequiredCapabilities` × 后端能力矩阵）→ 构造（注册表零反射工厂优先，未登记回退编译期 `new TWindow()`）→ 压栈 → 后端装载 → Ready→Opening→Opened。
- 关窗主干（`UICloseCoordinator`）：`CacheTimeToDestroy < 0`（永久停放档）走 `Closing→Parked` + 视图停放，保留窗口与视图实例；其余销毁。
- 失败回滚：出栈、销毁视图、状态落 `Failed`、诊断计数；预期失败一律结构化错误码，不抛异常。开窗失败覆盖 Ready/Opening/Opened，取消独立落 `Cancelled`；关闭与失败钩子异常隔离并计入 `HookFailureCount`。
- 停放复用先校验后端能力再移除缓存实例，能力不足不再泄漏隐藏视图；开窗创建绑定作用域，停放/销毁/失败先释放作用域再调用窗口清理钩子。

**生命周期钩子派发顺序**（`IUIWindowLifecycle`，Core 经接口唯一派发）：

| 钩子 | 时机 | 首装 | 复用 | 用途 |
|------|------|------|------|------|
| `OnViewReady(view)` | 后端视图装载完成、绑定作用域创建前 | ✓ | — | 取 Binder、缓存控件引用等一次性初始化 |
| `BindView(view, scope)` | 绑定作用域建立后、开窗过渡前 | ✓ | ✓ | 仅 `IUIWindowBinding` 窗口：建立 ViewModel 响应式绑定，用 `scope` |
| `OnDataFill()` | 与 `BindView` 同批次、开窗过渡前 | ✓ | ✓ | 所有窗口无条件派发：静态数据读取与填充 |
| `OnOpened()` | 开窗过渡完成 / 停放复用后 | ✓ | ✓ | 事件注册、按钮绑定等打开态逻辑 |
| `OnClosing` / `OnParked` / `OnDestroyed` / `OnOpenFailed` | 关闭 / 停放 / 销毁 / 开窗失败 | — | — | 成对退订与资源释放 |

**数据填充范式分工**：窗口按数据性质选择钩子，避免重复与标志位防重——

- **响应式 MVVM**：实现 `IUIWindowBinding`，在 `BindView` 用 `scope` 建立 ViewModel 绑定（框架创建 `BindingContext`，停放/销毁成对释放）。
- **静态填充（轻量中介/MVP/MVC）**：覆写 `OnDataFill`，在其中读取并填充数据（Widget 的 `SetArgs`/`Load`、`OnRefresh` 等）。此钩子不要求绑定契约、不创建 `BindingContext`，因为只需一次开窗早期的填充时机；首装与复用统一触发，无需在 `OnViewReady`/`OnOpened` 两处各写一遍。
- **纯事件接线/常驻窗口**：`OnViewReady` 取 Binder，`OnOpened` 注册事件；无动态数据可填时不覆写 `OnDataFill`。

> 数据填充应放在 `OnDataFill`（或响应式绑定的 `BindView`）而非 `OnOpened`：后者在开窗过渡完成之后，过渡期间会显示空白/模板占位文本。

### 层级、模态与交互压制

- 层级（`EUILayer`）：`Bottom`（HUD，非模态）、`UI`（全屏，模态）、`Popup`（非全屏，模态）、`Tips`（Tooltip，非模态）、`System`（系统级，模态）。
- 模态档（`EUIModal`）：`Modal`/`NonModal` 直接生效；`Inherit` 按层级派生（UI/Popup/System 为模态层）。
- 交互策略：自顶向下「上方存在模态即压制」；每次栈变动后重算并同步模态租约持有者与后端级压制位（模态位经 `IInputService.SetUIModal` 直连，不置 `PreventInteractionUI`）。
- `UIInteractionLease` 只管压制纪律（持有者/释放权）：模态总是取得并取代；非模态不抢占在持模态；只有持有者能释放（陈旧句柄释放被拒）。
- 系统返回：先关顶层非路由模态（导航历史判定），再导航 Back；空栈返回假。

### 深度合成

深度由 Core 分配逻辑值：`UIDepth.Compose(layer, orderInLayer)` = 层级 × 2000 + 层内序 × 100，UGUI 落地为视图 Canvas `sortingOrder`（`overrideSorting`）。数值空间与旧版一致，业务侧已按该空间设定的转场/特效 `sortingOrder` 不需改动。后端可用窗口深度档（100）在同段内为自己的子元素再分段。

### 多后端与混用

- `UIBackendCatalog` 公开自注册：第三方后端无需改动框架即可登记；不传工厂时 `UIService` 按初始化优先级升序消费目录。
- 解析失败不创建实例：空 Id → `InvalidRequest`、未注册 → `BackendUnavailable`、能力缺失 → `BackendCapabilityMissing`。
- 每后端独立拥有 Host/Camera/Stage/输入拾取/安全区/关停；Core 只消费统一命中结果。多后端共存时必须只有一支 `OwnRoot`（自动升格为合成根），其余 `SharedRoot`（挂合成根）或 `Overlay`（只叠渲染，不受模态压制）。
- UI 根解析三档（`UIRootBinding`）：已挂绑定组件的根 → 已加载场景里名为 `UIRoot` 的**激活**根物体（就地补挂组件并登记） → 自建兜底根。胜出者整物体 `DontDestroyOnLoad`（含场景里放的根），其下宿主/安全区/文档壳随根跨场景存活；第二个根只报警不认领、也不销毁——宿主视图靠显式销毁摘账。按名档只在播放态参与，编辑模式不把场景同名物体当运行期依赖。
- UGUI 默认 `Auto`：认领 UI 根**向下找**到的 `Canvas` 与相机（3D UI/统一缩放/拾取配置随场景走，无需连线），根下无画布时在根之下自建；`OwnRoot` 完全不碰 UI 根。EventSystem 同样先取 UI 根下的实例再回退场景全局。`UGUIBackendRegistration` 的 `HostMode` 可显式覆盖。
- 所有 UI 对象统一使用 `UIServiceSettings.UILayer`（默认 `UI(5)`，须被 UI 相机 `cullingMask` 包含）：UGUI 视图加载时递归设置宿主画布/安全区/视图预制体到该层，UITK 宿主根与文档壳同样使用；后端实现 `IUILayerAware` 即可接收服务级层下发。UI 根物体自身的层不参与渲染判定，不参与统一。
- FairyGUI 后端经 Framework Package Manager 从 `com.moirai.framework.plugin` 插件仓库安装（`ui-fairygui`）：以全局 `GRoot`/`Stage` 为宿主，`Auto` 下把 Stage 挂到解析出的 UI 根下统一编组（`OwnRoot` 保持全局根不挂）；视图按 `包路径#组件名` 从 `UIPackage` 装载；UIToolkit 已随框架内置，其宿主根同样挂 UI 根。

### MVVM 绑定

```csharp
// ViewModel：可观察属性 + 命令
public sealed class PlayerViewModel : ViewModelBase
{
    public ObservableProperty<string> Name = new ObservableProperty<string>("hero");
    public ObservableList<int> Items = new ObservableList<int>();
    public UICommand UseItem;

    public PlayerViewModel()
    {
        var allowed = true;
        UseItem = new UICommand(() => { }, () => allowed);
    }
}

// 视图：控件契约字段 + 绑定特性
[ViewModel(typeof(PlayerViewModel))]
public partial class PlayerHudView : UIWindow
{
    [Bind("Name")]
    public ITextView NameLabel;

    [Command("UseItem")]
    public IButtonView UseButton;

    [CollectionBind("Items")]
    public IListView ItemsView;
}
```

- 绑定字段为**控件契约接口类型**（`Moirai.Atropos.UI.Controls`）：`ITextView`/`IImageView`/`IButtonView`/`IInputView`/`IListView`。
- `[ViewModel]` 可与绑定成员分开写在不同 partial 声明中；生成器从绑定成员声明触发并按类型去重。
- `UIBindingCodegen`（Roslyn 分析器）对带 `[ViewModel]` 的类生成四段入口：

```csharp
view.BindProperties(context, viewModel);   // 绑定即写初值，源变化增量写
view.BindCommands(context, viewModel);     // 绑定即应用 CanExecute，变化增量应用
view.BindCollections(context, viewModel);  // 结构化变更增量转发
view.UnbindAll(context);                   // = context.Dispose()
```

- `BindingContext` 随窗口打开创建、关闭/停放成对解绑；Dispose 幂等。
- 集合绑定在视图上生成转发事件 `on{成员名}Changed`（如 `onItemsViewChanged`），按 `CollectionChange<TItem>` 发布结构化增量；`UnbindAll` 后不再转发。
- `AsyncUICommand`：防重入、`Cancel()`、运行态参与 `CanExecute` 并触发 `CanExecuteChanged`；命令另有启用/停用门卫（`UICommand.SetEnabled`）。
- `IBindingConverter<TSource,TTarget>` 允许源与目标类型不同（经 `BindAttribute.ConverterType` 声明）；生成器走强类型双值重载，稳态更新不装箱。
- `Localized`：仅支持 OneWay/OneTime 且源与目标都为字符串；生产 `BindingContext` 默认接入 Moirai 本地化服务。
- 动态访问器与 IL2CPP：`BindingAccessorCache<TSource,TValue>.Register` 显式登记强类型访问器，`TryGet` 只查缓存；未登记返回 `EUIErrorCode.DynamicBindingUnavailable`。运行期不做反射、表达式树、字符串路径解析或 `Activator`。

### Prefab 一键生成工作流

#### 节点命名约定

| 节点名 | 生成字段 | 契约 |
|---|---|---|
| `Text@Name` | `NameLabel` | `ITextView` |
| `Image@Icon` | `IconImage` | `IImageView` |
| `Button@Submit` | `SubmitButton` | `IButtonView` |
| `Input@Title` | `TitleInput` | `IInputView` |
| `List@Items` | `ItemsList` | `IListView` |
| `ButtonCom@Tab0` / `Tab1` | `TabButtons`（按尾号排序数组合并） | `IButtonView[]` |
| `ProbeWidget@Slot` | `SlotWidget`（具体 Widget 类型引用，要求节点挂 `UIBindComponent` 派生组件） | Widget 类型 |
| `Widget@Slot` | 无组件时不产出，**内部停止递归** | — |

Kind 命中但节点缺对应组件 → 该节点跳过；未知 Kind → 跳过（递归继续）。数组节点按「Kind + `Com` 后缀 + `@基名尾号`」识别（如 `TextCom@Title0/Title1` → `TitleLabels`），子层级不再递归。

#### 生成与刷新

选中 Prefab 资产、Prefab 模式的内容根或场景实例根 → 菜单 **GameObject/UI Binding/Generate or Refresh**：

- 生成 `<ViewName>Binder.g.cs` 到生成配置的 `GenerateHolderCodePath`（不是 Prefab 目录）：partial 类（派生 `UIBindComponent`）+ 具体组件 `SerializeField`（`m_` 字段 + 公共访问器）+ 契约字段 + `Awake` 适配器初始化（`EmitControlContracts` 关闭时只剩字段与原始访问器）。
- **前置条件**：Prefab 路径必须命中 `UIBindGeneratorSettings.UIScriptGenerateConfigs` 的 `UIPrefabRootPath`（最长前缀匹配）；未命中则拒绝生成；命名空间取命中配置的 `NameSpace`。
- 生成文件以 `.g.cs` 结尾，表示由生成器产出、不要手动修改；**刷新只覆盖 `<ViewName>Binder.g.cs`**——窗口逻辑写在窗口文件中，永不丢失；需要手写声明式绑定或额外成员时，放同名 partial 的独立 `.cs` 文件（如 `<ViewName>Binder.cs`），不要写进生成的 `.g.cs`。
- `[ViewModel(typeof(...))]` 由用户补在同名 partial 类上；补齐后 `UIBindingCodegen` 编译期产出四段绑定入口。
- 脚本重载后自动把 Binder 挂到目标根节点，并按节点序号回写单控件、数组与 Widget 序列化引用；重复刷新不会重复挂载。
- 生成前经 `UIBindingValidator` 校验类名、输出目录、重复字段、缺失序列化类型、空来源与数组空元素。

#### 发射核心与宿主扩展

- Binder 由单一发射器产出（`UIBinderEmitter`）：字段、访问器、契约成员与 `Awake` 适配器初始化形状固定，文件头与版式沿用旧模板（`<auto-generated>` 横幅、`[DisallowMultipleComponent]`、`#region 变量 [VARIABLES]`、字段间空行、Tab 缩进）；旧脚本生成器已下线。
- 控件契约受 `UIBindGeneratorSettings.EmitControlContracts`（默认开）控制：关闭后 Binder 只含序列化组件字段与原始访问器，交互由宿主代码管理；生成器不内置绑定特性表，`[Bind]/[Command]` 需宿主经 `UIBinderEmitOptions.AttributeLineResolver` 自行追加。
- 节点收集由 `UIViewBindCollector` 完成：元素前缀、分隔符、排除词与数组规则均读生成设置；字段名与类名经 `IdentifierFormatter` 生成（默认实现内置）。
- 输出按字段名稳定排序，重复生成字节一致；写入统一 UTF-8 无 BOM。
- 控件适配器映射外置在 `UIBindGeneratorSettings`：框架内置 `Text`/`TextMeshProUGUI`/`Button`/`InputField`/`TMP_InputField`；项目自定义控件在「宿主控件适配器」表里追加「组件类型名 → 适配器类型全名」（设置 `Reset` 自带两条示例），未映射的组件只生成原始字段（契约成员留空）并在生成时告警。

#### 多实例与 Widget

- Binder 字段为**控件契约接口类型**：多实例回绑只需把各实例的组件经 `UGUIControlAdapterFactory.TryCreate` 接入各自 `BindingContext`。
- Widget 根节点（`Widget` 或以 `Widget` 结尾的 Kind）外层视图不递归收集；子 Widget 自建 Binder 与 `BindingContext`。
- **后端支持**：UGUI、UITK、FairyGUI 三后端均实现 `IUIWidgetHost`；槽位类型分别为 `Transform`、`VisualElement`、`GComponent`，缺失槽位抛 `InvalidRequest`。

#### UGUI 适配细节

- `UGUITextView.SetText` 等值跳过写入；`UGUIInputView.Value` 视图侧写入不触发值变更回调。
- `UGUIListView`：数量水位 + 项容器占位（虚拟化与数据由 DataDisplay 承担）。
- 集合绑定增量经 `UGUICollectionBindDispatcher` 落地；未注入落地器时集合绑定走水位回退。

### 业务列表（数据层 + 三后端虚拟化）

列表分两层：**数据层**（`Moirai.Atropos.UI.Lists`，后端无关）与**视图层**（各后端列表控件）。业务实现 `IUIPageSource<TItem>`，控制器负责分页时序、稳定键去重与版本丢弃，视图只按索引取模板并绑定。

```csharp
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Lists;
using Moirai.Atropos.UI.UGUI.Controls;

// 1) 数据：稳定键必填；模板标识为空时走默认模板。
public sealed class ItemData : IUIListItem
{
    public string ItemId { get; }
    public string TemplateId => "wide";
}

// 2) 数据源：首屏 cursor 为 null，HasMore 为假后不再请求。
//    public UniTask<UIPageResult<ItemData>> LoadPageAsync(string cursor, int pageSize, CancellationToken ct)

// 3) 接线：控制器驱动数据，落地器把增量写进列表。
var dispatcher = new UIListViewBindDispatcher();
var controller = new UIListDataController<ItemData>(pageSource, pageSize: 20);
var list = ItemsList;                                       // Binder 槽位或 GetComponent<UGUIListView>()

list.Virtualize = true;                                     // 缺省为假，保持旧水位语义
list.TemplateSelector = controller.GetTemplateId;           // 多模板
list.ItemBinder = (index, item) =>
{
    var token = controller.GetToken(index);                 // 绑定瞬间签发，异步回包后校验
    _ = token;                                              // controller.IsTokenCurrent(token) 为假即丢弃
};
list.onLoadMoreRequested += () => controller.LoadMoreAsync().Forget();
controller.onStateChanged += list.SetState;                 // 状态视图
controller.Items.onCollectionChanged += change => dispatcher.Apply(list, controller.Items, change);

await controller.RefreshAsync(ct);
dispatcher.Reset(list, controller.Items);
```

- 虚拟化几何：内容节点锚点左上（`anchorMin/Max = (0,1)`、`pivot = (0,1)`）且不挂 `LayoutGroup`/`ContentSizeFitter`；`ItemSize`/`Spacing` 定格单元格，`Columns` 切网格，单列时 `ItemHeightProvider` 支持可变行高（多列忽略）。
- 回收与池化：`RegisterTemplate(templateId, factory)` 按模板分桶回收；另注册 `ObjectPoolSource` 且设置 `ObjectPool` 时优先走 `IObjectPoolService`（Spawn/Despawn）。
- 增量：`UIListViewBindDispatcher`（UGUI 侧类型 `UGUICollectionBindDispatcher` 继承它）对 `IUIListViewVirtualization` 下发结构化变更（Add/Remove/Replace/Move/Clear），局部刷新不重置滚动位置；未实现时回退 `IListView.SetItemCount`。
- 加载更多：可见末行进入末尾 `PrefetchRowThreshold` 行（默认 2）时触发一次 `onLoadMoreRequested`，数据追加离开范围后重新武装；无法解析可见高度时不触发。是否在页面失活时暂停加载由业务决定。
- 状态视图：`SetStateView(EUIListState, GameObject)` 登记，`SetState` 互斥切换；状态含 `Empty`/`InitialLoading`/`Loaded`/`LoadingMore`/`LoadMoreError`/`Error`/`NoMoreData`。
- 迟到结果：条目令牌 = 代次 + 索引 + 稳定键；任何集合变更或刷新推进代次，`IsTokenCurrent` 随之为假，回收槽位不会被旧图片/旧请求覆盖。
- 销毁：`Dispose()` 取消刷新与全部在途分页并清空集合；旧页回包按版本丢弃。

**三后端能力矩阵**

| 能力 | UGUI `UGUIListView` | UITK `UITKListView` | FairyGUI `FairyGUIListView` |
|---|---|---|---|
| 稳定键/多模板/增量/回收 | 完整支持（模板分桶 + 对象池优先） | 支持（`RegisterTemplate` + 原生 ListView 回收） | 支持（模板标识 → 资源 URL，GList 虚拟列表回收） |
| 网格 | `Columns` 任意列 | `Columns` 按行分组（一个 ListView 项 = 一行） | `Columns` 映射 `FlowHorizontal + columnCount` |
| 可变行高 | 支持（单列 `ItemHeightProvider`） | 不支持（固定 `ItemHeight`） | 不提供框架行高提供器（条目尺寸取模板资源） |
| 分页/加载更多/状态视图 | 完整（含底部预取） | 支持按钮刷新与状态视图；加载更多由业务在滚动回调/命令中调用 | 同左 |
| 拖拽排序/下拉刷新 | 支持（拖拽组件 + 下拉组件） | 暂未提供 | 暂未提供 |

- **UGUI 拖拽排序**：`UGUIListDragReorder` 挂在 `ScrollRect` 节点（与 ScrollRect 并列，普通滚动仍归 ScrollRect）。长按 `LongPressSeconds` 进入拖拽：被拖条目随指针、`DropIndicator` 标出插入行、靠近视口上下边 `AutoScrollEdge` 时按 `AutoScrollSpeed` 自动滚动；松手经 `IUIListReorderHandler.CanReorder` 裁决，允许才发 `onReorderCommitted`（业务在该回调里 `ObservableList.Move`，只产生一次数据变更），拒绝/异常/取消/组件停用/窗口失活均回滚并清理。
- **UGUI 下拉刷新**：`UGUIListPullRefresh` 挂在同一节点。仅当列表在顶部且首次拖动向下时接管：按 `Resistance` 阻尼下拉、距离经 `onPullChanged` 交业务做视觉，松手超过 `PullThreshold` 发 `onRefreshRequested` 并归位；向其他方向拖动、停用与销毁均归位并交还滚动。

- **UITK**：`new UITKListView(listView) { Virtualize = true, ItemHeight = 40f, Columns = 1 }`，配 `RegisterTemplate(id, factoryOrUxml)`、`TemplateSelector`、`ItemBinder(index, cell)` 与 `SetStateView(state, element)`；`Virtualize = false` 保持旧水位语义（不接管 `makeItem`）。
- **FairyGUI**：`new FairyGUIListView(gList)`（默认虚拟列表），配 `RegisterTemplate(id, "ui://Package/Component")`、`TemplateSelector`、`ItemBinder(index, gObject)` 与 `SetStateView(state, gObject)`；未注册模板时回退 `GList.defaultItem`，两者皆空抛 `InvalidRequest`。列表必须可滚动（GList 虚拟列表的前置条件）。

### 诊断与错误码

#### 编译期（UIBindingCodegen，Error）

| ID | 触发 | 处置 |
|---|---|---|
| `UIBINDG001` | `[Bind]/[Command]` 目标成员在 ViewModel 上不存在；`[ViewModel]` 缺类型实参 | 校正成员名/补类型 |
| `UIBINDG002` | ViewModel 成员类型与绑定值类型不兼容（如 `ObservableProperty<int>` 绑 `ITextView`(string)） | 对齐值类型或换控件 |
| `UIBINDG003` | `[Command]` 目标不存在或不是 `IUICommand`（含 `UICommand`/`AsyncUICommand`） | 使用命令契约或具体命令类型 |
| `UIBINDG004` | 控件类型不受生成器支持（字段必须为控件契约接口类型） | 字段声明为 `ITextView`/`IImageView`/`IInputView`/`IButtonView`/`IListView` |
| `UIBINDG005` | 绑定模式与控件组合不受支持 | OneWay/OneTime 用于属性控件；TwoWay/OneWayToSource 仅 IInputView |
| `UIBINDG006` | 同一视图成员同时标注多种绑定特性 | 每个视图成员只保留一种绑定特性 |
| `UIBINDG007` | 转换器未实现匹配源/目标类型的 `IBindingConverter<TSource,TTarget>` | 对齐泛型参数或移除转换器 |
| `UIBINDG008` | 转换器缺少公共无参构造 | 补公共无参构造 |
| `UIBINDG009` | 本地化绑定用于非字符串源/目标或双向输入 | 仅对 OneWay/OneTime 且源与目标都为字符串启用 Localized |

窗口/路由生成器形状诊断为 `UIWINDOWGEN001-005`（非窗口派生、抽象、缺无参构造、private 嵌套等）。

#### 特性构造期（ArgumentException 消息）

| 标记 | 触发 |
|---|---|
| `UIBIND001` | `BindAttribute` 属性名为空 |
| `UIBIND002` | `CommandAttribute` 命令名为空 |
| `UIBIND003` | `CollectionBindAttribute` 属性名为空 |
| `UIBIND004` | `ViewModelAttribute` 类型为空 |

#### 运行期

| 错误码/异常 | 触发 | 处置 |
|---|---|---|
| `UIBIND005`（ObjectDisposedException） | 已释放 ViewModel 上执行命令/写绑定 | 生命周期检查 |
| `UIBIND006` | `BindingContext.Bind` 访问器读写委托不齐 | 检查访问器构造 |
| `UIBIND007`（ObjectDisposedException） | 已释放 BindingContext 上新增绑定 | 新窗口新上下文 |
| `EUIErrorCode.DynamicBindingUnavailable` | 访问器未显式登记，运行期不做反射解析 | 用源生成访问器或 `BindingAccessorCache.Register` |
| `UIWINDOWSTATE` | 状态机非法迁移 | 检查生命周期时序 |
| `UIWINDOWREGISTRY` | 窗口登记参数非法/重复 | 生成登记唯一；手写补登查重 |
| `UIROUTE` | 路由登记参数非法/重复 | 校正 `[Route]` 实参 |
| `UIOPEN`/`UICLOSE`/`UISERVICE` | 开关窗结构化失败 | 详见 `UIOpenResult.ErrorCode` |

`UIBindingDiagnostics` 提供属性/命令/集合绑定、集合增量与解绑计数；调试构建读取，发布构建保留计数。

#### 诊断快照与调试面板

`IUIService.CaptureSnapshot()` 返回只读 `UISnapshot`：

| 分组 | 字段 |
|---|---|
| 窗口 | 每个窗口的 `WindowId`/`HandleId`/`Generation`/`State`/`Visible`/`Interactable`/`Depth`/`Layer`/`IsModal`/`IsPersistent`/`IsParked`/`CacheRemainingSeconds`/`InNavigation`/`HasBindingScope`/`AssetLocation` |
| 全局 | 导航深度与当前页、模态、栈顶、焦点窗口、Loading 计数与在屏、Toast 在屏数、累计计数与最近一次开窗失败（`LastErrorCode`/`LastErrorWindowId`） |
| 事件 | 最近 `UIDiagnostics.EVENT_CAPACITY`（32）条开/关/失败/钩子失败/转场超时事件，新事件在前（仅编辑器与开发构建） |

- 游戏内调试器（`DebuggerService` 的 `UI` 页）与编辑器窗口（菜单 `Moirai/UI/UI 诊断`，播放期可用）共用 `UIDiagnosticsDrawer`：逐窗口显示状态与停放剩余，行内 `Close`，以及 `Close All`（`CloseAll`）、`Trim Cache`（`TrimCache`，常驻窗口豁免）、`System Back`（`HandleSystemBack`）——全部走正式 API，不改账本。
- 发布构建保留计数与最近错误，不保留事件环（不做逐窗口字符串拼接与持续分配）。
- 快照不含运行期未持有的字段（后端标识、逐窗口操作版本/租约计数），不伪造。

### 性能门禁

- 目标：预热后的开/关稳态 0 个 `GC.Alloc` 事件（Player 量具 `UIOpenCloseAllocationTests`）；永久停放档窗口重开时**零装载零分配**。
- 热路径纪律：窗口栈插入/查找手写循环（禁 FindIndex lambda 闭包）；句柄查询零装箱；UniTask 同步完成路径零状态机装箱。
- 绑定更新稳态 0 个 `GC.Alloc` 事件，Player 基准相对直接 setter P95 ≤ 1.25 倍；当前 Player 证据与基准校正仍待收口，Editor 读数只作辅助。
- 量具口径：`GC.Alloc` Recorder 采样事件数（官方唯一分配观测通道）；先已知分配校准再测量，采样失效一律 `Assert.Ignore`（**失明不算通过**）。输出形如 `MANAGED_ALLOC,<name>,<iterations>,<events>,<ms>` / `BENCH,<name>,<n>,p95=<ms>`。
- Player 量具：`ui-open-close` 与 `ui-parked-reopen` 断言 0 事件；`ui-navigation` 锁每轮 ≤ 4 事件预算（历史项与结果装箱的有界开销）。权威出口为 L3 `Run all in Player`。
- 采样：`GameProfiler` 在 `UI.Open`/`UI.Close`/`UI.Tick`/`UI.Navigate` 四个固定名字上取样，供 Profiler 与预算对账。
- 构建期校验：`UISettingsBuildValidator` 在出包前核对后端启用清单（空清单/空槽位/重复标识/描述符或工厂抬错）；发布构建默认开严，`MOIRAI_UI_SETTINGS_STRICT` 可显式覆写（1 开 / 0 关）。
- IL2CPP/AOT：`Runtime/link.xml` 对 `Moirai.Atropos` 整体 `preserve="all"`，覆盖后端 Handler、泛型 Args 与源生成工厂的裁剪保留。

## 后续与门禁

**发布门禁（阻塞发版，不阻塞开发主线）**

- L3 `Run all in Player` 未跑（需 IL2CPP 出包）：0-GC 量具 `ui-open-close`/`ui-parked-reopen`/`ui-navigation` 以 Player 为准。
- 真机/设备级性能基线（开/关窗耗时、`Tick` 耗时、万条列表滚动）未测。
- FairyGUI 独立包加载/释放基线未跑。
- 绑定更新 Player 基准证据与 P95 校正待收口（见「性能门禁」）。

**功能遗留**

- 焦点恢复专项：关窗/隐藏后恢复上一焦点，现仅 `ClearFocusFor` 覆盖关闭与模态销毁主路径；三后端尚未实现 `IUIFocusTarget`。
- 源码级层界守卫脚本（Contracts/Core 不出现 Unity 渲染类型、后端互不引用）待补。

**明确可选 / 已知偏离**

- `IUIView.AutomationId` 与隔离预览窗口、Prefab 导入自动刷新与 Binder 过期检测、UI 反馈音。
- 描述符 `isPersistent` 以 `UIWindow.IsPersistent` 承载；源生成器重建需 .NET SDK，届时迁回描述符。
- Inventory 真实试点待业务侧接入。

## 注意事项

- `[Window]` 窗口类必标，未标注的窗口类不可开；面板地址不进 `[Window]`——由开窗标识换算（`GameApp.ConfigTable.GetUIWindowLocation`，`fromResources` 档按 `UIServiceSettings.ResourcesFolder` 拼接）。
- 开/关窗只走异步路径（同步方法已下线）：预期失败返回结构化错误码，不抛异常。
- 停放档延时销毁计时由 `DefaultUIBackend.Tick(realElapseSeconds)` 驱动（`CacheTimeToDestroy > 0` 到期销毁，< 0 永久停放，= 0 关闭即销毁）。
- 绑定处理器只在集合增量通知同步窗口内读取批量快照（池化 List 复用）。
- 绑定与适配器泛型入口带引用类型约束；动态访问器只接受显式登记，不做运行期反射。
- 层界为评审口径：Contracts/Core 不出现 Unity 渲染类型；后端互不引用；目录约定 → 脚本守卫的源码级层界守卫属后续待办。
- 测试三层随主测试程序集走：`Moirai.Atropos.Tests.EditorMode`（契约、生命周期、绑定全量用例）/ `Moirai.Atropos.Tests.PlayMode`（UGUI 共存 + 绑定工作流）/ `Moirai.Atropos.Tests.Player`（0GC 量具与基准），源码目录 `Tests/{EditorMode,PlayMode,Player}/Service/UI`。
- 最小示例见 `Samples~/UICoreSample`（组装服务、定义窗口、开窗、读取结构化结果、关窗）。

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [Kernel](Kernel.md) · [Input](Input.md)
