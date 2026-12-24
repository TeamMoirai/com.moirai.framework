---
name: add-event
description: 添加新事件定义与订阅约定
when_to_use: 需要在项目中新增 struct 游戏事件或调整事件订阅写法时使用
argument-hint: <事件名> [所属服务]
arguments: EVENT_NAME, SERVICE
allowed-tools: Read, Grep, Glob
---

# 添加事件

在 Moirai Framework 中添加新的事件系统。

## 参数
- $EVENT_NAME: 事件名称（如：PlayerDeath、ScoreChanged）
- $SERVICE: 所属服务（可选）

## 任务

### 1. 分析事件需求
- 事件触发条件
- 事件携带数据
- 事件订阅者

### 2. 定义事件数据
```csharp
// 事件数据类
public class {EVENT_NAME}EventArgs : EventArgs
{
    public {EVENT_NAME}EventArgs(/* 参数 */)
    {
        // 初始化数据
    }

    // 事件数据属性
}
```

### 3. 定义事件类型（struct，零拷贝）

> 包内事件一律走 `EventBus` 的 struct 事件通道（`IGameEvent` + `[GameEvent]`），发布期零分配；不要另立总线。

```csharp
// 事件必须是 struct 且实现 IGameEvent；[GameEvent] 交给 EventBusAnalyzer 编译期校验。
[GameEvent]
public struct {EVENT_NAME}Event : IGameEvent
{
    public {PAYLOAD_TYPE} Payload;
}
```

### 4. 订阅与退订（成对，具名方法）

```csharp
// 订阅/退订收在所属类型的生命周期里；回调签名固定为 in 参数。
public sealed class {MODULE}Listener
{
    public void Subscribe()
    {
        EventBus.Subscribe<{EVENT_NAME}Event>(On{EVENT_NAME});
    }

    public void Unsubscribe()
    {
        EventBus.Unsubscribe<{EVENT_NAME}Event>(On{EVENT_NAME});
    }

    private static void On{EVENT_NAME}(in {EVENT_NAME}Event evt)
    {
        // 处理事件：evt.Payload
    }
}
```

- 带 `ServiceWorld` 的隔离世界用 `EventBus.SubscribeScoped`，台账随世界销毁清理，避免跨世界串扰。

### 5. 发布

```csharp
// 有负载：in 参数零拷贝。
EventBus.Publish(new {EVENT_NAME}Event { Payload = payload });

// 无字段空事件：直接按类型发布。
EventBus.Publish<{EVENT_NAME}Event>();

// 需要脱离当前调用栈/从工作线程回调：排队到主线程泵送派发。
EventBus.Publish(in evt, EDispatchMode.Queued);
```

### 6. 事件设计要点

- 事件是**值类型数据包**，只携带数据，不放方法/事件等有状态行为字段。
- 大块引用负载可放进 struct 的引用字段（仍是 `in` 零拷贝）；需要树形传播（TrickleDown/BubbleUp）的 UI 事件走 UI 绑定体系，不进总线。
- 订阅/退订必须成对；编辑器下 Domain Reload 关闭时用 `SubscribeScoped` 或自行在销毁回调退订。

## 事件设计原则

### 1. 单一职责
- 每个事件只做一件事
- 避免事件过于复杂

### 2. 松耦合
- 发布者不需要知道订阅者
- 订阅者不需要知道发布者

### 3. 明确命名
- 使用清晰的事件名称
- 遵循命名规范

### 4. 数据封装
- 事件数据应该封装
- 避免传递过多参数

## 输出格式

```markdown
## 事件实现报告

### 事件信息
- **事件名称**：{event_name}
- **所属服务**：{service}
- **触发条件**：{trigger_condition}

### 实现代码

#### 事件数据类
```csharp
// 代码
```

#### 事件管理器
```csharp
// 代码
```

#### 使用示例
```csharp
// 代码
```

### 注意事项
- [注意事项1]
- [注意事项2]

### 测试建议
- [测试建议1]
- [测试建议2]
```

请告诉我您要添加什么事件，我会帮您实现完整的事件系统。
