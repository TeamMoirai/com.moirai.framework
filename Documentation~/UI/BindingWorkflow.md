# Binding Workflow

一键生成/刷新工作流（对齐旧 UGUI 组件生成体验）。

## 1. 建层级（节点命名约定）

| 节点名 | 生成字段 | 契约 |
|---|---|---|
| `Text@Name` | `NameLabel` | `ITextView` |
| `Image@Icon` | `IconImage` | `IImageView` |
| `Button@Submit` | `SubmitButton` | `IButtonView` |
| `Input@Title` | `TitleInput` | `IInputView` |
| `List@Items` | `ItemsList` | `IListView` |
| `ButtonCom@Tab0` / `Tab1` | `TabButtons`（按序号数组合并） | `IButtonView[]` |
| `ProbeWidget@Slot` | `SlotWidget`（具体 Widget 类型引用） | Widget 类型 |
| `Widget@Slot` | 无组件时不产出，**内部停止递归** | — |

Kind 命中但节点缺组件 → 该节点跳过；未知 Kind → 跳过。

## 2. 生成/刷新

选中 Prefab（或场景根节点）→ 菜单 **GameObject/UI Binding/Generate or Refresh**：

- 生成 `<ViewName>Binder.g.cs`（与 Prefab 同目录）：partial 类 + 具体组件 `SerializeField` + 契约字段 + `[Bind]/[Command]/[CollectionBind]` 特性 + `Awake` 适配器初始化。
- **刷新只覆盖 .g 文件**——用户 partial 方法写在用户文件中，永不丢失。
- `[ViewModel(typeof(...))]` 由用户补在同名 partial 类上；补齐后 `UIBindingCodegen` 在编译期产出 `BindProperties/BindCommands/BindCollections/UnbindAll` 四段入口。
- 脚本重载后自动把 Binder 挂到目标根节点，并按节点序号回写单控件、数组与 Widget 序列化引用；重复刷新不会重复挂载。

## 3. 多实例与 Widget

- Binder 字段为**控件契约接口类型**：多实例回绑只需把各实例的组件经 `UGUIControlAdapterFactory.TryCreate` 接入各自 BindingContext。
- `Widget@Tag` 节点是子 Widget 根：外层视图不递归收集；子 Widget 自建 Binder 与 BindingContext。

## 4. 校验与诊断

- 生成菜单内部经 `UIBindingValidator` 检查重复字段、缺失序列化类型、空来源与数组空元素。
- 编译期诊断见 `BindingDiagnostics.md`（UIBINDG001-009）。
- 运行期绑定失败经 `UIException`（错误码见 `EUIErrorCode`）。

## 5. UGUI 适配

- `UGUIControlAdapterFactory.TryCreate(component)`：`Text/Image/Button/InputField/UGUIListView` → 契约实现。
- `UGUITextView.SetText` 等值跳过写入；`UGUIInputView.Value` 视图侧写入不触发值变更回调。
- `UGUIListView`：数量水位 + 项容器占位（虚拟化与数据由 DataDisplay 承担）。
