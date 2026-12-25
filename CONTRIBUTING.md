# 贡献指南

感谢参与 Moirai Framework 的开发。本文收录贡献代码前需要了解的流程与全仓一致的代码约定。

## 开发流程

1. Fork / 拉取仓库，从 `master` 切出功能分支。
2. 模块文档只有中文一份，落在 `Documentation~/<模块>.md`；公共 API 变更同步对应那一篇（口径见 `.agent/skills/moirai-conventions/references/release.md`）。
3. 变更记入 [CHANGELOG.md](CHANGELOG.md) 的 `[Unreleased]` 段——格式遵循 Keep a Changelog，只记尚未发行的净结果，具体排版规则见该文件头部说明。
4. 提交信息两段式：subject 一行 `type(scope): 中文摘要` 说清净结果，正文至多 3 行要点（为什么改 / 边界与不变式 / 未验证事项与收口指针），整条 100 字以内、subject ≤ 50 字为宜（100 字硬上限）。类型沿用 Conventional Commits（feat/fix/refactor/chore/docs/test/perf）；细则与发版口径见 `.agent/skills/moirai-conventions/references/release.md`。
5. 提交前跑测试（见 [Testing 文档](Documentation~/Testing.md)），确认既有用例不红。
6. 搬目录/改文件名的提交按 `.agent/skills/moirai-conventions/references/gates/metas-pairing.md` 核 `.meta` 成对与 GUID 身份；符号改名另按 `.agent/skills/moirai-conventions/references/gates/symbol-truth.md` 核符号真名（本地量具 `.agent/skills/moirai-conventions/scripts/check_config_surface.py`）。两份口径都写明自己的量程与检不出的形状——「没报错」不等于「有人替你守着」。

## 测试约定

**Wiki 与文档源（`Documentation~/`）**：模块文档的权威源是 `Documentation~/`，push 到 `master` 时由 [.github/workflows/wiki.yaml](.github/workflows/wiki.yaml) 自动同步发布到 GitHub Wiki。**不要直接编辑 Wiki 页面**——直接在 Wiki 上新建或修改的页面会在下一次同步时被覆盖（`rsync --delete`）；改文档请改 `Documentation~/` 下对应的 `.md` 文件。Wiki 仓库由工作流自动检测：未初始化或 Wikis 功能未启用时同步会明确报错并给指引——需在仓库 Settings → Features 勾选 Wikis，然后在 Wiki 页面手动创建第一页（如 Home），这是唯一的一次性人工步骤（GitHub 没有 API 能替 token 首建 wiki 仓库），之后 push master 即自动同步。

**内部状态走 internal，不走反射。** 测试要读或写被测对象的内部状态时，**不用反射取字段/属性**，而是把该成员的访问级别从 `private` 改成 `internal`。本包 `Runtime/AssemblyInfo.cs` 已给 `Moirai.Atropos.Editor` 与三个测试程序集（`.Tests.EditorMode` / `.Tests.PlayMode` / `.Tests.Player`）声明了 `InternalsVisibleTo`，`internal` 成员对测试天然可见。

```csharp
// ✗ 反射写私有序列化字段：字段改名不会编译报错，测试要到运行期 GetField 返回 null 才炸
typeof(AudioGroupConfig)
    .GetField("m_MaxChannelCeiling", BindingFlags.Instance | BindingFlags.NonPublic)
    .SetValue(config, 4096);

// ✓ 成员开一档可见性，测试按普通字段读写
[SerializeField, Min(1)] internal int m_MaxChannelCeiling = HARD_CHANNEL_CEILING_DEFAULT;
// ...
config.m_MaxChannelCeiling = 4096;
```

- **事件命名走 `onMainSceneChanged`／`onProcedureChanged` 这类形状**（`on` + PascalCase，与 `Client.sln.DotSettings` 的 Events 规则同口径）。生命周期覆写点是另一档：`protected virtual On*`（`OnInit`/`OnShutdown`），别混用。
- **序列化字段同样适用**：`internal` 不影响 Unity 序列化（`[SerializeField]` 不要求 `private`），命名前缀仍按 `m_` / `s_` / `_` 的私有家族口径走。
- **已有窄接缝的不放开字段**：换入/换出服务后端一律走 `ProviderHandlerHostGenerator` 生成的 `XxxService.Internal_PeekHandler()`（只读窥视）/ `Internal_UseHandler(next)`（替换默认世界的 App 绑定并返回旧绑定，桩须派生 `ServiceBase`；用法见 `Tests/EditorMode/Service/Kernel/ServiceHostFixture.cs`）。服务门面没有 `s_Handler` 槽，工具处理器宿主的 `s_Handler` 保持 `private`。
- **`UIService` 是静态门面**（`[ProviderHandlerHost(typeof(IUIService))]`，业务代码统一 `UIService.X()`）：后端由 `UIServiceBuilder` 装配并经容器注册；测试经 `UIService.Internal_UseHandler(next)` 换入桩后端（须派生 `ServiceBase`）。

完整的分层归属、用例规范与覆盖率门禁见 **[Testing 文档](Documentation~/Testing.md)**。

## 订阅/派发异常分级约定

热路径上「订户 / 回调 / 派发」抛异常时，框架采用**同一套分级策略**：唯一编译期策略源是
`FrameworkExceptionPolicy.RethrowInDevelopment`（`Runtime/Kernel/GameException/FrameworkExceptionPolicy.cs`）。这些消费点同在 `Moirai.Atropos` 程序集内，统一引用同一个 `const`，不再各自声明 `#if`：

| 构建 | 行为 |
|------|------|
| `UNITY_EDITOR` / `DEVELOPMENT_BUILD` | `LogUtility.Fatal` 记录后**上抛**（fail-fast，缺陷第一时间暴露） |
| 发布构建 | `Fatal` 记录后**隔离续跑**（单订户/单回调/单事件不拖垮同轮其余项） |

| 消费点别名 / 转出字段 | 文件 | 范围 |
|------|------|------|
| `PlayerLoopDriver.RETHROW_SUBSCRIBER_EXCEPTIONS` | `Runtime/Kernel/GameApp/PlayerLoop/PlayerLoopDriver.cs` | 帧订阅 Handler / 核心钩子旁路 |
| `ServiceScope.RETHROW_TICK_EXCEPTIONS` | `Runtime/Kernel/Internal/ServiceScope.cs` | 服务 Tick / 拦截器（否决通道 `OnServiceRegistering` 除外：抛出即拒绝注册，不被隔离） |
| `EventDispatchPolicy.RethrowDispatchExceptions` | `Runtime/Kernel/Events/EventDispatchPolicy.cs` | 事件回调、逐回调异常隔离（公开 `static readonly` 转出字段，保持原公开签名） |
| `TaskRunner.RETHROW_TASK_EXCEPTIONS` | `Runtime/Kernel/Tasks/Components/TaskRunner.cs` | 任务/序列系统回调 |
| `MemoryPoolRegistry.RETHROW_POOL_EXCEPTIONS` | `Runtime/Kernel/MemoryPool/MemoryPoolRegistry.cs` | 池回调与正式包主线程守卫基线 |
| `MainThreadDispatcher.RETHROW_TASK_EXCEPTIONS` | `Runtime/Foundation/Utilities/Threading/MainThreadDispatcher.cs` | 主线程泵送任务异常分级 |

**维护规则**：调整分级语义或编译条件只改 `FrameworkExceptionPolicy.cs` 一处，不同步改各别名；`EventDispatchPolicy.RethrowDispatchExceptions` 保持 `public static readonly bool`，不得改为 `const`（避免向外部程序集内联旧值）。

**明确例外（无条件隔离，不参与 RETHROW）：**

- `PlayerLoopDriver.InvokeAllQuarantined`：`ApplicationQuit` / `Destroy` / Focus / Pause 等低频生命周期广播 — 截断等于漏掉后续释放/存档
- 事件队列 `ProcessEventQueue` 的 leftover `Dispose`：失败后的资源卫生，不按业务异常分级

改其中任一常量的语义或级别时，**五处常量 + 本节约定 + CHANGELOG** 一并更新。
