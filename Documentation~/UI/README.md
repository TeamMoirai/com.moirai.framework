# Moirai UI

Moirai UI 是 Moirai 框架的 UI 子系统：纯 C# Core、公开后端契约、零反射窗口注册、页面导航与 MVVM 绑定基础。内置 UGUI 适配器；UIToolkit / FairyGUI 为可选后端插件（`com.moirai.framework.plugin` 仓库的 `ui-uitk` / `ui-fairygui`，经 Framework Package Manager 安装）。源码位于 `com.moirai.framework/Runtime/Services/UI`。

- 许可证：MIT
- Unity：2022.3 LTS 与 Unity 6
- 命名空间：`Moirai.Atropos.UI.*`（服务类 `UIService`）

## 程序集归属

UI 代码统一并入 `Moirai.Atropos` 主程序集（无独立 asmdef 隔离），命名空间分层：

| 命名空间 | 职责 |
|---|---|
| `Moirai.Atropos.UI.Contracts` | 公开接口、值类型、错误码、能力标记 |
| `Moirai.Atropos.UI.Core` | 窗口状态机、共享栈、模态租约、导航、开/关窗协调器 |
| `Moirai.Atropos.UI.UGUI` | 内置 UGUI Host、视图、状态落地 |
| `Moirai.Atropos.UI.Runtime` | Moirai 服务组合根（`UIService`）、构建器、测试替身 |
| `Moirai.Atropos.UI.Tests.*` | EditorMode / PlayMode / Player 三层测试 |

分层约束保留为代码评审口径：Contracts/Core 不出现 Unity 渲染类型；后端互不引用。

## 安装

UI 随 `com.moirai.framework` 包提供（`Runtime/Services/UI`），引用框架包即自动可用；
可选后端经 Framework Package Manager 安装 `ui-uitk` / `ui-fairygui` 插件。

## 最小用法

```csharp
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;

// 1. 组装服务（App 作用域注册进 ServiceWorld，或测试中独立实例）
var service = new UIServiceBuilder()
    .WithUGUI()               // 或 WithBackend(factory) / WithFakeBackend(capabilities)
    .Build();

// 2. 定义窗口
[Window(EUILayer.UI)]
public sealed class SettingsWindow : UIWindow { }

// 3. 开窗（结构化结果，预期失败不抛异常）
var result = await service.OpenAsync<SettingsWindow, EmptyArgs>("settings", default, default, ct);
if (result.IsSuccess) { /* result.Window / result.WindowHandle */ }

// 4. 关窗与系统返回
await service.CloseAsync(result.WindowHandle, default, ct);
service.HandleSystemBack();
```

## MVVM 绑定

```csharp
[ViewModel(typeof(PlayerViewModel))]
public partial class PlayerHudView : UIWindow
{
    [Bind("Name")]      public ITextView NameLabel;
    [Command("UseItem")] public IButtonView UseButton;
    [CollectionBind("Items")] public IListView ItemsView;
}
```

`UIBindingCodegen` 在编译期产出 `BindProperties/BindCommands/BindCollections/UnbindAll` 四段入口；
更新热路径零反射零装箱（值类型矩阵 + P95 ≤ 1.25 倍直接写门禁）。

详细步骤见 `Documentation~/QuickStart.md`；架构口径见 `Documentation~/Architecture.md`；
绑定指南见 `Documentation~/Binding.md`、`Documentation~/BindingWorkflow.md`、`Documentation~/BindingDiagnostics.md`。
