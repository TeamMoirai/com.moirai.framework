# Changelog

## [Unreleased]

### Added

- `IBindingConverter<TSource,TTarget>` 与 `BindAttribute.ConverterType`，支持单向/双向/单次/反向绑定的强类型转换器管线。
- `UIBindingCodegen` 支持 `ITextView`、`IImageView`、`IInputView`、`IButtonView`、`IListView`，命令绑定真实接点击，集合绑定初始同步并转发结构化增量。
- `AsyncUICommand` 可用于生成命令绑定；新增转换器契约与构造器诊断 `UIBINDG007-008`。
- 生成绑定支持控件数组、`Localized` 字符串键解析与 `UIBindingDiagnostics` 绑定/增量/解绑计数。
- 命令新增启用/停用门卫；异步命令先建立取消源再通知开始，并复用未取消的取消源。
- 控件适配器工厂改为泛型目标入口，移除公开 `object` 控件通道；动态访问器只接受显式登记，不再运行期反射。

### Changed

- ⚠ `UIBindingCodegen` 生成面从仅 string/OneWay 扩展为多控件、多模式；现有 OneWay 文本绑定无需迁移，新增 `ConverterType` 为可选构造参数。
- 生成探针现在编译生成物，不再只匹配文本形状。
- UGUI `Park/SetVisible` 语义对称：停放后重开会恢复根 GameObject 与 Canvas，缓存窗口不再保持不可见。
- `IBindingScope` 移入 Contracts 并由 Core 持有；开窗创建、停放/销毁/失败先释放，再调用窗口清理钩子。
- 开窗失败覆盖 Ready/Opening/Opened，取消独立落 `Cancelled`；关闭与失败钩子异常隔离并计入 `HookFailureCount`。
- 停放复用先校验后端能力，再移除缓存实例，能力不足不再泄漏隐藏视图。
- ⚠ 动态路由请求改为 `UIOpenRequest<TArgs>`，直接透传强类型参数并校验路由参数类型与显式后端；移除 `IUIParameterSet` 引用通道的结构体装箱。
- 窗口栈变更现在同步后端视图深度与交互态；焦点目标必须声明所属窗口，输入只投递给顶层可交互窗口的焦点。
- 服务关停取消在途装载、关闭已打开窗口、清理焦点与导航历史；后端初始化失败返回 `BackendUnavailable` 并关停失败实例。
- 生产 `BindingContext` 默认接入 Moirai 本地化服务；`Localized` 仅接受源与目标都为字符串的 OneWay/OneTime 绑定。
- 绑定与适配器泛型入口补充引用类型约束，移除判空/类型测试的装箱入口；同步与已完成异步命令增加稳态 0GC 门禁。
- UGUI 一键生成改为输出具体组件 `SerializeField`、绑定特性与适配器初始化；数组按序合并、Widget 根可回绑，脚本重载后自动挂载并回写引用。
- 转换器绑定支持源/目标不同类型，生成器使用强类型双值重载；跨 partial 的 `[ViewModel]` 声明由绑定成员触发生成并按类型去重。
- 设置资产 Resources 路径修正为 `UIServiceSettings`（原迁移期名 `UIServiceSettingsV2` 与盘上资产不符，导致 `Instance` 永远回退代码默认值）；绑定生成器移除无产物的 `*.Legacy` 同名兼容分支。

## 0.1.0 — 2026-11-28

首个版本：UI Core / Contracts / UGUI 内置后端。

### Added

- 公开契约层（`Moirai.Atropos.UI.Contracts`）：窗口句柄（编号+代次）、窗口状态机枚举、后端能力位、结构化错误码、开窗结果/请求、导航状态/结果、路由条目、`[Window]`/`[Route]`/`[Backend]` 特性、`IUIView`/`IUIHost`/`IUIBackend` 契约族。
- Core（`Moirai.Atropos.UI.Core`，无 Unity 依赖）：
  - 零反射窗口注册表（编译期工厂，重复登记 fail-fast）与路由注册表；
  - 共享窗口栈（层级稳定插入、停放表）+ 交互租约 + 输入/焦点协调器；
  - 页面导航（Push/Replace/Back/Reset，代次取消，被取代的在途操作返回 `Cancelled`）；
  - 开/关窗协调器（能力校验前置、失败回滚、诊断计数、停放复用 0GC 路径）；
  - 公开后端目录与能力解析器（第三方后端公开自注册）。
- 源生成器：`UIWindowCodegen`（`[Window]` → 模块初始化器零反射登记，形状诊断 UIWINDOWGEN001-005）、`UIRouteCodegen`（`[Route]` → 路由登记）。
- UGUI 后端：独立 Host（自建 Canvas/Camera/Raycaster/安全区）、视图状态落地、工厂与描述符。
- 组合根：`UIService`（实例化服务，Moirai ServiceWorld 集成）、`UIServiceBuilder`（WithUGUI/WithBackend/WithFakeBackend）、假后端测试替身、`HandleSystemBack`（先关非路由模态再回页面）。
- MVVM/Binding：绑定特性族（Bind/Command/CollectionBind/ViewModel + BindingMode）、`Moirai.Atropos.UI.Controls` 控件契约程序集、ObservableProperty/ObservableList（池化结构化增量）、同步/异步命令、BindingContext、`UIBindingCodegen` 源生成器（绑定入口 + 编译期诊断）、UGUI 控件适配与节点收集器；Prefab 自动接线与 P95 性能出口仍在重构，不作为已交付能力。
- 测试：EditorMode 全量用例（含程序集边界默认拒绝守卫、状态机边表、生成绑定真实链路、零装箱矩阵）、PlayMode 全量用例（UGUI 共存 + 绑定工作流）、Player 0GC 量具与基准（GC.Alloc 事件口径 + 校准防假绿）。
