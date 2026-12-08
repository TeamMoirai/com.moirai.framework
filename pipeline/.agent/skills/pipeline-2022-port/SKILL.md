---
name: pipeline-2022-port
description: Unity Pipeline（com.unity.pipeline）的 Unity 2022.3 移植基线与升级手册。上游换版后重导差异、重放 2022 兼容补丁、重生成 .meta/PluginImporter、判定哪些补丁已被上游吸收时使用。
---

# Unity Pipeline 2022.3 移植层

本层只回答两个问题：**当前移植体是什么形状**，以及**上游换版后怎么安全再移植**。
源码本体是 `com.unity.pipeline` 的 vendored 副本；本层不承载实现，只承载差异清单与判据。

## 触发

- 升级 `pipeline/` 到新的上游版本，或评估某个上游版本能否落到 2022.3。
- 复核某条 2022 兼容补丁是否仍需要，或上游是否已自行补上门控。
- 2022 工程里 Pipeline 编不过、命令组缺失、控制台/跑测/截图行为异常，怀疑移植缺口。
- 需要重生成或校正 `.meta`、PluginImporter 平台设置。

## 三条铁律

1. **命名面不动。** 程序集名（`Unity.Pipeline` / `.Editor` / `.CodeGen` / `.Attributes` / `.IlInterpreter` / `.ScenePreview`）、命名空间（`Unity.Pipeline.*`）、命令组/命令名/参数名、HTTP 路由、端口文件名逐字保留。移植只改实现，不改契约。
2. **不同框。** 本插件 `maxUnityVersion = 6000.0.0`，半开区间 `[2022.3.12, 6000.0.0)`；Unity 6.x 从官方 registry 装同名包。两者装进同一工程即装配重名，任何"先试再说"的方案都不作数。
3. **补丁不是永久债务。** 上游一旦自己加了等价版本门控，就删本地补丁；每轮升级重新判定"沿用 / 作废 / 重放"，不机械重放上一轮 16 档。

## 快速路径

1. 取上游：`npm pack com.unity.pipeline@<版本> --registry https://packages.unity.com`，解包得 `package/`。
2. 导差异：`diff -rq --strip-trailing-cr package <移植目录>`。先排除 `.meta` 噪声，再逐文件归档。
3. 三分类：对照 [`patch-manifest.json`](patch-manifest.json) 的锚点判 **沿用 / 作废 / 重放**；上游新增的 `#if UNITY_6000_*` 门控优先于本地补丁。
4. 重放后重生成 `.meta`；5 枚 Roslyn DLL 用 v2 模板（见 [`references/meta-policy.md`](references/meta-policy.md)）。
5. 元数据同步：`package.json` 的 `unity`、`pipeline.plugin.json` 的 `version`、`CHANGELOG.md`、两处文档措辞。
6. 过验证门：2022.3 编译 + 命令面探针 + 运行侧冒烟（见 [`references/porting-runbook.md`](references/porting-runbook.md)），结果写回 manifest 的 `verification[].status`。

## 16 档补丁索引

移植 = 官方 `1.0.1` + 下表 16 项。详细前后态、失效模式与复核判据在
[`references/compat-inventory.md`](references/compat-inventory.md)；机器可读锚点在 `patch-manifest.json`。

| # | 面 | 文件 | 改动要点 |
|---|---|---|---|
| P01 | 包元数据 | `package.json` | `unity` `6000.0` → `2022.3` |
| P02 | 程序集 | `Editor/Unity.Pipeline.Editor.asmdef` | `versionDefines` 空表达式 → `0.0.0` |
| P03 | 元数据 | 全部 `.meta` | 400 份重生成：新 GUID + 补齐 importer 体 |
| P04 | 元数据 | `Runtime/Plugins/CodeAnalysis/*.dll.meta` ×5 | PluginImporter `serializedVersion` 3 → 2 |
| P05 | 清单 | `pipeline.plugin.json` | 版本跟随上游、`maxUnityVersion=6000.0.0`、`upmDependencies` |
| P06 | 文档 | `CHANGELOG.md` | 在 1.0.1 段追加 `### Compatibility` |
| P07 | 文档 | 2 份 `Documentation~/commands/multiplayer-*.md` | “still supports 6000.0” → `Unity 2022.3` |
| P08 | 嵌套交付 | `Editor/BuildProcessors/PipelineRuntimeBuildProcessor.cs` | 包根回退 `root/pipeline/...` |
| P09 | 2022 API | `Editor/Commands/Assets/AssetCommands.cs` | `PhysicsMaterial` → 别名 `PhysicMaterial` |
| P10 | 2022 API | `Editor/Commands/Materials/MaterialCommands.cs` | `rawRenderQueue` → `m_CustomRenderQueue` 序列化字段 |
| P11 | 2022 API | `Editor/Commands/Capture/CaptureCommands.cs` | Game view 重绘判据加 2022 回退 |
| P12 | 2022 API | `Editor/Console/EditorConsoleGroundTruth.cs` | `ConsoleWindowUtility` 计数 → `LogEntries.GetCountsByType` 反射 |
| P13 | 2022 API | `Editor/PipelineAnalytics.cs` | `IAnalytic`/`AnalyticInfo` → legacy `Register/SendEventWithLimit` |
| P14 | 2022 API | `Editor/Testing/PipelineTestRunner.cs` | `TestRunnerApi.UnregisterTestCallback` → 实例 `UnregisterCallbacks` |
| P15 | 2022 API | `Editor/Testing/PipelineTestRunner.cs` | `TestRunnerApi.CancelTestRun` → 反射探测回退 |
| P16 | 特性关闭 | `Editor/Previews/ScenePreview/*` + `EditorPipelineConfigEditor.cs` | Scene Preview 编辑器集成整体 `UNITY_6000_0_OR_NEWER` 门控 |

## 文档地图

| 读什么 | 落点 |
|---|---|
| 上游身份、结构事实、不可变契约、版本窗口、两种交付布局 | [`references/baseline.md`](references/baseline.md) |
| 16 档逐条：上游写法 / 2022 写法 / 为什么 / 何时可删 | [`references/compat-inventory.md`](references/compat-inventory.md) |
| `.meta` 重生成、GUID、PluginImporter v2 模板、成对校验 | [`references/meta-policy.md`](references/meta-policy.md) |
| 升级移植的完整工序、三分类判定、验证门、回滚 | [`references/porting-runbook.md`](references/porting-runbook.md) |
| 机器可读补丁清单（自动化入口） | [`patch-manifest.json`](patch-manifest.json) |

## 证据状态

- **已实测（2026-12-08）**：上游 `1.0.1` tarball（780 文件，发布于 2026-11-20T14:21:31Z）
  与本目录的逐文件差异；文件/元数据计数；GUID 与上游无一致。
- **编译已取证（2026-12-08）**：`2022.3.62f3` 临时工程，嵌入包全量导入，0 `error CS`，
  6 个程序集（含 `Unity.Pipeline.ScenePreview`）全部生成；提交快照 `0b18b740` 冷编译复验通过。
- **运行期已取证（2026-12-08）**：`unity` CLI 1.0.0 连 2022 编辑器——38 个命令组；
  `editor status` 报 domain reload 计数；`build list_profiles` 报 Unity 6 限制、`multiplayer.role` 缺席；
  物理材质两种拼写可建、`renderQueue -1→2000→-1`；Edit/Play 截图均为纯品红（非黑）；
  `console status` 计数与 groundTruth 一致；同一 EditMode 用例连续两次各 1 条 Passed；
  flat 与 nested 布局的 Roslyn 路径与 `VerifyChecksums` 均通过。
- **未覆盖**：`test cancel` 在 1.1.33 的运行期行为（无该 API，只验证了编译回退）。
- **已统一**：5 枚 Roslyn DLL meta 全部为 canonical v2（v2 / 4 条 constraints / 无空平台键）；
  analyzer meta 保留 `RoslynAnalyzer` 标签。

## 维护规则

- 本层与移植体同生命周期：改移植体就同笔改 `patch-manifest.json` 与对应 reference，不把差异留在提交信息里。
- 上游新版本发布后，先把 `baseline.md` 的"上游身份"更新到新版本与发布时间，再动代码。
- 文档只写可复核的事实；未取证的行为不写成"已验证"。
