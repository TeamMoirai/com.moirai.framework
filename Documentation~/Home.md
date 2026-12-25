# Moirai Framework

> Unity 全平台商业化游戏框架——服务化架构、高性能异步、热更新就绪。

欢迎来到 Moirai Framework 的 GitHub Wiki。本 Wiki 由仓库的 [`Documentation~/`](https://github.com/TeamMoirai/com.moirai.framework/tree/master/Documentation~) 目录在 push 到 `master` 时自动同步生成——**请勿直接在 Wiki 页面上编辑**，任何改动都会在下一次同步时被覆盖。

## 简介

**Moirai Framework** 是一个以「服务契约 + 编译期生成」为骨架的 Unity 客户端框架。每个子系统收敛为唯一契约接口，接线与样板代码由源生成器产出，测试与验收口径以可执行守卫落地。它面向需要长期迭代、多人协作的项目：替换后端不动消费方，接口漂移在编译期暴露，每笔提交留下可复现的判绿证据。三方兼容实现不堆进框架本体，而是外置为按宏门控的插件包。

### 核心特性

- **契约化服务架构** — 每个服务以唯一 `I*Service` 接口对外，后端直接实现契约并注册进服务世界；换后端不改消费方，默认语义走接口默认方法（DIM）。
- **源生成器与分析器** — 8 个 Roslyn 组件：6 个源生成器（门面装配、服务依赖、存档 schema、窗口/UI 绑定/UI 路由注册）+ 2 个分析器（HotPath 装箱检查、EventBus 使用规范）。
- **服务世界与作用域** — `ServiceWorld` 可构造隔离世界；App / Scene / Gameplay 三级作用域决定生命周期，场景卸载自动清理。
- **零 GC 内存池** — 页式内存池配非托管元数据，按在用量自适应水位线，三档预算驱逐。
- **异常分级与故障隔离** — Editor / Development 上抛 fail-fast，发布构建记录后隔离续跑。
- **插件化三方后端** — 日志、字符串、补间、网络对象、音频、存档的可选实现外置为 `Moirai.Plugin.*` 插件包。
- **可执行的验证纪律** — 测试分层与判绿口径钉成可执行守卫，0 失败才算通过。

## 快速开始

环境要求：Unity 2022.3+（包地板）/ Unity 6000.3（工程验证基线），API Compatibility Level 必须为 **.NET Standard 2.1**，依赖 [Odin Inspector](https://assetstore.unity.com/packages/tools/utilities/odin-inspector-and-serializer-89041)。

三种安装方式（一键安装 / Open UPM / 手动）的逐步说明与截图、装完后的初始设置与运行流程，见 **[Install.md](Install.md)**。

项目主页（安装徽章、架构图、编辑器工具清单、生态依赖）见仓库 [README](https://github.com/TeamMoirai/com.moirai.framework#readme)。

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
| [Timer](Timer.md) | 双引擎计时器：四级时间轮（按秒）+ 帧计时（按帧）两条独立泳道、版本化泳道句柄 |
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
| [Testing](Testing.md) | 测试规范：分层归属、用例规范、运行通道、覆盖率统计、发布出口准则 |
| [EventBusAnalyzer](EventBusAnalyzer.md) | EventBus 使用规范分析器：MA7xxx 诊断规则、订阅/退订配对 |
| [PackageManager](PackageManager.md) | 分支作包源的插件包管理器：按目录稀疏检出装卸、依赖闭包规划 |
| [CodeComments](CodeComments.md) | 文档注释规范：`summary` 一句话、`remarks` 放调用方不变量 |
| [Threading](Threading.md) | 线程模型硬规则：主线程限调用、后台线程经 `MainThreadDispatcher` 切回 |
| [IoResilience](IoResilience.md) | IO 类后端韧性边界：读写超时/重试口径、幂等声明、熔断复用 |

## 相关资源

- [UniTask](https://github.com/Cysharp/UniTask) — 高效、无分配的异步/等待集成
- [YooAsset](https://github.com/tuyoogame/YooAsset) — 资源管理系统（资源默认后端）
- [HybridCLR](https://github.com/focus-creative-games/hybridclr) — Unity 全平台原生 C# 热更方案
- [Luban](https://github.com/focus-creative-games/luban) — 游戏配置解决方案
- [Obfuz](https://github.com/focus-creative-games/obfuz) — 兼容热更新的代码混淆加固方案
