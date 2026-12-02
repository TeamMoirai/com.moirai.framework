# Binding

MVVM 绑定子系统（`Moirai.Atropos.UI.Binding`，纯 C# 程序集）：ViewModel、可观察属性/集合、命令、BindingContext 与源生成静态织入。

## ViewModel

```csharp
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
```

- `ObservableProperty<T>`：等值去重、泛型直传、订阅句柄幂等 Dispose；通知逆序执行，订阅者可在通知期间自摘除。
- `ObservableList<T>`：IList 标准操作 + `AddRange`/`Move`；全部经结构化 `CollectionChange<T>` 增量通知（Add/Remove/Replace/Move/Clear），批量快照复用池化 List——**处理器只在通知同步窗口内读取快照**。
- `ViewModelBase`：`Activate/Deactivate/Dispose` 三段生命周期；命令停用期可用性经 `CanExecute` 表达。
- `AsyncUICommand`：防重入、`Cancel()`、运行态参与 `CanExecute` 并触发 `CanExecuteChanged`。
- `IBindingConverter<TSource,TTarget>` 允许源与目标类型不同；生成器走强类型双值重载，稳态更新不装箱。
- `[ViewModel]` 可与绑定成员分开写在不同 partial 声明中；生成器从绑定成员声明触发并按类型去重。
- `Localized`：仅支持 OneWay/OneTime 且源与目标都为字符串；生产 `BindingContext` 默认接入 Moirai 本地化服务。

## 绑定声明

```csharp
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

字段为**控件契约接口类型**（`Moirai.Atropos.UI.Controls`）：`ITextView`/`IImageView`/`IButtonView`/`IInputView`/`IListView`。

## 生成与调用

`UIBindingCodegen`（Roslyn 分析器）对带 `[ViewModel]` 的类生成四段入口：

```csharp
view.BindProperties(context, viewModel);   // 绑定即写初值，源变化增量写
view.BindCommands(context, viewModel);     // 绑定即应用 CanExecute，变化增量应用
view.BindCollections(context, viewModel);  // 结构化变更增量转发
view.UnbindAll(context);                   // = context.Dispose()
```

`BindingContext` 随窗口打开创建、关闭/停放成对解绑；Dispose 幂等。

## BindingMode

- `OneWay`：ViewModel → 视图。
- `OneTime`：仅绑定时写一次。
- `TwoWay`：IInputView 用户输入写回 ViewModel。
- `OneWayToSource`：仅 IInputView 用户输入写回 ViewModel。

## 动态访问器与 IL2CPP

`BindingAccessorCache<TSource,TValue>.Register` 显式登记强类型访问器，`TryGet` 只查缓存；未登记返回 `EUIErrorCode.DynamicBindingUnavailable`。运行期不做反射、表达式树、字符串路径解析或 Activator。

## 性能门禁

- 目标：绑定更新稳态 0 个 `GC.Alloc` 事件，Player 基准相对直接 setter P95 ≤ 1.25 倍。
- 当前 Player 证据与基准校正仍待收口，Editor 读数只作辅助。
