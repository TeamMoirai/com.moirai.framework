# Moirai UI FairyGUI Backend

`Moirai.Atropos.UI.FairyGUI` 是 Moirai UI 的 FairyGUI 后端插件，接入框架单程序集 `Moirai.Atropos`（命名空间 `Moirai.Atropos.UI.*`）。当前交付依赖探测与结构化失败门禁；GRoot/Stage 宿主、视图与输入桥尚未实现，因此描述符不声明能力，`Initialize` 始终返回 `EUIErrorCode.BackendUnavailable`。

## 运行库不随包分发

**本包不捆绑 FairyGUI 官方运行库或编辑器。** 安装前需从官方渠道（[fairygui.com](https://fairygui.com/en/download/)）取得 Unity Runtime 并导入工程，许可由使用方自行遵守。FairyGUI Community 明确支持商业使用。

## 依赖门禁

- 后端实例化时经 `IFairyGUIRuntimeProbe` 反射探测 `FairyGUI` 程序集，结果缓存不进每帧路径。
- 运行库探测结果缓存；无论运行库是否安装，宿主实现前都保持 `BackendUnavailable`，`CreateHost` 返回 null，视图装载返回结构化失败。
- 模态压制契约已就位：`SetInteractionBlocked` 记录后端级压制位，GRoot 宿主落地后据此压制账本外自有元素。
- 编辑器校验：**Assets/UI Binding/FairyGUI/Validate Installation** 菜单。

## 用法

```csharp
var service = new UIServiceBuilder()
    .WithFairyGUI()   // 宿主实现前开窗返回 BackendUnavailable
    .Build();
```

设置资产的启用清单直接列 `FairyGUIBackendHandler`（`ProviderDropdown` + `SerializeReference` 选取），框架按配置懒装配；`WithFairyGUI()` 仅作为隔离测试/代码装配快捷入口，不依赖后端目录登记。

## 与 UGUI/UITK 混用

多后端共用同一条共享窗口栈、模态租约、导航与 BindingContext；跨后端一致性套件见包内测试。
