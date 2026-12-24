---
name: migrate
description: 将旧版本或其他框架代码迁移到本框架
when_to_use: 需要把旧 API 或外部框架实现迁移到当前契约接口时使用
argument-hint: $SOURCE $TARGET [迁移类型]
arguments: SOURCE, TARGET, TYPE
allowed-tools: Read, Grep, Glob
---

# 代码迁移

将代码从旧版本或旧框架迁移到 Moirai Framework。

## 参数
- $SOURCE: 源代码路径
- $TARGET: 目标路径
- $TYPE: 迁移类型（可选：framework, version, platform）

## 迁移类型

### 1. 框架迁移
- 从其他框架迁移到 Moirai
- 适配框架 API
- 重构代码结构

### 2. 版本迁移
- Unity 版本升级
- 插件版本升级
- API 变更适配

### 3. 平台迁移
- 跨平台适配
- 平台特定代码处理
- 资源格式转换

## 迁移流程

### 1. 分析阶段
- 分析源代码结构
- 识别依赖关系
- 评估迁移难度

### 2. 规划阶段
- 制定迁移计划
- 确定迁移顺序
- 识别风险点

### 3. 执行阶段
- 逐步迁移
- 保持功能不变
- 及时测试

### 4. 验证阶段
- 功能测试
- 性能测试
- 回归测试

## 框架迁移指南

### 1. 服务系统迁移
```csharp
// 旧代码
public class OldService : MonoBehaviour
{
    void Start() { }
    void Update() { }
    void OnDestroy() { }
}

// 新代码：静态门面 + 可替换后端（后端派生 ServiceBase，OnInit 驱动）
[ProviderHandlerHost(typeof(I<Module>Service), typeof(Default<Module>Backend))]
public static partial class <Module>Service { }

internal sealed class Default<Module>Backend : ServiceBase, I<Module>Service
{
    protected override void OnInit() { }
    protected override void OnShutdown() { }
}
```

### 2. 事件系统迁移
```csharp
// 旧代码
public class OldEventSystem
{
    public delegate void EventHandler();
    public event EventHandler OnEvent;

    public void Raise()
    {
        OnEvent?.Invoke();
    }
}

// 新代码：struct 事件 + EventBus（in 参数零拷贝，订阅/退订成对）
[GameEvent]
public struct <EVENT>Event : IGameEvent { }

EventBus.Subscribe<<EVENT>Event>(On<EVENT>);
EventBus.Publish(new <EVENT>Event());
EventBus.Unsubscribe<<EVENT>Event>(On<EVENT>);
```

### 3. 资源管理迁移
```csharp
// 旧代码
var prefab = Resources.Load<GameObject>("path");
var instance = Instantiate(prefab);
Destroy(instance);

// 新代码
var instance = await AssetService.LoadGameObjectAsync("UI/MainMenu");
// 生命周期绑定到 AssetOwner 上时，租约随 Owner 一起回收；手动取用则显式 Release
```

### 4. UI 系统迁移
```csharp
// 旧代码
public class OldUI : MonoBehaviour
{
    void Show() { }
    void Hide() { }
}

// 新代码：派生 UIWindow + [Window]，生命周期钩子按 IUIWindowLifecycle 实现
[Window(EUILayer.UI)]
public sealed class NewUI : UIWindow
{
    public void OnOpened() { }      // 开启完成或停放复用后
    public void OnParked() { }      // 停放、绑定解绑后
    public void OnDestroyed() { }   // 视图与绑定释放后
}

// 打开：await UIService.OpenAsync<NewUI, UIEmptyArgs>("NewUI");
// 关闭：UIService.Close("NewUI");
```

## 版本迁移指南

### 1. Unity 版本升级
- API 变更适配
- 废弃 API 替换
- 新特性采用

### 2. 插件版本升级
- API 变更适配
- 配置更新
- 功能测试

## 平台迁移指南

### 1. 平台适配
- 平台特定代码隔离
- 条件编译
- 平台接口抽象

### 2. 资源适配
- 纹理格式
- 音频格式
- 模型格式

## 输出格式

```markdown
## 迁移报告

### 迁移信息
- 源路径：{source_path}
- 目标路径：{target_path}
- 迁移类型：{migration_type}

### 迁移内容

#### 1. [迁移项]
- **源代码**：[源代码]
- **目标代码**：[目标代码]
- **变更说明**：[说明]

### 迁移统计
- 代码行数：{line_count}
- 迁移时间：{time}

### 风险评估
- [风险1]
- [风险2]

### 测试建议
- [测试建议1]
- [测试建议2]

### 总结
- 迁移完成度：{completion}%
- 功能完整性：{functionality}%
- 建议：[后续建议]
```

请提供要迁移的代码，我会帮您完成迁移。
