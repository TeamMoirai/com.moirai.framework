# Binding Diagnostics

绑定子系统的全部诊断通道。

## 编译期（UIBindingCodegen，Error）

| ID | 触发 | 处置 |
|---|---|---|
| `UIBINDG001` | `[Bind]/[Command]` 目标成员在 ViewModel 上不存在；`[ViewModel]` 缺类型实参 | 校正成员名/补类型 |
| `UIBINDG002` | ViewModel 成员类型与绑定值类型不兼容（如 `ObservableProperty<int>` 绑 `ITextView`(string)） | 对齐值类型或换控件 |
| `UIBINDG003` | `[Command]` 目标不存在或不是 `IUICommand`（含 `UICommand`/`AsyncUICommand`） | 使用命令契约或具体命令类型 |
| `UIBINDG004` | 控件类型不受生成器支持（字段必须为控件契约接口类型） | 字段声明为 `ITextView`/`IImageView`/`IInputView`/`IButtonView`/`IListView` |
| `UIBINDG005` | 绑定模式与控件组合不受支持 | OneWay/OneTime 用于属性控件；TwoWay/OneWayToSource 仅 IInputView |
| `UIBINDG006` | 同一视图成员同时标注多种绑定特性 | 每个视图成员只保留一种绑定特性 |
| `UIBINDG007` | 转换器未实现匹配源/目标类型的 `IBindingConverter<TSource,TTarget>` | 对齐泛型参数或移除转换器 |
| `UIBINDG008` | 转换器缺少公共无参构造 | 补公共无参构造 |
| `UIBINDG009` | 本地化绑定用于非字符串源/目标或双向输入 | 仅对 OneWay/OneTime 且源与目标都为字符串启用 Localized |

## 特性构造期（ArgumentException 消息）

| 标记 | 触发 |
|---|---|
| `UIBIND001` | `BindAttribute` 属性名为空 |
| `UIBIND002` | `CommandAttribute` 命令名为空 |
| `UIBIND003` | `CollectionBindAttribute` 属性名为空 |
| `UIBIND004` | `ViewModelAttribute` 类型为空 |

## 运行期

| 错误码/异常 | 触发 | 处置 |
|---|---|---|
| `UIBIND005`（ObjectDisposedException） | 已释放 ViewModel 上执行命令/写绑定 | 生命周期检查 |
| `UIBIND006` | BindingContext.Bind 访问器读写委托不齐 | 检查访问器构造 |
| `UIBIND007`（ObjectDisposedException） | 已释放 BindingContext 上新增绑定 | 新窗口新上下文 |
| `UIBindingDiagnostics` | 属性/命令/集合绑定、集合增量与解绑计数 | 调试构建读取；发布构建保留计数 |
| `EUIErrorCode.DynamicBindingUnavailable` | 访问器未显式登记，运行期不做反射解析 | 用源生成访问器或 BindingAccessorCache.Register |
| `UIWINDOWSTATE` | 状态机非法迁移 | 检查生命周期时序 |
| `UIWINDOWREGISTRY` | 窗口登记参数非法/重复 | 生成登记唯一；手写补登查重 |
| `UIROUTE` | 路由登记参数非法/重复 | 校正 [Route] 实参 |
| `UIOPEN/UICLOSE/UISERVICE` | 开关窗结构化失败 | 详见 UIOpenResult.ErrorCode |

## 量具口径

- Player 侧 `GC.Alloc` 采样事件数（`AllocationCapture`）：先已知分配校准；采样失效一律 `Assert.Ignore`——**失明不算通过**。
- Editor 辅助口径：`GC.GetAllocatedBytesForCurrentThread` 字节差。
- 输出形如 `MANAGED_ALLOC,<name>,<iterations>,<events>,<ms>` / `BENCH,<name>,<n>,p95=<ms>`，可导出基准报告。
