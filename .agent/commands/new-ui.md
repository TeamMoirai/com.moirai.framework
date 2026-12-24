---
name: new-ui
description: 按 UI 服务规范创建窗口或界面代码
when_to_use: 需要新增基于 UIService 契约与绑定代码生成的窗口时使用
argument-hint: $UI_NAME
arguments: UI_NAME
allowed-tools: Read, Grep, Glob
---

# 创建新 UI

在 Moirai Framework 的 UI 服务（静态门面 `UIService`，命名空间 `Moirai.Atropos.UI.*`）中新建一个窗口（派生 `UIWindow`）或可复用控件。

## 参数
- $UI_NAME: UI 名称（如 `MainMenu`、`SettingsPanel`、`BattleHUD`）

## 落地位置

UI 脚本住在游戏侧程序集，不在框架包内：

```
<游戏程序集>/UI/
└── Windows/<UI_NAME>.cs          # 派生 UIWindow（[Window] 必标）
Assets/.../UI/Prefabs/<UI_NAME>.prefab
```

## 窗口骨架

```csharp
using Moirai.Atropos.UI.Contracts;

[Window(EUILayer.UI)]                              // 层级（Bottom/UI/Popup/Tips/System）+ 可选 fromResources/fullScreen/modal/cacheTimeToDestroy
public sealed class <UI_NAME> : UIWindow, IUIWindow<<UI_NAME>Args>
{
    // 生命周期钩子按需实现（接口方法，由 Core 按状态机时序调用）：
    public void SetArgs(<UI_NAME>Args args) { }                  // 参数写入：视图装载前 / 停放重开时
    public void OnViewReady(IUIView view) { }                    // 后端视图装载完成、绑定作用域创建前
    public void BindView(IUIView view, IBindingScope scope) { }  // 绑定作用域创建后：建立 ViewModel 与视图绑定
    public void OnOpened() { }                                   // 开启完成或停放复用后
    public void OnClosing() { }                                  // 进入关闭流程
    public void OnParked() { }                                   // 停放、绑定解绑后
    public void OnDestroyed() { }                                // 视图与绑定释放后
    public void OnOpenFailed() { }                               // 开窗装载或绑定失败、资源回滚后
}

public readonly struct <UI_NAME>Args : IUIParameterSet { /* 只读开窗参数 */ }
```

- 生命周期钩子名以 `Runtime/Services/UI/Objects/IUIWindowLifecycle.cs` 与 `IUIWindow.cs` 为准，别沿用旧 UI 的 `OnCreate`/`OnUpdate` 钩子名。
- 无参数窗口可不实现 `IUIWindow<TArgs>`，只派生 `UIWindow`（开窗用 `UIEmptyArgs`）。
- `BindView` 里把 `scope` 断言为 `BindingContext` 后调用生成绑定入口（见下）。

## 节点命名与一键生成（Prefab 侧）

Prefab 内按节点命名约定声明控件，选中 Prefab（或场景根节点）→ 菜单 **GameObject/UI Binding/Generate or Refresh**：

| 节点名 | 生成字段 | 契约 |
|---|---|---|
| `Text@Name` | `NameLabel` | `ITextView` |
| `Image@Icon` | `IconImage` | `IImageView` |
| `Button@Submit` | `SubmitButton` | `IButtonView` |
| `Input@Title` | `TitleInput` | `IInputView` |
| `List@Items` | `ItemsList` | `IListView` |
| `TextCom@Title0` / `Title1` | `TitleLabels`（按尾号排序数组合并） | `ITextView[]` |
| `{Widget类}@Tag` | `{Tag}Widget`（具体类型序列化引用） | Widget 类型 |

- 生成 `<UI_NAME>Binder.g.cs`（与 Prefab 同目录）：partial 类（派生 `UIBindComponent`）+ 具体组件 `SerializeField` + 契约字段 + `Awake` 适配器初始化；**刷新只覆盖 .g 文件**，用户 partial 永不丢失。
- `[ViewModel(typeof(...))]` 由用户补在同名 partial Binder 类上；补齐后 `UIBindingCodegen` 编译期产出 `BindProperties/BindCommands/BindCollections/UnbindAll` 四段入口。
- 脚本重载后自动把 Binder 挂到目标根节点并回写序列化引用；重复刷新幂等。
- 生成菜单内部经 `UIBindingValidator` 校验；编译期诊断 `UIBINDG001-009` 见 `Documentation~/UI.md`。
- 旧 `GameObject/ScriptGenerator/生成绑定代码` 菜单（`UIScriptGeneratorHelper`）发射已删除的 `ScriptGenerator()` 虚覆写，产物**编译不过**，不要使用；发射器 `UICodeEmitter` 仍留在仓库属清理待办。

## 窗口接绑定（BindView 骨架）

```csharp
public void OnViewReady(IUIView view)
{
    Binder = (view as UGUIView)?.Root?.GetComponent<<UI_NAME>Binder>();
    // Binder 缺失时抛 UIException(EUIErrorCode.LoadFailed, ...) 让开窗走结构化失败回滚。
}

public void BindView(IUIView view, IBindingScope scope)
{
    var context = (BindingContext)scope;
    Binder.BindProperties(context, ViewModel);
    Binder.BindCommands(context, ViewModel);
}
```

## Widget 控件（可复用组件）

- Widget 是挂 `UIBindComponent` 派生组件（自身 Binder）的子视图根：外层窗口的收集器在 Widget 根**停止递归**，window 的 Binder 只拿到 Widget 类型序列化引用，永不触及 Widget 内部字段。
- Widget 自建 Binder 与 `BindingContext`，多实例回绑把各实例组件经 `UGUIControlAdapterFactory.TryCreate` 接入各自上下文。
- 生成流程与窗口同款：选中 Widget 根节点走 **GameObject/UI Binding/Generate or Refresh**。

## 打开与关闭

```csharp
// 异步开窗：结构化结果，预期失败不抛异常。
UIOpenResult result = await UIService.OpenAsync<<UI_NAME>, <UI_NAME>Args>("<ui_name>", args, default, ct);
if (result.IsSuccess) { UIWindowHandle handle = result.WindowHandle; }

// 同步关闭（开窗只有异步入口 OpenAsync；已开窗按 id 同步关闭）。
UIService.Close("<ui_name>");

await UIService.CloseAsync(handle, default, ct);   // 永久停放档（cacheTimeToDestroy < 0）保留实例，重开零装载
```

- 服务经 `UIServiceBuilder` 组装后注册进 `GameServices`（组合根 `GameApp.onServicesComposing`）；业务代码统一走静态门面 `UIService.X()`，交互裁决读 `UIService.IsUIObjectInteractable` / `UIService.IsBlockedByModal`。
- `[Window]` 决定层级、全屏、模态档与缓存时长；查询走 `UIService.HasWindow("id")` / `GetWindow("id")` / `GetTopWindow()`。

## 要点

- 组件引用不手写 `transform.Find`（按名/按路径查找 API 已从框架删除）：一切节点引用走 Binder 生成面（收集器见 `Runtime/Services/UI/UGUI/Binding/UIBindDataCollector.cs`）。
- 模态与交互压制读 `UIService.CurrentModal` / `UIService.IsBlockedByModal(gameObject)`，不要另立一套「锁屏」标志。
- 系统返回（返回键/ESC）每帧调一次 `UIService.HandleSystemBack()`：先关顶层非路由模态，再导航 Back。
- 动到 UI 公开面时同步 `Documentation~/UI.md` 与 `CHANGELOG.md`，口径见 `AGENTS.md` 的「提交时的文档与 CHANGELOG」。

请告诉我要创建什么界面，我按上面的形状生成窗口类、生命周期钩子与预制体侧的节点命名清单。
