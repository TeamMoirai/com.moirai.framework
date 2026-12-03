# FairyGUI UI Patterns

三个后端无关的经典界面模式示例，全部使用 Moirai UI 的 `FairyGUI` 后端：

| 示例 | 模式 | 看点 |
|---|---|---|
| `FairyGUILoginWindow` | MVP | 复用纯 C# `LoginModel` / `LoginPresenter`，视图只做控件适配 |
| `FairyGUIShopWindow` + `FairyGUIShopController` | MVC | 改 Model 后由 Controller 触发视图全量重绘 |
| `FairyGUIPlayerStatusWindow` | MVVM | `[ViewModel]` + `[Bind]` / `[Command]`，与 UGUI/UITK 共用同一套绑定基建 |

## 导入

1. 将整个 `UIPatterns/` 目录（连同 `.meta`）复制到工程的 `Assets/` 下；
2. 打开 `Scenes/FairyGUIPatterns.unity` 并 Play；
3. 点击屏幕上的示例入口按钮：`MVP · 登录`、`MVC · 商店`、`MVVM · 角色状态`；
4. 示例窗口右上角点击“关闭”返回入口菜单。

示例不使用热键，避免编辑器键盘焦点、Input Manager / Input System 兼容差异。示例自建本地 `UIService` 与后端 Loader，不读取宿主工程的 `UIServiceSettings`、配置表、启动界面或预制体；画布由 Loader 直接创建空 `GComponent`，控件在运行期搭建。因此 **Samples 中刻意不包含 `Resources/fairy_mvp` 这类预制体或 FairyGUI 包**，窗口 id 只是示例标识。

生产界面应在 FairyGUI 编辑器中制作并导出包，窗口只做节点查找与绑定；届时再按 `包路径#组件名` 交给后端装载，而不是复制本示例的程序化画布。

`FairyGUISampleBootstrap` 是示例入口；`FairyGUISampleRuntime` 只负责把示例窗口的关闭请求交回本地服务。
