# Input 服务

> 抽象输入层：以统一的轮询 API 屏蔽 Unity 新旧输入系统与移动端 UI 触控的差异，并内置按键提示（Prompts）系统。

输入服务（`Moirai.Atropos.Input`）通过 `IInputService` 契约抽象三种输入后端，业务代码只需面向 `GameApp.Input`（`IInputService`）的动作名（Action）API 编程，切换后端无需改动调用方。三个后端共用一份门控核心（`InputBackend` 基座 + `InputGate`），统一处理启用位、应用焦点、玩家 / UI 压制与 UI 模态；Input System 后端另提供上下文 Map 压制、运行期按键重绑定，以及基于 Input System 的跨设备按键图标提示组件。

## 核心特性

- 三种输入后端可配置：新版 Input System、旧版 Input Manager、移动端 UI 触控组件（虚拟按钮 / 摇杆）
- 统一动作轮询 API：`GetButtonDown` / `GetButtonUp` / `GetBool` / `GetFloat` / `GetVector2`，支持动作分组（`actionGroup`）
- 鼠标专用查询：按键三态、位置、滚轮（新旧系统滚轮值已归一化对齐）
- 三层门控：`Enabled`（全局硬门控）、应用焦点（失焦即硬门控）、`LockPlayerController` / `PreventInteractionUI`（读有效值、写裸标志，多个调用方互不覆盖）；需要所有权的调用方用计数锁 `AcquirePlayerLock()` / `AcquireUILock()`
- UI 模态联动：UI 服务在模态变化时调用 `IInputService.SetUIModal` 同步模态位，存在模态窗口时自动锁定玩家控制，无需业务侧订阅窗口事件
- 进入压制态（禁用、失焦、上锁、模态）时自动重置残留输入状态；Input System 后端经 Action Map 整体启停强制，消费者无需自查
- 按键提示系统（Prompts）：按键图标随当前活动输入设备自动切换，随绑定覆写变化自动刷新，支持图文混排
- 按键重绑定（Input System 后端）：运行期交互式改绑 + 按设备选落点 + 冲突检测与四种处置策略 + 原生 JSON 整体持久化，详见「按键重绑定（Rebinding）」

## 核心类型

命名空间：`Moirai.Atropos.Input`（按键提示在 `Moirai.Atropos.Input.Prompts`）

| 类/接口 | 说明 |
|---------|------|
| `Moirai.Atropos.Input.InputService` | internal 注册描述符（`[ProviderHandlerHost]`），只保留 settings 解析/预热/测试接缝；用户面经 `GameApp.Input` 返回 `IInputService` 契约接口，未绑定抛 `InvalidOperationException`，不做懒装配与逐方法降级 |
| `Moirai.Atropos.Input.IInputService` | 输入服务契约（`[Serializable]` 实现类经 `[SerializeReference]` 在输入设置中配置），定义门控属性与全部输入查询方法 |
| `Moirai.Atropos.Input.InputBackend` | 三个后端的共享契约基座（`public abstract`，外部派生后端可继承复用门控、焦点、会话复位与计数锁）：装配 `InputGate`、接线应用焦点与会话重置、关停时向后端宿主登记失效；后端只实现自己的读取与上下文切换 |
| `Moirai.Atropos.Input.UnityInputSystemBackend` | 基于 Unity Input System 的处理器（`: InputBackend, IInputRebindable`，宏 `ENABLE_INPUT_SYSTEM`） |
| `Moirai.Atropos.Input.UnityInputManagerBackend` | 基于旧版 Input Manager 的处理器（`: InputBackend`，宏 `ENABLE_LEGACY_INPUT_MANAGER`） |
| `Moirai.Atropos.Input.UIMobileInputBackend` | 移动端处理器（`: InputBackend`），读取场景中 `InputButton` / `InputAxes` 组件状态 |
| `Moirai.Atropos.Input.InputServiceSettings` | 框架设置（"输入设置"），通过 `[SerializeReference]` 配置输入处理器并懒加载初始化 |
| `Moirai.Atropos.Input.InputActionsConfiguration` | 输入动作配置资产，按分组登记 bool/float/Vector2 动作名，用于生成代码 |
| `Moirai.Atropos.Input.EMouseButton` | 鼠标键枚举：`Left = 0`、`Right = 1`、`Middle = 2` |
| `Moirai.Atropos.Input.BoolAction` / `FloatAction` / `Vector2Action` | 可序列化动作值结构体，含按下/抬起状态与方向判断 |
| `Moirai.Atropos.Input.InputButton` | 移动端 UI 按钮（UGUI 事件实现 `IUIBoolAction`），菜单 `Tools/Input/UI/Input Button` |
| `Moirai.Atropos.Input.InputAxes` | 移动端虚拟摇杆（`IUIVector2Action`），支持死区/反转/回弹，菜单 `Tools/Input/UI/Input Axes` |
| `Moirai.Atropos.Input.PreventInputOnEnable` | 辅助组件：启用时按勾选项持有玩家锁 / UI 锁（计数），禁用时释放 |
| `Moirai.Atropos.Input.IInputRebindable` / `InputRebindOptions` / `InputRebindResult` | 运行期重绑定能力面与数据类型（仅 Input System 后端实现） |
| `Moirai.Atropos.Input.Prompts.InputDevicePromptSystem` | 提示系统核心（静态类），维护动作绑定与设备字形映射 |
| `Moirai.Atropos.Input.Prompts.PromptActionIcon` / `PromptActionText` / `PromptDeviceIcon` | 按键/图文混排/设备图标显示组件 |
| `Moirai.Atropos.Input.Prompts.GlyphMap` / `GlyphCollection` | 设备字形映射资产 / 字形集合资产 |

## 门控模型

门控状态由 `InputGate`（internal，每后端实例一份）集中持有，三层叠加：

| 层 | 来源 | 效果 |
|----|------|------|
| 硬门控 | `Enabled = false` 或应用失焦 | 动作类查询一律返回默认值（false/0/zero）；鼠标查询不受影响 |
| 玩家压制 | `LockPlayerController` 裸标志、UI 模态、玩家计数锁、以及上层硬门控 | `LockPlayerController` 读取为 true；Input System 后端整体禁用玩家上下文 Map |
| UI 压制 | `PreventInteractionUI` 裸标志、UI 计数锁、以及上层硬门控 | `PreventInteractionUI` 读取为 true；Input System 后端整体禁用 UI 上下文 Map |

读写口径与副作用：

- **读有效值、写裸标志**：`LockPlayerController` / `PreventInteractionUI` 的 getter 并入硬门控、模态与计数锁，setter 只改调用方自己的那一位——多处调用方各写各的位，互不覆盖。需要"谁上锁谁解锁"的所有权语义时改用计数锁：

  ```csharp
  using (GameApp.Input.AcquirePlayerLock())   // 嵌套按计数，作用域 Dispose 释放（幂等）
  {
      // 过场 / Dialogue 期间玩家输入被压制
  }
  ```

- **进入压制态请求一次输入重置**（禁用、失焦、上锁、进入模态、首个计数锁持有者），清掉残留的按住状态；解除与回焦不重置。
- **应用焦点是独立的一位**：失焦并入全部有效压制，回焦只撤掉焦点这一项，不改写 `Enabled`，因此回焦不会覆盖失焦期间业务的显式设置。
- **会话入口归位**：`BeforeSceneLoad` 时把门控复位为会话初值（启用、有焦点、无压制、模态关闭、计数锁清零），保证关闭 Domain Reload 时上一 Play 会话的状态不残留。后端装配（`Initialize`）本身保留调用方预设的状态，不做归位。

## 快速上手

在框架设置（Project Settings 的"输入设置"）中选择输入处理器后，即可直接轮询动作：

```csharp
// Input System 后端：分组名/动作名 对应 Action Map/Action
if (GameApp.Input.GetButtonDown("Jump", "Player"))
{
    // 本帧按下跳跃键
}

float moveX = GameApp.Input.GetFloat("Move", "Player");
Vector2 move = GameApp.Input.GetVector2("Move", "Player");

// actionGroup 传空时 actionName 视为完整路径（"Player/Jump"）
bool submit = GameApp.Input.GetButtonPressed("UI/Submit");

// 鼠标
if (GameApp.Input.GetMouseButtonDown(EMouseButton.Right)) { }
Vector2 pos = GameApp.Input.GetMousePosition();
Vector2 scroll = GameApp.Input.GetScrollDelta();
```

压制 / 恢复输入：

```csharp
GameApp.Input.LockPlayerController = true;    // 模态弹窗期间锁角色移动
GameApp.Input.PreventInteractionUI = true;    // 过场动画期间禁用 UI 交互
GameApp.Input.Enabled = false;                // 全局禁用（重置所有输入状态）
```

## 进阶用法

### 输入后端差异

| 处理器 | 动作解析方式 | 门控 |
|--------|-------------|------|
| `UnityInputSystemBackend` | `"{actionGroup}/{actionName}"` 查找 `InputAction`（分组为空时 `actionName` 即完整路径；不带分组的短名解析为同名动作中的第一个）；查询键首次解析时建立动作槽，之后每次查询 = 一次字典查找 + 槽内判断，缓存命中零分配 | 硬门控 + 上下文压制：玩家 / UI Map 随压制态整体启停（Map 名可在处理器上配置，默认 `Player` / `UI`）；滚轮值除以 120 与旧系统对齐 |
| `UnityInputManagerBackend` | `actionName` 即 Input Manager 轴名；Vector2 按 `"{name} X"` / `"{name} Y"` 组合两轴 | 仅硬门控（`Enabled` / 焦点）；使用 `GetAxisRaw`，未注册轴惰性探测一次并告警 |
| `UIMobileInputBackend` | 按 `ActionName` 查找场景中的 `InputButton`（bool）与 `InputAxes`（Vector2），组件经 `UIMobileInputRegistry` 自注册 | 仅硬门控；鼠标相关接口恒为默认值 |

`UnityInputSystemBackend` 的动作资产取处理器的 `m_InputActions`，留空则用 Project Settings → Input System Package 的默认资产；由处理器启用的资产在关停时对称停用。运行期直接替换 `m_InputActions` 不会自动生效，需调用 `ReloadActions()`（internal，供编辑器调参与测试）重新接管。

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
    _jump.Value = GameApp.Input.GetBool("Jump", "Player");
    _jump.Update(Time.deltaTime);

    if (_jump.IsDown) { }             // 本帧按下（等价 Started）
    if (_jump.IsPressed) { }          // 持续按住
    if (_jump.IsUp) { }               // 本帧抬起（等价 Canceled）
}
```

`Vector2Action` 额外提供 `Detected`、`Right`、`Left`、`Up`、`Down` 方向判断。

### 按键提示系统（Prompts）

基于 Input System，按键图标随最近一次产生输入的设备自动切换（`InputDevicePromptSystem.OnActiveDeviceChanged`）；重绑、重置或读档还原覆写之后，提示索引按新的生效绑定重建，已显示的提示组件自动刷新（`InputDevicePromptSystem.OnBindingsChanged`）：

```csharp
// 图文混排：PromptActionText（TextMeshProUGUI），标签格式 {action:动作路径}
// 示例文本：Press {action:UI/Submit}
m_TextField.text = InputDevicePromptSystem.InsertPromptSprites(m_OriginalText, isComposite: false);

// 单独按键图标：PromptActionIcon（Image），Action 填完整路径如 "Player/Move"
Sprite sprite = InputDevicePromptSystem.GetActionPathBindingSprite("Player/Move", false);

// 设备图标（如手柄类型图标）
Sprite device = InputDevicePromptSystem.GetDeviceSprite(spriteName);

// 自绘按键文本（非提示组件）如需跟随重绑刷新，订阅绑定变化
InputDevicePromptSystem.OnBindingsChanged += RefreshKeyLabels;
```

配置资产：

- `GlyphMap`（`Moirai/Input/Glyph Map`）：单个设备的动作绑定路径到图标映射
- `GlyphCollection`（`Moirai/Input/Glyph Collection`）：同一主题多设备字形集合，含未连接/未绑定/无效动作时的兜底图标
- `InputSystemDevicePromptSettings`（框架设置）：登记 InputActionAsset、字形集合、默认设备优先级、平台覆盖与富文本标签

提示系统索引的是 `InputSystemDevicePromptSettings` 里登记的动作资产；它应与输入处理器实际使用的资产一致，否则重绑后的图标与实际按键对不上。

通过 Package Manager 导入示例 `Samples~/InputSystem Action Prompts`（含 Xelu Prompts 图标集、示例场景与字体）可快速上手。

### PreventInputOnEnable

挂载该组件的对象启用时按勾选项持有一层玩家锁 / UI 锁，禁用时释放；多个实例与业务侧的裸标志互不干扰，适合过场、教程等节点式控制。首场景组件早于组合根装配（`AfterSceneLoad`）启用时，于 `Start` 补取一层锁。

### 按键重绑定（Rebinding）

Input System 后端支持运行期改绑：玩家在设置页按下新按键即完成动作重绑，覆写走 `InputBinding.overridePath`（不篡改资产原始绑定）。整个资产的全部覆写以 Input System 原生 JSON 存在单个设置键（`GameConstant.Setting.INPUT_REBIND_OVERRIDES`）里，按绑定 id 寻址，下次启动自动还原；存档值损坏时告警并清键，不阻塞输入初始化。

重绑定是后端能力面而非主契约——只有 Input System 后端实现 `IInputRebindable`，访问入口带能力探测：

```csharp
// 能力探测：设置页据此显隐重绑入口
if (GameApp.Input.SupportsRebinding)
{
    var options = InputRebindOptions.Default;          // 屏蔽鼠标触屏 + 冲突即失败 + 不限时
    options.ConflictPolicy = ERebindConflictPolicy.Swap; // 抢占方与被占用动作交换按键
    options.TimeoutSeconds = 10f;                       // 超时按 Cancelled 终结

    // 交互式重绑：监听下一个输入，落点跟随玩家实际操作的设备
    var result = await GameApp.Input.RebindAsync("Jump", "Player", options, cancellationToken);
    switch (result.Outcome)
    {
        case ERebindOutcome.Applied:      // 成功，result.BindingPath 为新控件路径；抢占时 result.ConflictedAction 指出被处置的动作
        case ERebindOutcome.Cancelled:    // 取消控件（Esc）、监听超时或令牌触发
        case ERebindOutcome.Conflict:     // result.ConflictedAction 为冲突动作全限定名
        case ERebindOutcome.NotRebindable:// 动作不存在、所指部件不存在，或候选控件所属设备在该动作上没有绑定
            break;
    }

    // 读档 / 恢复：显式覆写（同样即时持久化）
    GameApp.Input.Rebinding.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));

    // 回到默认：清覆写并同步存档
    GameApp.Input.Rebinding.ResetBinding("Jump", "Player");
    GameApp.Input.Rebinding.ResetAllBindings();

    // 读当前覆写快照（多条绑定都有覆写时取第一条）
    if (GameApp.Input.Rebinding.TryGetBindingOverride("Jump", "Player", out InputBindingData data)) { }
}
```

落点选择（`BindingSelector`，按优先级）：

1. 复合部件名 `InputRebindOptions.PartName`（如 WASD 的 `Up` / `Down`，区分大小写）
2. 显式设备类别 `InputRebindOptions.TargetDevice`（控件布局名，如 `Gamepad`、`Keyboard`，首尾空白忽略）：监听只接受该设备的控件
3. 跟随候选控件所属的设备布局：手柄上重绑只改手柄绑定，不改键盘绑定；按派生布局书写的绑定（`<DualShockGamepad>`）经布局继承同样命中；同一设备类别内精确布局名的绑定优先于经继承关系命中的绑定（如 `<Mouse>` 优先于 `<Pointer>`）
4. 交互重绑在候选设备上找不到绑定时不回落（终态 `NotRebindable`），不会改掉别的设备的绑定；显式 `ApplyBindingOverride` 保持宽松口径，回落到首条普通绑定

冲突检测（`BindingPathOverlap`）在资产全部动作中进行：两条路径指向同一控件（含布局别名与派生设备布局）判为冲突；父子控件（如 `<Gamepad>/dpad` 与 `<Gamepad>/dpad/up`）缺省不判冲突，置 `InputRebindOptions.ConflictOnNestedControls = true` 时按部分重叠处理。复合根不参与，复合部件按生效路径参与。处置策略：

| 策略 | 行为 |
|------|------|
| `Fail`（缺省） | 不落绑，终态 `Conflict` |
| `Cancel` | 不落绑，终态 `Conflict`（与 `Fail` 同结果，语义上留给调用方区分"用户选择取消"） |
| `Override` | 目标动作落新绑定；被占用动作的那条绑定若原始路径就是候选控件则显式解绑（空覆写），否则清掉它的覆写回落默认 |
| `Swap` | 目标动作落新绑定；被占用动作接手目标动作原先的生效绑定（交换按键），目标原先无绑定时等同 `Override` |

处置结果随整体覆写一并落盘，重启后不复现冲突。

行为要点：

- 同一后端同时至多一个监听期，重复发起使上一个以 `Cancelled` 终结；后端关停时未决监听一律取消，等待任务不悬挂
- 预取消的令牌同步完成（不进入监听、不遗留禁用动作）；跨线程取消切回主线程终结
- 监听期目标动作保持禁用，重绑输入不会泄漏进 gameplay 查询；落绑瞬间仍按住的新键不会被当作"本帧按下"
- 每次重绑到达终态发布 `InputRebindEvent`（`[GameEvent]` struct 事件），事件与任务携带同一份结果
- 默认屏蔽鼠标与触屏参与重绑匹配（`InputRebindOptions.IncludeMouseAndTouch` 缺省 `false`，结构体 `default` 同样屏蔽，避免点设置页按钮误落绑；要允许时显式置 `true`）；取消控件为 `<Keyboard>/escape`
- 复合部件重绑的期望控件类型按复合定义推导（如 2DVector 部件期望 `Axis`，同时接受按键与摇杆轴），无法推导时退回 `Button`
- 覆写读写（`TryGetBindingOverride` / `ApplyBindingOverride` / `ResetBinding` / `ResetAllBindings`）不经压制门控：模态打开或输入被禁用时设置页仍能读取、重置
- **已知限制**：`TryGetBindingOverride` 不把显式解绑（空覆写）当作快照返回；`ApplyBindingOverride` 传空路径的语义是"移除该动作全部覆写"，因此显式解绑状态无法经这两个接口往返
- 旧版 Input Manager 与移动端 UI 后端不支持重绑定：访问 `GameApp.Input.Rebinding` 抛 `GameException`（带后端名），不静默降级

## 注意事项

- 处理器类型在框架设置"输入设置"中通过 `[SerializeReference]` 配置，由 `InputServiceSettings.InputServiceHandler` 在组合根预热期解析；切换处理器需重启生效
- 后端在 `Initialize` 时订阅应用焦点、在关停时退订并向 `AppServiceCache` 登记失效；描述符与后端之间没有其他静态状态。经测试接缝（`Internal_UseHandler`）直接换入后端的场景同样走后端自身的订阅
- `UnityInputSystemBackend` / `UnityInputManagerBackend` 分别受 `ENABLE_INPUT_SYSTEM` / `ENABLE_LEGACY_INPUT_MANAGER` 宏控制编译
- 存在 UI 模态窗口时 `LockPlayerController` 恒为 true（由 UI 服务经 `IInputService.SetUIModal` 同步的模态位驱动），属预期行为；Input System 后端此时玩家 Map 整体禁用而 UI Map 保持可用，模态自身热键不受影响
- 上下文压制仅 Input System 后端支持（经 Action Map 启停）；旧版与移动端后端只认硬门控。未列入玩家 / UI Map 配置的动作不受上下文压制（仅受硬门控）
- 压制门控仅作用于动作类查询（按钮/轴/向量）；鼠标查询不参与门控
- `UIMobileInputBackend` 的 `GetButtonDown` / `GetButtonUp` 读取组件帧闩锁边沿（语义对齐 `WasPressedThisFrame`）
- 输入查询应每帧轮询调用，服务本身不做事件推送

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [UI](UI.md) · [Scene](Scene.md)
