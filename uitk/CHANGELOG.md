# Changelog

## [Unreleased]

### Changed

- 命名迁移与框架单程序集对齐：插件命名空间 `UIV2.*` → `Moirai.Atropos.UI.UITK.*`，asmdef 名称与引用收敛为 `Moirai.Atropos.UI.UITK` → `Moirai.Atropos`（随框架 UI 并入 `Runtime/Services/UI` 的决策）。
- `UITKBackend` 实现 `IUIBackend.SetInteractionBlocked`：模态压制位由服务同步，账本外自有元素据此压制。
- `WithUITK()` 对齐内置后端装配模式：幂等登记 `UIBackendCatalog`，与设置资产启用清单两条路径等价。

### Fixed

- 移除 UITK 运行程序集对 UGUI 模块（UnityEngine.UI）的误引用，程序集边界守卫白名单同步收敛。

### Fixed（0.1.0 后补录）

- `UITKHost` 改为每个窗口独立 `UIDocument` 与文档壳，深度、停放和销毁不再互相污染。
- `CreateView` 真实读取 `UIViewLoadRequest.AssetLocation`，支持 Resources/AssetService、取消与 `ViewAssetMissing` 结构化失败。
- `SetInteractable(false)` 显示拾取遮挡层以阻断底层，`true` 放行内容控件；停放重开恢复当前文档壳。
- 后端能力矩阵收紧为已实现的窗口、文本、图片、按钮、输入、列表与安全区，不再虚报拖放、导航、转场、池化和诊断。

## 0.1.0 — 2026-11-29

首个版本：独立 UI Toolkit 后端包。

### Added

- 独立宿主 `UITKHost`：自建 UIDocument + PanelSettings，不依赖 UGUI Root/Camera/EventSystem。
- 窗口视图 `UITKView`：IUIView 状态落地（显隐/深度/交互/安全区/停放/销毁）。
- 控件桥：UITextView/UITKButtonView/UITKInputView（逐回调退订）/UITKListView/UITKImageView 实现 UI 控件契约。
- UXML 收集器（Editor）：按元素名映射控件契约。
- `UIServiceBuilderExtensions.WithUITK()`。
- 程序集边界守卫（名称×令牌双校验，21 例）与跨后端混用测试（UGUI+UITK+Fake 交替开窗/深度排序/输入路由）。
