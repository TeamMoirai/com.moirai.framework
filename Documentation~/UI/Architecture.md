# Architecture

设计全文见 `Docs/superpowers/specs/2026-11-28-moirai-ui-framework-redesign-design.md`；本文只记本包落地的关键口径。

## 命名空间与程序集归属

- 全部 UI 代码并入主程序集 `Moirai.Atropos`（无独立 asmdef，层界由目录约定与源码级守卫承接），命名空间按职责分层：`Moirai.Atropos.UI.Contracts` 放纯值类型/契约；`Moirai.Atropos.UI.Core` 放状态机与开/关窗主干；`Moirai.Atropos.UI.UGUI` 放呈现层；`Moirai.Atropos.UI.Runtime` 放服务组合根。
- 分层约束保留为代码评审口径：Contracts/Core 不引入 Unity 渲染类型；开/关窗主干、窗口栈、导航不依赖呈现层，可在 IL2CPP 玩家域裸跑。
- 程序集隔离已移除，原 `AssemblyBoundaryTests` 随之删除；测试仍保留 EditorMode / PlayMode / Player 三层 asmdef。

## 窗口生命周期

```text
Loading -> Ready -> Opening -> Opened -> Closing -> Parked / Destroyed
        \-> Failed / Cancelled（终态无出边）
```

- `UIWindowRuntimeState` 为引用类型：经 `UIWindow.Runtime` 原位迁移，非法迁移抛 `UIException(InvalidRequest)` 且不改当前状态。
- 开窗主干（`UIOpenCoordinator`）：复用栈内/停放窗口 → 能力校验（`UIWindow.RequiredCapabilities` × 后端能力矩阵）→ 构造（注册表零反射工厂优先，未登记回退编译期 `new TWindow()`）→ 压栈 → 后端装载 → Ready→Opening→Opened。
- 关窗主干（`UICloseCoordinator`）：`CacheTimeToDestroy < 0`（永久停放档）走 `Closing→Parked` + 视图停放，保留窗口与视图实例；其余销毁。
- 失败回滚：出栈、销毁视图、状态落 `Failed`、诊断计数；预期失败一律结构化错误码，不抛异常。

## 稳态 0GC 路径

- 预热后的开/关稳态 0 个 `GC.Alloc` 事件（Player 量具 `UIOpenCloseAllocationTests`）：永久停放档窗口重开时**零装载零分配**（复用窗口 + 视图实例，跳过后端装载）。
- 热路径纪律：窗口栈插入/查找手写循环（禁 FindIndex lambda 闭包）；句柄查询零装箱；UniTask 同步完成路径零状态机装箱。
- 量具口径：`GC.Alloc` Recorder 采样事件数（官方唯一分配观测通道）；先已知分配校准再测量，采样失效一律 `Assert.Ignore`（失明不算通过）。

## 模态与交互

- 交互策略：自顶向下「上方存在模态即压制」（对齐旧实现 `IsBlockedByModal` 口径）；每次栈变动后重算并同步模态租约持有者。
- `UIInteractionLease` 只管压制纪律（持有者/释放权）：模态总是取得并取代；非模态不抢占在持模态；只有持有者能释放（陈旧句柄释放被拒）。
- 模态档解析：`EUIModal.Modal/NonModal` 直接生效；`Inherit` 按层级派生（UI/Popup/System 为模态层）。
- 系统返回：先关顶层非路由模态（导航历史判定），再导航 Back；空栈返回假。

## 后端与混用

- 后端目录 `UIBackendCatalog` 公开自注册；`UIBackendResolver` 按「空 Id→InvalidRequest、未注册→BackendUnavailable、能力缺失→BackendCapabilityMissing」返回结构化结果，不创建实例。
- 每后端独立拥有 Host/Camera/Stage/输入拾取/安全区/关停；Core 只消费统一命中结果。UGUI Host 自建 Canvas/Camera/Raycaster，不依赖旧 `UIService.UIRoot`。
- 深度由 Core 分配逻辑值，UGUI 落地为视图 Canvas `sortingOrder`。
- 生成器约定：`UIWindowCodegen` 发射 `UIWindowModuleInit`，不发 `ModuleInitializerAttribute` 补丁（Unity 自带源生成器补），旧框架 shim 删除后不再有撞名风险。

## 已知演进点（随子项目落地）

- 控件契约族（ITextView 等）落在 `Moirai.Atropos.UI.Controls` 命名空间（Contracts 禁 Unity 类型），与主程序集内其余 UI 层共存。
- 动态路由 typed parameter slot 与池化参数缓冲随绑定源生成接入。
- 停放档延时销毁计时（`CacheTimeToDestroy > 0`）随 `UIService.Tick` 接线演进。
- 窗口层 `IUIViewLocator` 视图定位缝（业务窗口 `QueryComponent<T>()` 替代 `as UGUIView` 直探）与设置资产宿主参数（Handler 序列化字段）属后端中立化待办（迭代 1.5）；源码级层界守卫（目录约定 → 脚本守卫）同批落地。
