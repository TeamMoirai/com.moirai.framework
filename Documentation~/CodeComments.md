# CodeComments 文档注释规范

> `summary` 一句话说清「是什么」；调用方必须知道的不变量进 `remarks`（一条一行）；用法进 `example`；变更史与过程叙事不进代码；**换行是排版手段，不是违规**。

适用于包内全部 C# 文件（`Runtime/`、`Editor/`、`Tests/`、`SourceGenerators/Source~/`、`Templates~`）。口径参考 Microsoft .NET API 文档惯例（`summary` 陈义、`remarks` 补充、`example` 用法、覆写用 `inheritdoc`）与 Google C# Style Guide 的「注释描述是什么，不描述怎么做、为何这么做」。

## 规则

### R1 `summary` = 一句话

- **类、结构体（含 `readonly`/`ref` 变体）、接口、枚举、record 等类型与方法用三行式**：一律**严格三行**——`/// <summary>`、内容、`/// </summary>` 各占一行，不用单行内联；方法（含接口方法、显式接口实现与构造函数）同样适用；内容 1~2 行，长句按语义断行（`<br />`）。
- **其余（属性 / 字段 / 枚举成员 / 事件等）一律单行内联**：`/// <summary>一句话</summary>`，保持紧凑。
- 只答「是什么 / 做什么」，用第三人称动词短语；设计动因、历史背景、评审过程一律外移（R2/R3）。
- summary 是单段，不套 `<para>`；行内引用用 `<c>`、`<see cref="…"/>`、`<paramref name="…"/>`。

### R2 `remarks` = 调用方必须知道的不变量（≤6 条，可省）

放：线程/时序约束、性能承诺（0-GC、帧预算）、生命周期配对（谁 Acquire 谁 Release）、降级与失败语义、幂等性、协议文件与关键调用顺序。

不放：设计动因、评审结论、历史沿革、事故复盘。**一条一行**：一条不变量占一行，长条目可续行（续行以 `<br />` 结尾、末行不加）；确有两个以上主题时用 `<para>` 分组。**调用方可感知的信息必须保留**——精简是压缩，不是删除。

### R3 叙述禁入（任何标签内）

❌ 日期（`2026-09-28`）；提交号 / PR 号 / 分支名；`CHANGELOG` 引用；`实测`、`实证`、`复现`、`事故`、`教训`、`评审`、`先红后绿`、`红态`、`绿态`、`回归锁` 一类过程叙事；`原为 X，现改为 Y` 变更史。

这些内容的归宿是 `CHANGELOG.md`、提交信息与评审底稿。代码里只留能读懂契约的话。

### R4 `example` 允许且鼓励（≤15 行）

✅ 短用法示例进 `<example>` + `<code lang="csharp">`，与单测呼应；❌ 把示例写成完整业务流程。

### R5 结构化标签

`<param>` 一行、不复述类型；`<returns>` 一行；会抛的地方写 `<exception cref="…">`；覆写优先 `<inheritdoc/>`，只补差异。

### R6 语言

中文叙述（与现状一致）；类型名、成员名、路径、协议字段保持原文；不中英混排堆叠。

### R7 排版：换行是手段，不是违规

- **单行 ≤120 字符**（中文按 1 字符计）。超限就按语义断行，别把三条约束挤成一条 200+ 字符的长条行。
- 同段换行用 `<br />`（行末加，最后一行不加）；分段用 `<para>` 包住整段——只在确有 2 个以上主题时才分段，别把一两句话拆成碎段。
- `<code>` / `<example>` 内是预格式文本，**不受行宽限制**，也不要动里面的换行与缩进。
- 断行不得切开行内标签（`<see cref="…"/>`、`<c>…</c>`、`<paramref name="…"/>`）。

## ✅ / ❌ 对照

### 表面与换行（同一份内容，两种排布）

❌ 反例：约束挤成一条长条行（读源码时要么横向滚动，要么靠编辑器折行）：

```csharp
/// <remarks>
/// 服务契约宿主不持有静态槽：生成 IsValid、Handler（只读）、Internal_PeekHandler 与 RequireHandler（缓存落空走懒装配，世界未就绪抛 GameException），读面统一走 AppServiceCache<T>（默认世界引用 + AppBindingVersion 判失效）；默认工厂三档：声明 DefaultHandlerType 时生成器生成 CreateDefaultHandler 兜底工厂，非法声明（未继承处理器类型/抽象/无可访问无参构造）报 MA1003；手写 CreateDefaultHandler 仍合法（引擎宏分派宿主），与声明默认共存时手写生效、声明冗余（MA1004）；懒加载先调 GetHandlerFromSettings、返回 null 回退默认工厂。
/// </remarks>
```

✅ 正例：一条一行，同段用 `<br />`，示例另挂 `<example>`：

```csharp
/// <summary>
/// 标记静态类为处理器宿主，由源生成器生成 <c>Handler</c> 属性与线程安全懒加载。
/// </summary>
/// <remarks>
/// 服务契约宿主不持有静态槽：生成 <c>IsValid</c>、<c>Handler</c>（只读）、<c>Internal_PeekHandler</c> 与 <c>RequireHandler</c>（缓存落空走懒装配，世界未就绪抛 <see cref="GameException"/>）。<br />
/// 读面统一走 <c>AppServiceCache&lt;T&gt;</c>（默认世界引用 + <c>AppBindingVersion</c> 判失效）。<br />
/// 默认工厂三档：声明 <c>DefaultHandlerType</c>（第二构造参数）时生成器生成 <c>CreateDefaultHandler</c> 兜底工厂，非法声明报 MA1003；手写 <c>CreateDefaultHandler</c> 仍合法（引擎宏分派宿主），与声明默认共存时手写生效、声明冗余（MA1004）。<br />
/// 懒加载先调 <c>GetHandlerFromSettings</c>、返回 null 回退默认工厂；工厂全缺（MA1001）时访问 <c>Handler</c> 抛异常；仅 <c>GetHandlerFromSettings</c>（MA1002）必须返回非空，null 即抛 <see cref="InvalidOperationException"/>。
/// </remarks>
/// <example>
/// <code>
/// [ProviderHandlerHost(typeof(LogHandler), typeof(DefaultLogHandler))]
/// public static partial class LogUtility
/// {
///     private static LogHandler GetHandlerFromSettings() => ...; // 可选：settings 优先，返回 null 回退声明的默认处理器
/// }
/// </code>
/// </example>
```

### 类级：把设计小作文压回契约

❌ 反例（类级 10 行 summary，背景 / 取向 / 语义三段铺陈）：

```csharp
/// <summary>
/// 池维护调度器：按帧节拍驱动各池的过期回收与容量回收。
/// <para>背景：…（为什么要有它，怎么演变来的）</para>
/// <para>取向：…（当初为什么这样实现）</para>
/// <para>语义：…（长段落解释）</para>
/// </summary>
```

✅ 正例：

```csharp
/// <summary>
/// 池维护调度器：按帧节拍驱动各池的过期回收与容量回收。
/// </summary>
/// <remarks>
/// 维护在 <c>PlayerLoop</c> 的更新阶段顺序执行，单帧回收批量有上限。
/// </remarks>
```

### 类级：协议契约进 `remarks`

❌ 反例（把背景 / 跨域重载 / 协议四文件 / 调用方义务 / 接单门 / 孤儿单 / 归属说明全塞进 32 行 summary）。

✅ 正例：

```csharp
/// <summary>
/// 请求式状态驱动：把编辑器当前状态压成一份快照交给调用方。
/// </summary>
/// <remarks>
/// 住 Editor 程序集，不进玩家包。<br />
/// 字段口径：<c>status</c> 为连接态、<c>compiling</c>/<c>domainReloadInProgress</c> 为忙碌位、<c>codeLoadCount</c> 判域重载。<br />
/// 心跳陈旧几秒即主线程没在跑 update；判活以 <c>lastHeartbeat</c> 为准，不要只看单次命令是否返回。
/// </remarks>
```

### 成员级：约束一条一行

❌ 反例：

```csharp
/// <summary>设置心跳超时。<para>这个值是用来判断玩家侧断连的，历史上因为过短误杀过，所以下限是 10 秒；目前默认取 600 秒。</para></summary>
```

✅ 正例：

```csharp
/// <summary>设置玩家侧心跳超时（秒）。</summary>
/// <remarks>下限 10 秒；低于下限按 10 秒取值。</remarks>
```

### 方法级：接口方法也用严格三行式

❌ 反例（单行内联写到方法上）：

```csharp
/// <summary>按可用分辨率列表中的索引设置分辨率。</summary>
void SetResolutionIndex(int index);
```

✅ 正例：

```csharp
/// <summary>
/// 按可用分辨率列表中的索引设置分辨率。
/// </summary>
void SetResolutionIndex(int index);
```

### 用法示例（`example`）

```csharp
/// <summary>按分类播放音频并返回代理句柄。</summary>
/// <example>
/// <code lang="csharp">
/// var agent = AudioService.Play(EAudioTrack.Bgm, "bgm_main", options);
/// agent.SetVolume(0.6f);
/// </code>
/// </example>
```

## 自查清单

- `summary` 是否一句话（≤3 行）？方法（含接口方法）是否严格三行式？
- 调用方必须知道的不变量是否都进了 `remarks`（线程 / 性能 / 配对 / 降级），且**一条一行**？
- 有没有 120 字符以上的长条行？有就按语义断行（`<br />` 同段、`<para>` 分段），别切开行内标签。
- 是否残留日期、提交号、`CHANGELOG` 引用或「实测/教训/评审」叙事？
- 是否有能一眼看懂的用法示例需要补 `example`？
- `param` / `returns` / `exception` 是否各一行、不复述类型？

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [Testing](Testing.md)
