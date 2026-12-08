# Moirai UI FairyGUI Backend

`Moirai.Atropos.UI.FairyGUI` 是 Moirai UI 的 FairyGUI 后端插件：以 FairyGUI 全局 `GRoot`/`Stage` 为宿主，把 `UIPackage` 视图接入框架的 `IUIBackend`/`UIWindow` 体系，命名空间 `Moirai.Atropos.UI.FairyGUI`。

## 运行库不随包分发

**本包不捆绑 FairyGUI 官方运行库或编辑器。** 安装前需从官方渠道（[fairygui.com](https://fairygui.com/en/download/)）取得 Unity Runtime 并导入工程，许可由使用方自行遵守。FairyGUI Community 明确支持商业使用。

插件程序集直接引用 `FairyGUI` 程序集，**未导入运行库时本插件无法编译**；导入后用 **Assets/UI Binding/FairyGUI/Validate Installation** 菜单校验。

## 后端能力

- 宿主：全局 `GRoot.inst`/`Stage.inst`；默认 `Auto` 下把 Stage 挂到 `UIRootBinding` 三档解析出的 UI 根（已挂绑定 → 同名 `UIRoot` 场景根 → 自建兜底）下统一编组，`OwnRoot` 保持全局根不挂。
- 视图：`AssetLocation` 按 `包路径#组件名` 装载（如 `UI/Basics#Main`）；不含 `#` 时包路径为 `AssetLocation`、组件名为窗口标识。包经 `UIPackage.AddPackage(path)` 从 Resources 或编辑器包路径加载。
- 配置表可填 Unity 资产路径（`Assets/.../Resources/UI/Basics_fui.bytes`）：宿主会归一成 Resources 相对路径；组件名先精确匹配，再按不区分大小写回退，兼容全小写窗口标识。
- 窗口行为：显隐、交互压制、逻辑深度（按深度重排 `GRoot` 子项并写 `sortingOrder`）、停放与销毁。
- 控件适配：文本、按钮、文本输入、图片、列表，对应 `Controls/` 下的 `FairyGUI*View`。
- 列表：`FairyGUIListView` 接 `GList` 原生虚拟列表（`SetVirtual` + `itemProvider`/`itemRenderer`）：`RegisterTemplate(id, "ui://Package/Component")` 多模板、`Columns` 网格（`FlowHorizontal + columnCount`）、`SetStateView/SetState` 状态视图与 `ItemBinder(index, gObject)`；未注册模板回退 `GList.defaultItem`，两者皆空抛 `InvalidRequest`。列表须可滚动（GList 虚拟列表前置条件）；可变行高不提供框架提供器（条目尺寸取模板资源），拖拽排序/下拉刷新不在首版。
- 关停只释放窗口视图并从场景根摘除 Stage；`Stage`/`GRoot` 本身归 FairyGUI 全局单例所有，不销毁。

安全区暂不额外偏移（由 GRoot/`UIContentScaler` 统一缩放）；视图装载为同步包解析，异步接口仅承接契约。

## 用法

```csharp
var service = new UIServiceBuilder()
    .WithFairyGUI()
    .Build();
```

设置资产的启用清单直接列 `FairyGUIBackendRegistration`（`ProviderDropdown` + `SerializeReference` 选取），框架按配置懒装配；`WithFairyGUI()` 仅作为隔离测试/代码装配快捷入口，不依赖后端目录登记。

窗口的 `AssetLocation` 写 `包路径#组件名`。若窗口未显式给出 `#`，后端把 `AssetLocation` 当包路径、用窗口标识作组件名。

## 示例

`Samples~/UIPatterns/` 提供三个自包含示例：MVP 登录、MVC 商店、MVVM 角色状态。示例自建本地 `UIService` 与后端 Loader，不读取宿主工程的 UI 设置、配置表或启动界面。

导入：把 `Samples~/UIPatterns/` 连同 `.meta` 复制到工程 `Assets/`，打开 `Scenes/FairyGUIPatterns.unity` 运行；点击屏幕上的 `MVP · 登录`、`MVC · 商店`、`MVVM · 角色状态` 按钮打开示例，示例窗口右上角“关闭”返回菜单。示例不使用热键，避免编辑器键盘焦点与 Input Manager / Input System 兼容差异。示例画布与控件在运行期生成，生产界面仍应在 FairyGUI 编辑器中制作包后按 `包路径#组件名` 装载。

## 与 UGUI/UITK 混用

多后端共用同一条共享窗口栈、模态租约、导航与 BindingContext；FairyGUI 宿主自带 Stage 相机与缩放，不参与 `UIServiceSettings.UILayer` 的层下发。
