# Changelog

格式遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，版本号遵循 [SemVer](https://semver.org/lang/zh-CN/)。

本文件只留 `[Unreleased]` 一段，按**后覆盖**维护：只记尚未发行的净结果，发版时该段切出定名到 [GitHub Releases](https://github.com/TeamMoirai/com.moirai.framework/releases) 后整份重置为空白模板，不在文件内累积已发布历史（否则无限膨胀到无法维护）。被后续变更推翻的中间态不留条目——同一件事被推翻时改掉或删掉原条目。排版：段首可写一段摘要（第一个 `###` 之前，发版时进 Release notes 的 `>` 引言之后、也是 release commit 的 body）；`###` 是变更类型，段内 `####` 按模块分组，一条只说一个事实、写成一行不折行，发版时整段进 `<details>` 详细日志。面向外部读者压缩精简，只写净结果与迁移口径，诊断与来龙去脉不进本文件。标记 ⚠ 的是破坏性变更，发版时必须递增主版本号。

## [Unreleased]

### Changed

#### Input

- 输入门控收拢为三个后端共享的 `InputBackend` 基座（改为 `public` 契约基座，外部后端可继承复用门控、焦点、会话复位与计数锁）与 `InputGate` 核心：应用焦点、会话重置与关停失效登记只在基座接线一次，输入门面不再持有静态状态。
- 新增带所有权的计数锁 `InputService.AcquirePlayerLock()` / `AcquireUILock()`（返回 `IDisposable` 作用域），`PreventInputOnEnable` 改为持锁而非回写标志位（首场景早于组合根装配启用时于 `Start` 补取）；`LockPlayerController` / `PreventInteractionUI` 保留读有效值、写裸标志的口径；会话复位后旧计数锁句柄释放为空操作，不扣减新世代持有者的计数。
- ⚠ 重绑覆写的持久化改为 Input System 原生 JSON 整体存档（单键 `Setting.Input.BindingOverrides`，按绑定 id 还原），不再读取按动作拆分的旧键 `Setting.Input.Rebind.{Group/Name}`。
- ⚠ `InputRebindOptions.ExcludeMouse` 改为 `IncludeMouseAndTouch`（缺省 `false` 屏蔽，与结构体 `default` 一致）：删除原 `ExcludeMouse = true` 写法；需要鼠标触屏参与重绑匹配时显式置 `IncludeMouseAndTouch = true`。
- 重绑落点按设备选择（部件名 > `InputRebindOptions.TargetDevice` 显式设备 > 候选控件所属设备布局 > 首条普通绑定；同设备类别内精确布局名优先于继承关系命中）；`ERebindConflictPolicy` 追加 `Swap`，`InputRebindOptions` 追加 `TargetDevice` / `TimeoutSeconds` / `ConflictOnNestedControls`（父子控件缺省不判冲突），`InputBindingData` 追加 `BindingIndex`；复合部件重绑的期望控件类型按复合定义推导（2DVector 部件可绑轴/摇杆）。
- Input System 后端查询改为一次字典查找加槽内判断（动作所属上下文在解析时记入槽位），运行期替换动作资产改经 `ReloadActions()`（internal）显式接管。
- 按键提示系统在绑定覆写变化后重建动作索引，并经 `InputDevicePromptSystem.OnBindingsChanged` 通知已显示的提示刷新。

### Fixed

#### Input

- 应用失焦不再改写 `Enabled`：回焦只撤掉焦点这一项，不覆盖失焦期间业务的显式设置。
- 多设备动作在手柄上重绑只改手柄绑定，不再覆盖键盘绑定。
- 复合绑定多个部件的重绑全部落盘并在重启后还原；冲突处置（含显式解绑）随整体覆写落盘，重启后冲突不复现。
- 撞键检测识别布局别名与派生设备布局（如 `<DualShockGamepad>` 与 `<Gamepad>` 的同一按键），不再只做路径字符串全等比较。
- Cancel 冲突策略的事件终态由 `Cancelled` 改为 `Conflict`，与任务结果一致。
- 模态打开或输入被禁用时设置页仍能读取覆写、执行重置。
- 按键提示索引随重绑 / 重置 / 读档还原的覆写重建；复合部件重绑后带修饰符的标签按生效部件取图标。
- 会话入口（BeforeSceneLoad）统一归位输入门控状态：修复 Domain Reload 关闭时上一 Play 会话的启用与压制状态残留到新会话；后端初始化保留调用方预设的启用与压制状态。
- 预取消令牌的重绑会话立即终结（不进入监听、不遗留禁用动作），跨线程取消在主线程派发器关停时以异常终结等待任务而非悬挂。
- 重绑终态事件订阅者抛异常不再使等待任务悬挂；交互监听期压制翻转解除后目标动作保持禁用（修复重绑输入泄漏进 gameplay 查询）。
- 按键提示动作标签忽略首尾空白后匹配；相邻复合绑定的字形聚合按复合头结算，不再把相邻复合串成一条路径。
- 虚拟输入组件禁用时清理按住与摇杆偏移状态，重新启用不恢复残留值；注册表支持组件改名后精确注销旧键。
