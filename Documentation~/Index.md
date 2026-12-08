# Moirai Framework 文档

> Unity 全平台商业化游戏框架——服务化架构、高性能异步、热更新就绪。

欢迎使用 Moirai Framework。本索引覆盖安装、功能服务、核心工具与工程规范；模块文档按主题分节（常见顺序：核心特性 → 核心类型 → 快速上手 → 进阶用法 → 注意事项），规范类文档按主题组织。

- 项目主页与安装入口见 [主 README](../README.md)

---

## 开始使用

| 文档 | 说明 |
|------|------|
| [Install](Install.md) | 安装与运行：三种安装方式、初始设置、编辑器与打包运行流程 |

## 功能服务

| 文档 | 说明 |
|------|------|
| [Kernel](Kernel.md) | 服务系统基座：`ServiceWorld` 服务世界、`GameServices` 注册/查找/作用域、`[ServiceDependency]` 依赖拓扑初始化 |
| [Asset](Asset.md) | 基于 YooAsset 的资源管理：同步/异步加载、引用计数、加密、子精灵 |
| [UI](UI.md) | 商业化 UI 框架：栈式窗口、多后端、模态压制、导航、MVVM 绑定代码生成 |
| [Audio](Audio.md) | 音频系统：分类管理、AudioAgent 代理播放、混音器、淡入淡出、句柄控制 |
| [Localization](Localization.md) | 本地化：文本/图片/音频/Timeline 多类型注入、Google 翻译集成 |
| [ConfigTable](ConfigTable.md) | Luban 配置表集成：表加载与懒加载访问、转表工具链 |
| [Procedure](Procedure.md) | 游戏流程管理：启动链、可配置流程、自包含状态机 |
| [Input](Input.md) | 多平台输入抽象：Input System / 旧版输入 / 移动端 UI 触控、按键提示 |
| [Save](Save.md) | 可插拔存档系统：多数据块容器、四后端序列化、AES 加密、版本迁移、无代码组件保存、云同步 |
| [Scene](Scene.md) | 场景管理：基于 YooAsset SceneHandle 的异步加载/激活/卸载 |
| [Timer](Timer.md) | 双引擎计时器：四级时间轮（按秒）+ 帧计时（按帧）两条独立泳道、版本化泳道句柄、独立预热、真实并发峰值统计 |
| [ObjectPool](ObjectPool.md) | 服务级对象池：单次/多次 Spawn 池、GameObject 池 |
| [Debugger](Debugger.md) | 运行时调试器：可注册调试窗口、日志回放 |

## 核心工具

| 文档 | 说明 |
|------|------|
| [Singleton](Singleton.md) | 单例系统：纯 C# / MonoBehaviour / 注册式单例基类家族 |
| [MemoryPool](MemoryPool.md) | 零 GC 页式内存池：非托管元数据、EWMA 自适应水位线 |
| [GameApp](GameApp.md) | Unity 生命周期代理：协程托管、帧更新注入、引擎事件注入 |
| [PlayerLoopDriver](PlayerLoopDriver.md) | 剥离 Mono 的 PlayerLoop 逻辑驱动：零分配 Handler、注入/恢复、编辑器可视化 |
| [StringUtility](StringUtility.md) | 字符串格式化与构建：可插拔 Handler、池化 StringBuilder |
| [JsonUtility](JsonUtility.md) | JSON 序列化/反序列化：可插拔 Handler、字节快速通路 |
| [ObjectUtility](ObjectUtility.md) | 对象实例化/销毁：可插拔 Handler、联网感知 |
| [TweenUtility](TweenUtility.md) | 缓动动画：可插拔引擎（自研/PrimeTween/LitMotion）、统一缓动参数 |

## 工程与规范

| 文档 | 说明 |
|------|------|
| [Testing](Testing.md) | 测试规范：分层归属、用例规范、运行通道、覆盖率统计（只针对 Runtime 公共 API，非发布门禁）、发布出口准则 |
| [EventBusAnalyzer](EventBusAnalyzer.md) | EventBus 使用规范分析器：MA7xxx 诊断规则、订阅/退订配对、`.editorconfig` 调级 |
| [PackageManager](PackageManager.md) | 分支作包源的插件包管理器：按目录稀疏检出装卸、外部依赖归属台账、依赖闭包规划 |
| [CodeComments](CodeComments.md) | 文档注释规范：`summary` 一句话、`remarks` 放调用方不变量、叙述禁入、`example` 用法示例 |
| [BackendNamingRollout](BackendNamingRollout.md) | 可替换后端命名收敛方案：目标、分阶段任务、责任矩阵、时间节点、依赖项与风险应对（规范正文见 `.agent/skills/moirai-conventions/references/backend-naming.md`） |
| [BackendNamingInventory](BackendNamingInventory.md) | 存量盘点与角色映射：87 项类型清单、逐模块复核结论、豁免清单草案 |
| [BackendNamingGate](BackendNamingGate.md) | 命名守卫用法与灰度到全量的升级路径：A1–A10 覆盖、退出码、CI 接入与验收记录 |
| [Threading](Threading.md) | 线程模型硬规则：门面与 Handler 公共 API 主线程限调用、后台线程经 `MainThreadDispatcher` 切回、后端回调亲和性 |
| [IoResilience](IoResilience.md) | IO 类后端韧性边界：读写超时/重试口径、幂等声明（未声明按不幂等）、熔断复用与结果语义映射 |
| [AGENTS](../AGENTS.md) | AI 协作入口：代码地图、配置与测试的硬约束、常用命令指针（细则不在此复述） |
| [CONTRIBUTING](../CONTRIBUTING.md) | 贡献流程、测试约定、订阅/派发异常分级 |

---
[« 返回主 README](../README.md)
