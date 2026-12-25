# Input 服务

> 抽象输入层：以统一的轮询 API 屏蔽 Unity 新旧输入系统与移动端 UI 触控的差异，并内置按键提示（Prompts）系统。

输入服务（`Moirai.Atropos.Input`）通过 `IInputService` 契约抽象三种输入后端（实现类 `: ServiceBase`，绑定即注册进容器），业务代码只需面向 `InputService.Xxx()` 静态门面的动作名（Action）API 编程，切换后端无需改动调用方。服务还监听 UI 模态事件与应用焦点事件，自动屏蔽/恢复输入，并基于 Input System 提供跨设备的按键图标提示组件。

## 核心特性

- 三种输入后端可配置：新版 Input System、旧版 Input Manager、移动端 UI 触控组件
- 统一动作轮询 API：`GetButtonDown` / `GetButtonUp` / `GetButtonPressed` / `GetBool` / `GetFloat` / `GetVector2`，支持动作分组（`actionGroup`）
- 鼠标专用查询：按键三态、位置、滚轮（新旧系统滚轮值已归一化对齐）
- 输入状态开关：`Enabled`（全局硬门控，动作类查询一律返回默认值）、`LockPlayerController`（锁角色控制）、`PreventInteractionUI`（锁 UI 交互），进入压制态时自动重置残留输入状态；Input System 后端经 Action Map 整体启停中心强制，消费者无需自查
- UI 模态联动：UI 服务在模态变化时调用 `IInputService.SetUIModal` 同步模态位，存在模态窗口时自动锁定玩家控制，无需业务侧订阅窗口事件
- 应用焦点联动：失焦自动禁用输入，聚焦自动恢复
- 按键提示系统（Prompts）：按键图标随当前活动输入设备自动切换，支持图文混排
- 按键重绑定（Input System 后端）：运行期交互式改绑 + 冲突检测 + 设备级持久化，详见「按键重绑定（Rebinding）」

## 核心类型

命名空间：`Moirai.Atropos.Input`（按键提示在 `Moirai.Atropos.Input.Prompts`）

| 类/接口 | 说明 |
|---------|------|
| `Moirai.Atropos.Input.InputService` | 输入服务静态门面（`[ProviderHandlerHost]`），全部轮询 API 为静态方法，经 `Handler` 属性转发；降级契约——未注册/未初始化时返回安全默认值（false/0/zero），不抛异常 |
| `Moirai.Atropos.Input.IInputService` | 输入服务契约（`[Serializable]` 实现类经 `[SerializeReference]` 在输入设置中配置），定义全部输入查询方法 |
| `Moirai.Atropos.Input.UnityInputSystemBackend` | 基于 Unity Input System 的处理器（`: ServiceBase, IInputService`，宏 `ENABLE_INPUT_SYSTEM`） |
| `Moirai.Atropos.Input.UnityInputManagerBackend` | 基于旧版 Input Manager 的处理器（`: ServiceBase, IInputService`，宏 `ENABLE_LEGACY_INPUT_MANAGER`） |
| `Moirai.Atropos.Input.UIMobileInputBackend` | 移动端处理器（`: ServiceBase, IInputService`），读取场景中 `InputButton` / `InputAxes` 组件状态 |
| `Moirai.Atropos.Input.InputServiceSettings` | 框架设置（"输入设置"），通过 `[SerializeReference]` 配置输入处理器并懒加载初始化 |
| `Moirai.Atropos.Input.InputActionsConfiguration` | 输入动作配置资产，按分组登记 bool/float/Vector2 动作名，用于生成代码 |
| `Moirai.Atropos.Input.EMouseButton` | 鼠标键枚举：`Left = 0`、`Right = 1`、`Middle = 2` |
| `Moirai.Atropos.Input.BoolAction` / `FloatAction` / `Vector2Action` | 可序列化动作值结构体，含按下/抬起状态与方向判断 |
| `Moirai.Atropos.Input.InputButton` | 移动端 UI 按钮（UGUI 事件实现 `IUIBoolAction`），菜单 `Tools/Input/UI/Input Button` |
| `Moirai.Atropos.Input.InputAxes` | 移动端虚拟摇杆（`IUIVector2Action`），支持死区/反转/回弹，菜单 `Tools/Input/UI/Input Axes` |
| `Moirai.Atropos.Input.PreventInputOnEnable` | 辅助组件：启用时锁定输入、禁用时恢复 |
| `Moirai.Atropos.Input.Prompts.InputDevicePromptSystem` | 提示系统核心（静态类），维护动作绑定与设备字形映射 |
| `Moirai.Atropos.Input.Prompts.PromptActionIcon` / `PromptActionText` / `PromptDeviceIcon` | 按键/图文混排/设备图标显示组件 |
| `Moirai.Atropos.Input.Prompts.GlyphMap` / `GlyphCollection` | 设备字形映射资产 / 字形集合资产 |

## 快速上手

在框架设置（Project Settings 的"输入设置"）中选择输入处理器后，即可直接轮询动作：

```csharp
// Input System 后端：分组名/动作名 对应 Action Map/Action
if (InputService.GetButtonDown("Jump", "Player"))
{
    // 本帧按下跳跃键
}

float moveX = InputService.GetFloat("Move", "Player");
Vector2 move = InputService.GetVector2("Move", "Player");

// actionGroup 传空时 actionName 视为完整路径（"Player/Jump"）
bool submit = InputService.GetButtonPressed("UI/Submit");

// 鼠标
if (InputService.GetMouseButtonDown(EMouseButton.Right)) { }
Vector2 pos = InputService.GetMousePosition();
Vector2 scroll = InputService.GetScrollDelta();
```

锁定/恢复输入：

```csharp
InputService.LockPlayerController = true;    // 模态弹窗期间锁角色移动
InputService.PreventInteractionUI = true;    // 过场动画期间禁用 UI 交互
InputService.Enabled = false;                // 全局禁用（重置所有输入状态）
```

## 进阶用法

### 输入后端差异

| 处理器 | 动作解析方式 | 备注 |
|--------|-------------|------|
| `UnityInputSystemBackend` | `$"{actionGroup}/{actionName}"` 查找 `InputSystem.actions` 中的 `InputAction` | 需在 Project Settings → Input System Package 配置 Action Asset（自定义资产由处理器自动接管启用）；滚轮值除以 120 与旧系统对齐；支持上下文压制——玩家/UI Map 随压制态整体启停（Map 名可在处理器上配置，默认 `Player`/`UI`） |
| `UnityInputManagerBackend` | `actionName` 即 Input Manager 轴名；Vector2 按 `"{name} X"` / `"{name} Y"` 组合两轴 | 使用 `GetAxisRaw`，未注册轴惰性探测一次并告警；仅支持 `Enabled` 全局硬门控（无 Action Map 概念，上下文压制为 Input System 后端专属能力） |
| `UIMobileInputBackend` | 按 `ActionName` 查找场景中的 `InputButton`（bool）与 `InputAxes`（Vector2），组件经 `UIMobileInputRegistry` 自注册 | 鼠标相关接口恒为默认值；仅支持 `Enabled` 全局硬门控 |

### 移动端 UI 输入组件

`UIMobileInputBackend` 依赖场景中的 UI 组件产生输入，二者的动作名需与角色动作一致：

- `InputButton`：实现 `IPointerDownHandler` / `IPointerUpHandler`，按住时 `BoolValue == true`
- `InputAxes`：虚拟摇杆，支持圆形（Radial）/按轴（PerAxis）两种死区模式、`m_BoundsRadius` 摇杆半径、`m_ReturnLerpSpeed` 回弹速度、水平/垂直反转

### InputActionsConfiguration 与代码生成

通过 `Create Asset → Moirai/Input/InputActions Config` 创建配置资产，登记按键组（`m_ActionsGroup`）与各类型动作名数组，配合编辑器生成强类型访问代码（与 Input System 的 Generate Class 功能类似）。

序列化动作值结构体可直接嵌入组件，逐帧更新状态：

```csharp
private BoolAction _jump = new BoolAction();

void Update()
{
    _jump.Value = InputService.GetBool("Jump", "Player");
    _jump.Update(Time.deltaTime);

    if (_jump.IsDown) { }             // 本帧按下（等价 Started）
    if (_jump.IsPressed) { }          // 持续按住
    if (_jump.IsUp) { }               // 本帧抬起（等价 Canceled）
}
```

`Vector2Action` 额外提供 `Detected`、`Right`、`Left`、`Up`、`Down` 方向判断。

### 按键提示系统（Prompts）

基于 Input System，按键图标随最近一次产生输入的设备自动切换（`InputDevicePromptSystem.OnActiveDeviceChanged`）：

```csharp
// 图文混排：PromptActionText（TextMeshProUGUI），标签格式 {action:动作路径}
// 示例文本：Press {action:UI/Submit}
m_TextField.text = InputDevicePromptSystem.InsertPromptSprites(m_OriginalText, isComposite: false);

// 单独按键图标：PromptActionIcon（Image），Action 填完整路径如 "Player/Move"
Sprite sprite = InputDevicePromptSystem.GetActionPathBindingSprite("Player/Move", false);

// 设备图标（如手柄类型图标）
Sprite device = InputDevicePromptSystem.GetDeviceSprite(spriteName);
```

配置资产：

- `GlyphMap`（`Moirai/Input/Glyph Map`）：单个设备的动作绑定路径到图标映射
- `GlyphCollection`（`Moirai/Input/Glyph Collection`）：同一主题多设备字形集合，含未连接/未绑定/无效动作时的兜底图标
- `InputSystemDevicePromptSettings`（框架设置）：登记 InputActionAsset、字形集合、默认设备优先级、平台覆盖与富文本标签

通过 Package Manager 导入示例 `Samples~/InputSystem Action Prompts`（含 Xelu Prompts 图标集、示例场景与字体）可快速上手。

### PreventInputOnEnable

挂载该组件的对象启用时按勾选项锁定 `LockPlayerController` / `PreventInteractionUI`，禁用时恢复原值，适合过场、教程等节点式控制。

### 按键重绑定（Rebinding）

Input System 后端支持运行期改绑：玩家在设置页按下新按键即完成动作重绑，覆写走 `InputBinding.overridePath`（不篡改资产原始绑定），并即时持久化到游戏配置（`GameSettings` 键值，键 `Setting.Input.Rebind.{Group/Name}`），下次启动自动恢复。

重绑定是后端能力面而非主契约——只有 Input System 后端实现 `IInputRebindable`，访问入口带能力探测：

```csharp
// 能力探测：设置页据此显隐重绑入口
if (InputService.SupportsRebinding)
{
    // 交互式重绑：监听下一个输入，冲突按 Fail/Override/Cancel 策略处置
    var result = await InputService.RebindAsync("Jump", "Player", InputRebindOptions.Default, cancellationToken);
    switch (result.Outcome)
    {
        case ERebindOutcome.Applied:   // 成功，result.BindingPath 为新控件路径
        case ERebindOutcome.Cancelled: // 用户取消或令牌触发
        case ERebindOutcome.Conflict:  // result.ConflictedAction 为冲突动作全限定名
        case ERebindOutcome.NotRebindable:
            break;
    }
}

// 读档/恢复：显式覆写（同样即时持久化）
InputService.Rebinding.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));

// 回到默认：清覆写并删持久化键
InputService.Rebinding.ResetBinding("Jump", "Player");
```

行为要点：

- 同一动作同时至多一个监听期，重复发起使上一个以 `Cancelled` 终结；后端关停时未决监听一律取消（等待方任务不悬挂）
- 复合绑定（WASD 类）经 `InputRebindOptions.PartName` 指定部件名重绑（如 `up`/`down`），覆写按部件精确落点；持久化值编码部件名，恢复时按部件回落。**已知限制**：持久化键按动作一值编码，多部件复合只保留最后重绑的部件——其余部件的覆写在下次启动不恢复（运行期仍有效）；需完整持久化的复合动作请由调用方自行展开逐部件存档
- 默认屏蔽鼠标与触屏参与重绑匹配（避免点设置页按钮误落绑）
- 每次重绑到达终态发布 `InputRebindEvent`（`[GameEvent]` struct 事件），UI 提示层订阅刷新按键图标（Glyph），免轮询
- 旧版 Input Manager 与移动端 UI 后端不支持重绑定：访问 `InputService.Rebinding` 抛 `GameException`（带后端名），不静默降级

## 注意事项

- 处理器类型在框架设置"输入设置"中通过 `[SerializeReference]` 配置，运行时通过 `InputServiceSettings.InputServiceHandler` 懒加载；切换处理器需重启生效
- 应用焦点联动（失焦禁用/回焦恢复）由门面在会话入场（BeforeSceneLoad）与装配入口（懒装配/组合根预热）幂等订阅；绕过两者经测试接缝（`Internal_UseHandler`）直接换入后端的场景不会重建订阅，测试沙盒需显式调用 `EnsureFocusSubscription`（internal，IVT 可见）
- `UnityInputSystemBackend` / `UnityInputManagerBackend` 分别受 `ENABLE_INPUT_SYSTEM` / `ENABLE_LEGACY_INPUT_MANAGER` 宏控制编译
- 存在 UI 模态窗口时 `LockPlayerController` 恒为 true（由 UI 服务经 `IInputService.SetUIModal` 同步的模态位驱动），属预期行为；Input System 后端此时玩家 Map 整体禁用而 UI Map 保持可用，模态自身热键不受影响
- 压制门控仅作用于动作类查询（按钮/轴/向量）；鼠标查询不参与门控。未列入玩家/UI Map 配置的动作不受上下文压制（仅受 `Enabled` 全局门控）
- `UIMobileInputBackend` 的 `GetButtonDown` / `GetButtonUp` 读取组件帧闩锁边沿（语义对齐 `WasPressedThisFrame`）
- 输入查询应每帧轮询调用，服务本身不做事件推送

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [UI](UI.md) · [Scene](Scene.md)
