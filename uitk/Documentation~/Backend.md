# UITK Backend

`Moirai.Atropos.UI.UITK` 是 Moirai UI 的 UI Toolkit 后端插件：自建 UIDocument + PanelSettings 宿主、控件桥与关停流程，通过 `Moirai.Atropos.UI.*` 公开契约接入框架单程序集 `Moirai.Atropos`，与 UGUI/FairyGUI 平级互不引用。

## 独立宿主

- `UITKHost` 自建 `Moirai.Atropos.UITKHost` GameObject + 共享 `PanelSettings`，**不依赖 UGUI Root/Camera/EventSystem**。
- 每个窗口视图持有独立 `UIDocument` 与文档壳，避免深度、停放和销毁跨窗污染。
- `CreateView` 按 `UIViewLoadRequest.AssetLocation` 真实装载 UXML：内置资源走 `Resources`，其余走 Moirai `AssetService`；缺失返回 `ViewAssetMissing`，取消不创建文档壳。
- 深度映射：`SetDepth` → 当前窗口 `UIDocument.sortingOrder`；逻辑深度由 Core 按 `UIDepth.Compose` 分配。
- 拾取映射：`SetInteractable(false)` 显示 `Position` 遮挡层阻断底层，`true` 改为 `Ignore` 放行内容控件。
- 模态压制：`SetInteractionBlocked` 记录后端级压制位（有模态在栈时由服务触发），账本外自有元素据此压制；窗口视图仍由账本逐窗下压。
- 停放：`Park` 只禁用当前文档壳并保留模板缓存；`SetVisible(true)` 恢复当前壳；`Destroy` 只销毁当前壳。

## 控件桥

| UITK 元素 | 契约 |
|---|---|
| `Label` | `ITextView`（等值跳过写入） |
| `Button` | `IButtonView`（clicked ±= 包装） |
| `TextField` | `IInputView`（SetValueWithoutNotify 写入；字典保映射支持逐回调退订） |
| `ListView` | `IListView`（虚拟化与数据由 DataDisplay 承担） |
| `Image`/带背景元素 | `IImageView`（sprite ⇄ texture 落地） |

事件统一转主包契约（`IButtonView.AddClickListener(Action)` 等），不暴露 UIElements 事件类型给业务 ViewModel。

## UXML 收集

`UXMLCollector.Collect(VisualTreeAsset)` 按 `element.name` 映射：`NameLabel` → `ITextView` 字段等；无名/未知类型跳过。与 UGUI 一键生成工作流共用 `UIBindData` 形状。

## 用法

```csharp
var service = new UIServiceBuilder()
    .WithUITK()       // 独立宿主；可与 WithUGUI/WithFairyGUI 共存
    .Build();

await service.OpenAsync<SettingsWindow, EmptyArgs>("settings", default, default, ct);
```

设置资产的启用清单直接列 `UITKBackendHandler`（`ProviderDropdown` + `SerializeReference` 选取），框架按配置懒装配；`WithUITK()` 仅作为隔离测试/代码装配快捷入口，不依赖后端目录登记。

生产窗口必须配置有效的 UXML `AssetLocation`；隔离测试可通过 `UITKBackendFactory` 注入内容装载器与 `PanelSettings`。当前能力矩阵只声明窗口、文本、图片、按钮、输入、列表和安全区。

## 混用仲裁

多后端窗口进同一条共享窗口栈：模态压制（含后端级 `SetInteractionBlocked` 路径）、逻辑深度（`UIDepth` 统一空间）、输入只投顶层焦点目标——全部后端中立，混用测试见 `Tests/PlayMode/MixedBackendTests.cs`（UGUI+UITK+Fake 交替开窗/关窗恢复/深度排序/输入路由/压制位翻转）。

## 边界守卫

`Tests/EditorMode/AssemblyBoundaryTests.cs`：名称 × BCL 令牌双校验白名单；只允许框架单程序集 `Moirai.Atropos`、UniTask 与 UI Toolkit 引擎模块，`UnityEngine.UI`（UGUI 程序集）、`Moirai.Clotho` 等一律拒绝（含伪造令牌负对照）。
