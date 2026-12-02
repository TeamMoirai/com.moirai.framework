# QuickStart

本文给出从安装到开窗的最小闭环（`Moirai.Atropos.UI.*` / `UIService`）。

## 1. 安装

UI 随 `com.moirai.framework` 包提供（源码位于 `Runtime/Services/UI`，程序集 `Moirai.Atropos`），
引用 framework 包即自动可用，无需额外 manifest 条目。
UIToolkit / FairyGUI 后端经 Framework Package Manager 从 `com.moirai.framework.plugin` 插件仓库安装。

## 2. 组装 UI 服务

```csharp
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;

// App 作用域：注册进 Moirai ServiceWorld（UIService : ServiceBase）。
// 隔离测试：独立实例即可，不触碰任何全局静态门面。
var service = new UIServiceBuilder()
    .WithUGUI()                                  // 内置 UGUI 后端
    .Build();
```

- `WithBackend(IUIBackendFactory)`：登记任意后端（含第三方）。
- `WithFakeBackend(EUIBackendCapability)`：登记测试替身后端，可注入能力矩阵与装载失败。

## 3. 定义窗口

```csharp
using Moirai.Atropos.UI.Contracts;

[Window(EUILayer.UI, fullScreen: false, cacheTimeToDestroy: -1f)]
public sealed class SettingsWindow : UIWindow
{
    // 声明必需的后端能力；缺省无必需。
    // public override EUIBackendCapability RequiredCapabilities => EUIBackendCapability.Tooltip;
}
```

`[Window]` 由 `UIWindowCodegen` 在编译期登记进 `UIWindowRegistry`（模块初始化器零反射登记，运行期不碰 `Activator`）。形状非法（非窗口派生、抽象、缺无参构造、private 嵌套）编译期报错。

## 4. 开窗

```csharp
var ct = this.GetCancellationTokenOnDestroy();   // 或任一 CancellationToken

// 类型化开窗：结构化结果，预期失败不抛异常。
UIOpenResult result = await service.OpenAsync<SettingsWindow, EmptyArgs>(
    "settings", default, default, ct);

if (result.IsSuccess)
{
    UIWindow window = result.Window;
    UIWindowHandle handle = result.WindowHandle;   // (Id, Generation) 双字段
}
else
{
    EUIErrorCode code = result.ErrorCode;   // InvalidRequest / BackendUnavailable /
                                            // BackendCapabilityMissing / ViewAssetMissing / LoadFailed ...
}
```

同步路径（要求后端同步完成装载，假后端/已缓存窗口均满足）：

```csharp
UIWindowHandle handle = service.ShowUISync<SettingsWindow, EmptyArgs>("settings", default);
```

## 5. 关窗与查询

```csharp
await service.CloseAsync(handle, default, ct);     // 永久停放档保留实例，重开零装载
service.CloseUISync(handle);

bool exists = service.HasWindow("settings");
UIWindow found = service.GetWindow("settings");
UIWindow top = service.GetTopWindow();
UIWindow modal = service.CurrentModal;
```

## 6. 系统返回

```csharp
// 输入层每帧调用一次；优先关闭顶层非路由模态窗，其次导航 Back。
if (Input.GetKeyDown(KeyCode.Escape))
{
    service.HandleSystemBack();
}
```

## 7. 页面导航

```csharp
var navigation = ((UIService)service).Navigation;

await navigation.PushAsync<MainPage, EmptyArgs>(default, ct);        // 历史入栈
await navigation.PushAsync<DetailPage, DetailArgs>(args, ct);
await navigation.BackAsync(ct);                                       // 关当前页回上一页
await navigation.ResetAsync<MainPage, EmptyArgs>(default, ct);        // 清历史开根页
```

每次导航递增代次：被后续导航取代的在途操作回滚并返回 `Cancelled`。

## 8. 动态路由

```csharp
[Route("inventory", typeof(InventoryWindow), null, typeof(InventoryArgs))]
public sealed class InventoryWindow : UIWindow { }

// 由路由标识开窗（UIRouteCodegen 编译期登记，运行期查表，不做字符串反射解析）。
await service.OpenAsync(new UIOpenRequest<InventoryArgs>("inventory", null, args), ct);
```

## 9. 测试

- L1 EditorMode：`Moirai.Atropos.UI.Tests.EditorMode`（契约、生命周期、绑定、程序集边界全量用例）。
- L2 PlayMode：`Moirai.Atropos.UI.Tests.PlayMode`（UGUI 共存冒烟）。
- L3 Player：`Moirai.Atropos.UI.Tests.Player`（Test Runner → Run all in Player；0GC 量具先校准后测量，采样失效一律 Ignore 不假绿）。
