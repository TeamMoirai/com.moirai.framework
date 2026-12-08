# 16 档兼容差异逐条

基线：上游 `com.unity.pipeline@1.0.1` → 本目录。差异重导方式见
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
- 1.0.0 的指令改造成了 `CommandContext` + `ExitCode` 形态；补丁要贴在新形态的对应位置，
  不能按 0.10.0 的行号硬套。

## 1. 汇总

| # | 类别 | 文件 | 门控 | 2022 失效模式（不补时） |
|---|---|---|---|---|
| P01 | 包元数据 | `package.json` | — | UPM 判定最低版本 6000.0，2022 拒装/报不兼容 |
| P02 | 程序集 | `Editor/Unity.Pipeline.Editor.asmdef` | — | 空表达式在旧 UPM 下可能不生效，`MPPM_AVAILABLE` 不定义 |
| P03 | 元数据 | 全部 `.meta` | — | 上游 GUID 进入本包；importer 体缺失或格式不符 |
| P04 | 元数据 | 5 枚 Roslyn DLL `.meta` | — | 2022 对 v3 的导入结果不可靠，平台设置丢失 |
| P05 | 清单 | `pipeline.plugin.json` | — | 6.x 可装、装配重名；或 2022 被判超范围 |
| P06 | 文档 | `CHANGELOG.md` | — | 版本记录与实际最低版本不符 |
| P07 | 文档 | 2 份 multiplayer 命令文档 | — | 文档声称只支持 6000.0，与包事实冲突 |
| P08 | 嵌套交付 | `PipelineRuntimeBuildProcessor.cs` | 目录探测 | Roslyn 目录定位错，构建期校验抛 `BuildFailedException` 中止构建 |
| P09 | API 替换 | `AssetCommands.cs` | `UNITY_6000_0_OR_NEWER` | `PhysicsMaterial` 在 2022 不存在，Editor 程序集编不过 |
| P10 | API 替换 | `MaterialCommands.cs` | `UNITY_6000_0_OR_NEWER` | `Material.rawRenderQueue` 在 2022 不存在，编不过 |
| P11 | 行为回退 | `CaptureCommands.cs` | 反射 + 运行时兜底 | 2022 缺 `renderViewCallNeededInOnGUI`，Edit Mode 截图不重绘 |
| P12 | API 替换 | `EditorConsoleGroundTruth.cs` | `UNITY_6000_0_OR_NEWER` | `ConsoleWindowUtility` 在 2022 不可用，编不过 |
| P13 | API 替换 | `PipelineAnalytics.cs` | `UNITY_2023_2_OR_NEWER` | `IAnalytic`/`AnalyticInfo` 在 2022 不存在，编不过 |
| P14 | API 替换 | `PipelineTestRunner.cs` | `UNITY_6000_0_OR_NEWER` | 静态 `UnregisterTestCallback` 在 2022 测试框架不存在，编不过 |
| P15 | API 替换 | `PipelineTestRunner.cs` | `UNITY_6000_0_OR_NEWER` | 静态 `CancelTestRun` 在 1.1.33 不存在，编不过 |
| P16 | 特性关闭 | `Editor/Previews/ScenePreview/*` + `EditorPipelineConfigEditor.cs` | `UNITY_6000_0_OR_NEWER` | `UnityEditor.Build.Profile` 在 2022 不存在，编不过 |

## 2. 包形状与元数据（P01–P07）

### P01 `package.json` 最低版本

- 位置：`package.json`（上游 1.0.1 为单行压缩 JSON，无固定行号）；锚点 `"unity":"2022.3"`。
- 上游：`"unity":"6000.0"`；移植：`"unity":"2022.3"`。
- 说明：只写主次版本，patch 版本由 `pipeline.plugin.json.minUnityVersion = 2022.3.12` 收紧。
  安装布局下这份 `package.json` 会被安装器重写，但直连/嵌套布局仍以它为准，必须改。
  保持上游的单行压缩格式，不做无关美化。

### P02 `versionDefines` 空表达式

- 位置：`Editor/Unity.Pipeline.Editor.asmdef`；锚点 `"expression": "0.0.0"`。
- 上游：

  ```json
  { "name": "com.unity.multiplayer.playmode", "expression": "", "define": "MPPM_AVAILABLE" }
  ```

- 移植：表达式改为 `"0.0.0"`。
- 为什么：旧 UPM 对空版本表达式的解析不可靠，`MPPM_AVAILABLE` 可能永不定义。`0.0.0` 表示"任意版本"，
  在 2022 与 6.x 上语义一致。
- 安全边界：真正消费该宏的代码同时还带 `UNITY_6000_3_OR_NEWER` / `UNITY_6000_6_OR_NEWER`，
  2022 下即使宏被定义也不会编进 6.x-only 分支。
- 可删条件：上游把表达式改成 `0.0.0` 或给出 2022 可解析的等价写法。

### P03 全部 `.meta` 重生成

- 数量：400 份（344 文件 meta + 56 目录 meta）。上游 tarball 的 `.meta` 有两种形态：仅
  `fileFormatVersion`+`guid`，或带完整 importer 体；本目录统一为 Unity 2022 生成的完整体 + 新 GUID。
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
- 必须逐字保留四条 `defineConstraints`（与 `Runtime/Unity.Pipeline.asmdef` 一致）与平台开关，
  否则 DLL 会在不该编的平台上参与编译，或绕过 Runtime 程序集的约束。
- 本轮已把 5 枚统一为 canonical 模板；0.10.0 遗留的 3 枚空平台键已清除。
  模板与校验见 [`meta-policy.md`](meta-policy.md) 第 3、5 节。

### P05 插件清单

- 文件：`pipeline.plugin.json`（本仓库新增，不属于上游）。
- 必填：`version` 跟随上游（当前 `1.0.1`）、`minUnityVersion = 2022.3.12`、
  `maxUnityVersion = 6000.0.0`、`upmDependencies` 两枚（mono-cecil / newtonsoft-json）。
- `description` 里写死"16 档"只是叙述；实际档数以 `patch-manifest.json` 为准，升级后要同步改。

### P06 CHANGELOG

- 位置：`## [1.0.1]` 段内新增 `### Compatibility`。
- 内容六条：最低版本 2022.3、legacy analytics/physics 类型、Game view 重绘、Console/Test Framework API
  （含注销与取消）、材质 render queue、Scene Preview 关闭、DLL 的 v2 importer。
- 升级时把新版本段照抄上游，再在其下追加本轮的 Compatibility 条目；不要改写上游历史段。

### P07 文档措辞

- `Documentation~/commands/multiplayer-play-mode.md` 与 `multiplayer-roles.md`：
  “still supports 6000.0” → “still supports Unity 2022.3”。
- 只改这两处"整包最低版本"的陈述；命令可用性门控（`UNITY_6000_*` / MPPM）说明保持原样。

## 3. 嵌套交付（P08）

### P08 Roslyn 目录定位

- 位置：`Editor/BuildProcessors/PipelineRuntimeBuildProcessor.cs` 的
  `TryGetBundledCodeAnalysisPaths`；锚点 `Nesting compat`。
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

## 4. 2022 API 替换（P09–P15）

### P09 物理材质类型

- 位置：`Editor/Commands/Assets/AssetCommands.cs`；锚点
  `using PipelinePhysicsMaterial = UnityEngine.PhysicMaterial;`。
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

### P10 材质渲染队列

- 位置：`Editor/Commands/Materials/MaterialCommands.cs`；锚点
  `private static int GetRawRenderQueue(Material mat)`。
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
- 复核：读一个未覆盖 queue 的材质，`renderQueue` 应为 `-1`；`material set_properties` 传
  `renderQueue:-1` 往返后仍为 `-1`。
- 可删条件：上游自身加门控。

### P11 Game view 重绘判据

- 位置：`Editor/Commands/Capture/CaptureCommands.cs` 的 `RendersInGui()`；锚点
  `return rendersInGui ?? !EditorApplication.isPlaying;`。
- 上游：读 `UnityEditor.PlayModeView.renderViewCallNeededInOnGUI`（静态、非公开），
  不可用时返回 `null`（"未知"）。
- 移植：`rendersInGui ?? !EditorApplication.isPlaying`。
- 为什么：2022 的 PlayModeView 不含该属性；Edit Mode 的 Game view 直接从 `OnGUI` 绘制，
  因此属性缺失时按"非播放态即需要重绘"兜底。该兜底在 2022 的 Play Mode 返回 `false`
  （保守等待下一帧），只在 Edit Mode 返回 `true`。
- 复核：2022 下对 Game view 做 `capture game_view`，Edit Mode 与 Play Mode 各一张，画面非黑。
- 可删条件：上游改为不依赖该内部属性，或给出 2022 可用的公开判据。

### P12 控制台计数

- 位置：`Editor/Console/EditorConsoleGroundTruth.cs`；锚点
  `static bool TryGetConsoleLogCounts(out int errors, out int warnings, out int logs)`。
- 上游：`ConsoleWindowUtility.GetConsoleLogCounts(...)` + 订阅 `consoleLogsChanged` 缩短采样等待。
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

### P13 分析事件（legacy API）

- 位置：`Editor/PipelineAnalytics.cs`；锚点 `private static void SendLegacy(IAnalytic analytic)`。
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

### P14 测试回调注销

- 位置：`Editor/Testing/PipelineTestRunner.cs` 的 `UnregisterCollector`；锚点
  `try { api.UnregisterCallbacks(collector); }`。
- 上游：静态 `TestRunnerApi.UnregisterTestCallback(collector)`。
- 移植（`#if !UNITY_6000_0_OR_NEWER`）：外层 `try` 保留，分支内用临时实例：

  ```csharp
  var api = ScriptableObject.CreateInstance<TestRunnerApi>();
  try { api.UnregisterCallbacks(collector); }
  finally { UnityEngine.Object.DestroyImmediate(api); }
  ```

- 为什么：test-framework 1.1.33 只暴露实例方法 `UnregisterCallbacks`，未见静态入口（后续版本才加）；
  两者背后是同一份全局注册表，临时实例即可注销，不持有引用。
- 复核：连续两次 `test run` 不重复回调、不泄漏 collector（第二次结果只出现一份）。
- 可删条件：宿主最低 test-framework 提供静态入口。

### P15 测试运行取消

- 位置：`Editor/Testing/PipelineTestRunner.cs`；锚点 `private static bool CancelTestRunCompat(string runId)`。
- 上游：`internal static Func<string, bool> s_CancelTestRun = TestRunnerApi.CancelTestRun;`
- 移植（`#if !UNITY_6000_0_OR_NEWER`）：

  ```csharp
  internal static Func<string, bool> s_CancelTestRun = CancelTestRunCompat;

  private static bool CancelTestRunCompat(string runId)
  {
      var method = typeof(TestRunnerApi).GetMethod("CancelTestRun",
          BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
      return method != null && (bool)method.Invoke(null, new object[] { runId });
  }
  ```

- 为什么：test-framework 1.1.33 没有 `CancelTestRun`；反射探测让**同一份代码**在更新的
  test-framework 上仍能真正取消，而在 1.1.33 上安全返回 false。
- 行为边界：2022 + 1.1.33 下 `test cancel` 无法停掉在跑的运行，只能注销回调并让结果按超时收口。
  这是已知降级，不计为缺陷。
- 复核：2022 下编译通过；`test cancel` 无异常、返回未停止；换成带该 API 的测试框架后应能停止。
- 可删条件：宿主最低 test-framework 提供静态 `CancelTestRun`。

## 5. 特性关闭（P16）

### P16 Scene Preview 编辑器集成

- 位置与范围：
  - `Editor/Previews/ScenePreview/` 全部 10 个 `.cs`：整文件包 `#if UNITY_6000_0_OR_NEWER ... #endif`；
  - `Editor/EditorPipelineConfigEditor.cs`：两处 `using`（`Unity.Pipeline.Editor.Previews`、
    `UnityEditor.Build.Profile`）、`DrawScenePreviewSection()` 调用与方法定义，各包同一条门控。
- 为什么：1.0.0 新增的 Scene Preview 把预览绑定到 Build Profile，依赖
  `UnityEditor.Build.Profile`；该命名空间在 2022 不存在（只在 Unity 6 起提供）。
  逐成员降级会把 Build Profile 概念硬塞进 2022，收益为零：
  预览产物本来就只为 Project Service 预览构建服务，2022 无此链路。
- 关闭后的 2022 行为：
  - 编辑器不再显示 Scene Preview 设置区；
  - `PreviewSceneArtifactImporter` 不注册，`.scene` 预览资产不会被生成；
  - `Runtime/ScenePreview/Unity.Pipeline.ScenePreview.asmdef` **仍然编译**（它不依赖 Build Profile），
    只是没有生产者。
- 复核：2022 编译 0 error；Unity 6 下该特性与上游一致（门控恒真）。
- 可删条件：最低支持版本 ≥ 6000.0，或上游自行按版本关闭。

## 6. 本轮作废的旧补丁（0.10.0 → 1.0.1）

| 旧编号 | 主题 | 作废原因 |
|---|---|---|
| 旧 P09 | 旧命令名侧车路径回退 | 1.0.1 移除了 `ObsoleteCommandNamesFile.cs` 与 `ObsoleteCommandNames.json` |
| 旧 P16 | 超时取消回主线程 | 1.0.1 自己把日志与失效移进了主线程 `catch`，`s_CancelTestRun` 也在主线程调用 |

作废不等于删除记录：升级时若发现这些代码又回到上游，按"新增补丁"重新登记。

## 7. 上游吸收后的清理顺序

1. 先删 P13/P12/P14/P15/P09/P10 这类纯 API 门控（上游一旦覆盖即无用）。
2. 再评估 P11/P16：上游若换判据或自行关闭，删本地回退。
3. P08 只在确认安装器不再产生嵌套布局时才可删——目前两种布局都支持，保留。
4. P01/P02/P05/P06/P07 属移植身份，不随上游吸收消失；每轮按新版本改值。
