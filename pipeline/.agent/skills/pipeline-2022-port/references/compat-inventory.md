# 16 档兼容差异逐条

基线：上游 `com.unity.pipeline@0.10.0-exp.1` → 本目录。差异重导方式见
[`porting-runbook.md`](porting-runbook.md) 第 2 节。

## 0. 判定总则

每个补丁只可能是三种命运之一：

| 命运 | 判据 | 动作 |
|---|---|---|
| **沿用** | 上游对应文件/构造未变，本地无改动 | 不动 |
| **作废** | 上游已加等价门控，或目标版本已移除该 API 依赖 | 删本地补丁，回归上游写法 |
| **重放** | 上游仍未覆盖 2022，本地改动仍必要 | 按锚点重贴，并复核 2022 行为 |

补充规则：

- 上游新加的门控（`#if UNITY_6000_*`）优先。若上游把某段包进 `UNITY_6000_0_OR_NEWER`，
  本地同名补丁立即作废。
- 行号会漂移，**锚点是唯一可靠定位**：manifest 里的 `anchor` 字符串必须在目标文件中唯一命中。
- 同一文件有多条补丁时按 P 编号升序应用；P15/P16 同文件，P16 依赖 P15 的 `UnregisterCollector` 结构。

## 1. 汇总

| # | 类别 | 文件 | 门控 | 2022 失效模式（不补时） |
|---|---|---|---|---|
| P01 | 包元数据 | `package.json` | — | UPM 判定最低版本 6000.0，2022 拒装/报不兼容 |
| P02 | 程序集 | `Editor/Unity.Pipeline.Editor.asmdef` | — | 空表达式在旧 UPM 下可能不生效，`MPPM_AVAILABLE` 不定义 |
| P03 | 元数据 | 全部 `.meta` | — | 上游 GUID 进入本包；importer 体缺失或格式不符 |
| P04 | 元数据 | 5 枚 Roslyn DLL `.meta` | — | Unity 2022 对 v3 的导入结果不可靠，平台设置可能丢失 |
| P05 | 清单 | `pipeline.plugin.json` | — | 6.x 可装、装配重名；或 2022 被判超范围 |
| P06 | 文档 | `CHANGELOG.md` | — | 版本记录与实际最低版本不符 |
| P07 | 文档 | 2 份 multiplayer 命令文档 | — | 文档声称只支持 6000.0，与包事实冲突 |
| P08 | 嵌套交付 | `PipelineRuntimeBuildProcessor.cs` | 目录探测 | Roslyn 目录定位错，构建期校验抛 `BuildFailedException` 中止构建 |
| P09 | 嵌套交付 | `ObsoleteCommandNamesFile.cs` | 文件探测 | 读不到侧车 JSON，旧命令名映射为空 |
| P10 | API 替换 | `AssetCommands.cs` | `UNITY_6000_0_OR_NEWER` | `PhysicsMaterial` 在 2022 不存在，Editor 程序集编不过 |
| P11 | API 替换 | `MaterialCommands.cs` | `UNITY_6000_0_OR_NEWER` | `Material.rawRenderQueue` 在 2022 不存在，编不过 |
| P12 | 行为回退 | `CaptureCommands.cs` | 反射 + 运行时兜底 | 2022 缺 `renderViewCallNeededInOnGUI`，Edit Mode 截图不重绘 |
| P13 | API 替换 | `EditorConsoleGroundTruth.cs` | `UNITY_6000_0_OR_NEWER` | `ConsoleWindowUtility` 在 2022 不可用，编不过 |
| P14 | API 替换 | `PipelineAnalytics.cs` | `UNITY_2023_2_OR_NEWER` | `IAnalytic`/`AnalyticInfo` 在 2022 不存在，编不过 |
| P15 | API 替换 | `PipelineTestRunner.cs` | `UNITY_6000_0_OR_NEWER` | 静态 `UnregisterTestCallback` 在 2022 测试框架不存在，编不过 |
| P16 | 线程模型 | `PipelineTestRunner.cs` | — | 定时器线程调 Unity API：可能抛主线程断言或静默丢清理 |

## 2. 包形状与元数据（P01–P07）

### P01 `package.json` 最低版本

- 位置：`package.json` 第 5 行；锚点 `"unity": "2022.3"`（上游写法 `"unity": "6000.0"`）。
- 上游：`"unity": "6000.0"`；移植：`"unity": "2022.3"`。
- 说明：只写主次版本，patch 版本由 `pipeline.plugin.json.minUnityVersion = 2022.3.12` 收紧。
  安装布局下这份 `package.json` 会被安装器重写，但直连/嵌套布局仍以它为准，必须改。

### P02 `versionDefines` 空表达式

- 位置：`Editor/Unity.Pipeline.Editor.asmdef` 第 22 行；锚点 `"expression": "0.0.0"`（上游为空串）。
- 上游：

  ```json
  { "name": "com.unity.multiplayer.playmode", "expression": "", "define": "MPPM_AVAILABLE" }
  ```

- 移植：

  ```json
  { "name": "com.unity.multiplayer.playmode", "expression": "0.0.0", "define": "MPPM_AVAILABLE" }
  ```

- 为什么：旧 UPM 对空版本表达式的解析不可靠，`MPPM_AVAILABLE` 可能永不定义。`0.0.0` 表示"任意版本"，
  在 2022 与 6.x 上语义一致。
- 安全边界：真正消费该宏的代码同时还带 `UNITY_6000_3_OR_NEWER` / `UNITY_6000_6_OR_NEWER`，
  2022 下即使宏被定义也不会编进 6.x-only 分支。
- 可删条件：上游把表达式改成 `0.0.0` 或给出 2022 可解析的等价写法。

### P03 全部 `.meta` 重生成

- 数量：350 份（文件 + 目录）。上游 tarball 的 `.meta` 有两种形态：仅 `fileFormatVersion`+`guid`，
  或带完整 importer 体；本目录统一为 Unity 2022 生成的完整体 + 新 GUID。
- 为什么新 GUID：vendored 包与官方同名包可能在同一台机器/同一 Hub 的不同工程共存；
  复用上游 GUID 会与 `Library/PackageCache` 里的官方副本撞车。管道包不使用 GUID 互相引用
  （asmdef 按名字引用、DLL 按文件名引用），重分配无资产迁移成本。
- 做法与模板见 [`meta-policy.md`](meta-policy.md)。**不要**把上游 `.meta` 原样复制回来。

### P04 5 枚 Roslyn DLL 的 PluginImporter v2

- 文件：`Runtime/Plugins/CodeAnalysis/` 下
  `UnityPipeline.Microsoft.CodeAnalysis.dll`、`.CSharp.dll`、
  `UnityPipeline.System.Collections.Immutable.dll`、
  `UnityPipeline.System.Reflection.Metadata.dll`、
  `UnityPipeline.System.Runtime.CompilerServices.Unsafe.dll`。
- 上游 `serializedVersion: 3`（Unity 6 的 map 形态）→ 移植 `serializedVersion: 2`（列表形态）。
- 必须逐字保留 `defineConstraints` 四条与平台开关，否则 DLL 会在不该编的平台上参与编译，
  或绕过 Runtime 程序集的 `defineConstraints` 约束。
- canonical 模板与三个已知不一致见 [`meta-policy.md`](meta-policy.md) 第 3 节。

### P05 插件清单

- 文件：`pipeline.plugin.json`（本仓库新增，不属于上游）。
- 必填：`version` 跟随上游（当前 `0.10.0-exp.1`）、`minUnityVersion = 2022.3.12`、
  `maxUnityVersion = 6000.0.0`、`upmDependencies` 两枚（mono-cecil / newtonsoft-json）。
- `description` 里写死"16 档"只是叙述；实际档数以 `patch-manifest.json` 为准，升级后要同步改。

### P06 CHANGELOG

- 位置：`CHANGELOG.md` 第 9 行起，`## [0.10.0-exp.1]` 段内新增 `### Compatibility`。
- 内容五条：最低版本 2022.3、legacy analytics/physics 类型、Game view 重绘、Console/Test Framework API、
  DLL 的 v2 importer。
- 升级时把新版本段照抄上游，再在其下追加本轮的 Compatibility 条目；不要改写上游历史段。

### P07 文档措辞

- `Documentation~/commands/multiplayer-play-mode.md` 第 32 行、`multiplayer-roles.md` 第 23 行：
  “still supports 6000.0” → “still supports Unity 2022.3”。
- 只改这两处"整包最低版本"的陈述；命令可用性门控（`UNITY_6000_*` / MPPM）说明保持原样。

## 3. 嵌套交付（P08–P09）

### P08 Roslyn 目录定位

- 位置：`Editor/BuildProcessors/PipelineRuntimeBuildProcessor.cs` 第 392–404 行；
  锚点 `Nesting compat`（上游写法 `codeAnalysisDir = Path.Combine(packageInfo.resolvedPath, CodeAnalysisRelDir);`）。
- 上游：

  ```csharp
  codeAnalysisDir = Path.Combine(packageInfo.resolvedPath, CodeAnalysisRelDir);
  ```

- 移植：

  ```csharp
  var root = packageInfo.resolvedPath;
  var candidate = Path.Combine(root, CodeAnalysisRelDir);
  if (!Directory.Exists(candidate))
  {
      root = Path.Combine(root, "pipeline");
      candidate = Path.Combine(root, CodeAnalysisRelDir);
  }
  codeAnalysisDir = candidate;
  ```

- 为什么：嵌套布局下 `PackageInfo.FindForAssembly` 返回外层包根
  （`com.moirai.framework.plugin/`），Roslyn 目录实际在 `pipeline/Runtime/Plugins/CodeAnalysis`。
- 复核：两种布局各跑一次构建；`VerifyBundledChecksums()` 在定位失败或 DLL 缺失时抛
  `BuildFailedException` 中止构建，必须看日志确认路径命中正确目录（不是"没报错"即过）。

### P09 旧命令名侧车

- 位置：`Editor/ObsoleteCommandNamesFile.cs` 第 28–35 行；
  锚点 `File.Exists(Path.Combine(root, "Editor", FileName))`（上游写法 `Path.Combine(package.resolvedPath, "Editor", FileName)`）。
- 移植：先探 `root/Editor/ObsoleteCommandNames.json`，不存在则回退 `root/pipeline/Editor/...`。
- 失败表现：读不到时返回 null 并 `Debug.LogError("Pipeline: could not read …")`；旧命令名映射为空，
  客户端旧名调用变成 unknown command（错误只在 Editor 日志里，不在命令响应里）。

## 4. 2022 API 替换（P10–P15）

### P10 物理材质类型

- 位置：`Editor/Commands/Assets/AssetCommands.cs` 第 11–15、64、98、103、600 行；
  锚点 `using PipelinePhysicsMaterial = UnityEngine.PhysicMaterial;`（上游直接 `typeof(PhysicsMaterial)`）。
- 移植：文件头加别名，全文件只认别名：

  ```csharp
  #if UNITY_6000_0_OR_NEWER
  using PipelinePhysicsMaterial = UnityEngine.PhysicsMaterial;
  #else
  using PipelinePhysicsMaterial = UnityEngine.PhysicMaterial;
  #endif
  ```

- 为什么：Unity 6 把 `PhysicMaterial` 改名为 `PhysicsMaterial`，2022 只有旧名。
  磁盘扩展名两边都是 `.physicMaterial`（`CreateAsset` 拒绝 `.physicsMaterial`），归一化逻辑不变。
- 复核：`asset create` 新建物理材质，`type=PhysicMaterial` 与 `type=PhysicsMaterial` 两种拼写都能解析。
- 可删条件：上游自身引入 `#if` 别名或最低版本抬到 6000。

### P11 材质渲染队列

- 位置：`Editor/Commands/Materials/MaterialCommands.cs` 第 51、233–241 行；
  锚点 `private static int GetRawRenderQueue(Material mat)`（上游写法 `RenderQueue = mat.rawRenderQueue;`）。
- 上游：`RenderQueue = mat.rawRenderQueue;`
- 移植：

  ```csharp
  RenderQueue = GetRawRenderQueue(mat),
  …
  private static int GetRawRenderQueue(Material mat)
  {
  #if UNITY_6000_0_OR_NEWER
      return mat.rawRenderQueue;
  #else
      return new SerializedObject(mat).FindProperty("m_CustomRenderQueue").intValue;
  #endif
  }
  ```

- 为什么：`rawRenderQueue` 是 Unity 6 新增；2022 只能读序列化字段。
  未显式覆盖时 `m_CustomRenderQueue` 为 `-1`，与 `rawRenderQueue = -1` 的"继承"契约一致。
- 复核：读一个未覆盖 queue 的材质，`renderQueue` 应为 `-1`；`material set_properties` 传 `renderQueue:-1` 往返后仍为 `-1`。

### P12 Game view 重绘判据

- 位置：`Editor/Commands/Capture/CaptureCommands.cs` 第 820–827 行；
  锚点 `return rendersInGui ?? !EditorApplication.isPlaying;`。
- 上游：读 `UnityEditor.PlayModeView.renderViewCallNeededInOnGUI`（静态、非公开），
  属性不存在时返回 `null`，`as bool? == true` 判 false。
- 移植：

  ```csharp
  var rendersInGui = playModeView?.GetProperty("renderViewCallNeededInOnGUI", …)
      ?.GetValue(null) as bool?;
  return rendersInGui ?? !EditorApplication.isPlaying;
  ```

- 为什么：移植按 2022 的 PlayModeView 不含该属性处理；Edit Mode 的 Game view 直接从 `OnGUI` 绘制，
  因此属性缺失时按"非播放态即需要重绘"兜底。该兜底在 2022 的 Play Mode 返回 `false`（保守等待下一帧），
  只在 Edit Mode 返回 `true`。
- 复核：2022 下对 Game view 做 `capture game_view`，Edit Mode 与 Play Mode 各一张，画面非黑。
- 可删条件：上游改为不依赖该内部属性，或给出 2022 可用的公开判据。

### P13 控制台计数

- 位置：`Editor/Console/EditorConsoleGroundTruth.cs`；锚点 `static bool TryGetConsoleLogCounts(out int errors`；
  上游写法 `ConsoleWindowUtility.GetConsoleLogCounts(...)` + `consoleLogsChanged`。
- 上游：`ConsoleWindowUtility.GetConsoleLogCounts(out errors, out warnings, out logs)` +
  订阅 `consoleLogsChanged` 缩短采样等待。
- 移植（`#if !UNITY_6000_0_OR_NEWER`）：
  - 反射取 `UnityEditor.LogEntries.GetCountsByType(ref int, ref int, ref int)`，静态私有；
  - 取消 `consoleLogsChanged` 订阅，只保留 `EditorApplication.update` 采样；
  - `TryGetConsoleLogCounts` 失败时置 `s_CountsDisabled` 并打一条 warning，
    把 `ConsoleLogCapture.GroundTruth` 置 null（间隙检测降级，不误报）。
- 为什么：2022 不含 `ConsoleWindowUtility` 的公开计数入口（以 6000.0 为分界）；
  `LogEntries` 是当时唯一可反射的真相源。
- 复核：2022 下向控制台写入 1 条 error/1 条 warning/1 条 log，`console status` 计数一致；
  反射失败场景（人为改签名）只降级不抛。
- 可删条件：上游提供 2022 可用的公开计数 API，或放弃 ground truth。

### P14 分析事件（legacy API）

- 位置：`Editor/PipelineAnalytics.cs` 第 10–12、72–120、约 475 行起三处特性；
  锚点 `private static void SendLegacy(IAnalytic analytic)`。
- 上游：`IAnalytic` + `[AnalyticInfo(...)]` + `EditorAnalytics.SendAnalytic`（2023.2 起的新 API）。
- 移植（`#if !UNITY_2023_2_OR_NEWER`）：
  - `using IAnalytic = Unity.Pipeline.Editor.PipelineAnalytics.ILegacyAnalytic;`
  - 本地接口 `ILegacyAnalytic { public interface IData { } bool TryGatherData(out IData, out Exception); }`
  - `SendLegacy`：`TryGatherData` → 按事件类型取 `eventName`/`eventsPerHour` →
    首次 `EditorAnalytics.RegisterEventWithLimit(...)` → `SendEventWithLimit(eventName, data)`；
  - 三个 `[AnalyticInfo]` 特性用 `#if UNITY_2023_2_OR_NEWER` 包住。
- 为什么：2022 的分析 API 面只到 legacy 限流接口；`IAnalytic` / `AnalyticInfo` 自 2023.2 起才存在。
  用别名而不是改类声明，可以让三个 Analytic 类在两条分支下共用同一份方法体。
- 复核：2022 下 `diagnostics recent_analytics` 能看到会话开始/命令执行事件；关闭
  `EditorAnalytics.enabled` 时不发送。
- 可删条件：最低支持版本 ≥ 2023.2（本包不为 2022 服务时才成立）。

### P15 测试回调注销

- 位置：`Editor/Testing/PipelineTestRunner.cs` 第 664–676 行；
  锚点 `UnregisterCallbacks`（上游写法 `TestRunnerApi.UnregisterTestCallback(collector)`）。
- 上游：静态 `TestRunnerApi.UnregisterTestCallback(collector)`。
- 移植（`#if !UNITY_6000_0_OR_NEWER`）：

  ```csharp
  var api = ScriptableObject.CreateInstance<TestRunnerApi>();
  try { api.UnregisterCallbacks(collector); }
  finally { UnityEngine.Object.DestroyImmediate(api); }
  ```

- 为什么：test-framework 1.1.33 只暴露实例方法 `UnregisterCallbacks`，未见静态入口（后续版本才加）；
  两者背后是同一份全局注册表，临时实例即可注销，不持有引用。
- 复核：连续两次 `run_tests` 不重复回调、不泄漏 collector（第二次结果只出现一份）。
- 可删条件：宿主最低 test-framework 提供静态入口。

## 5. 线程模型（P16）

### P16 超时取消回主线程

- 位置：`Editor/Testing/PipelineTestRunner.cs` 第 187–190、240–245 行；
  锚点 `collector.Cancel`（上游写法 `cts.Token.Register(() =>`）。
- 上游：

  ```csharp
  cts.Token.Register(() =>
  {
      Debug.Log("[PipelineTestRunner] Test execution timed out, cancelling...");
      InvalidatePreviousRun();
  });
  ```

- 移植：

  ```csharp
  cts.Token.Register(collector.Cancel);
  …
  catch (OperationCanceledException)
  {
      Debug.Log("[PipelineTestRunner] Test execution timed out, cancelling...");
      InvalidatePreviousRun();
      return CreateErrorResponse(…);
  }
  ```

- 为什么：`CancellationToken.Register` 的回调在线程池线程执行，而 `Debug.Log` 与
  `TestRunnerApi`/AssetDatabase 都是主线程 API。这属于未定义用法：可能抛
  “can only be called from the main thread”，也可能在域重载边界上静默丢掉清理。
  改法：超时线程只置 `collector.Cancel`（字段 + `TaskCompletionSource`），
  真正的注销与失效在主线程 `catch` 里做。
- 复核：把 `timeout` 设成 1 秒跑一个长 PlayMode 测试，确认返回超时错误、控制台只有一条
  timeout 日志、后续 `run_tests` 正常。
- 可删条件：上游把取消回调改成主线程调度（例如 `EditorApplication.delayCall`）后再删；
  仅因为"较新测试框架允许后台注销"不足以证明 `Debug.Log` 也安全。

## 6. 上游吸收后的清理顺序

1. 先删 P14/P13/P15/P10/P11 这类纯 API 门控（上游一旦覆盖即无用）。
2. 再评估 P12：上游若换判据，删本地回退。
3. P16 最后评估；它是行为修复，不以版本为唯一判据。
4. P08/P09 只在确认安装器不再产生嵌套布局时才可删——目前两种布局都支持，保留。
5. P01/P02/P05/P06/P07 属移植身份，不随上游吸收消失；每轮按新版本改值。
