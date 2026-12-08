# 上游基线与不可变契约

## 1. 上游身份

| 项 | 值 |
|---|---|
| 包名 | `com.unity.pipeline` |
| 版本 | `0.10.0-exp.1` |
| 注册表发布时间 | `2026-11-03T21:03:10Z`（即 2026-11-03） |
| 上游 `package.json` 的 `unity` | `6000.0` |
| 上游 changelog 段头 | `## [0.10.0-exp.1] - 2026-11-02` |
| 上游包指纹 | `303cb578aa664fd6f4c220c3d85bb2ba6ca78d0b` |
| 获取方式 | `npm pack com.unity.pipeline@0.10.0-exp.1 --registry https://packages.unity.com` |
| 本工程内的对照副本 | `Library/PackageCache/com.unity.pipeline@303cb578aa66/`（仅当前工程是 Unity 6 时存在） |

`Library/PackageCache` 里的副本**不是**可靠基线：Unity 会把部分 `.meta` 精简成
`fileFormatVersion` + `guid` 两行，且目录名带指纹。以 registry tarball 为准。

上游后续版本（同一注册表，2026-12-08 查得）：`1.0.0`（2026-11-11）、`1.0.1`（2026-11-20），
两者仍声明 `unity: 6000.0`。升级评估时以目标版本重新导差异，不沿用本层的 16 档结论。

## 2. 交付位置与两种布局

源码在插件仓库分支内：

```
Packages~/com.moirai.framework.plugin/pipeline/
```

框架安装器（`PluginInstaller`）把该目录内容复制到工程：

```
Packages/com.moirai.framework.plugin.pipeline/
```

并在目标根目录**重写**一份最小 `package.json`（`name` = 目录名、`version` = 清单版本、
`unity` = `minUnityVersion` 的主次版本），随后把 `upmDependencies` 写进工程
`Packages/manifest.json`。因此：

- **安装布局**：仓库里那份 `package.json` 的 `dependencies` 在安装后不再生效，依赖由
  `pipeline.plugin.json.upmDependencies` 与宿主工程共同满足。
- **嵌套/直连布局**：把 `com.moirai.framework.plugin` 整体当包链接，或直接 `file:` 引用
  `pipeline/` 时，`PackageInfo.FindForAssembly` 返回的是**外层包根**，Roslyn 目录与
  `ObsoleteCommandNames.json` 都在 `pipeline/` 下一层。P08/P09 就是为这条布局兜底。

两种布局都必须能跑；只验一种不算过。

## 3. 结构事实（2026-12-08 实测）

> 计数不含本层新增的 `.agent/skills/pipeline-2022-port/`（6 个文件，Unity 不导入、无 meta）；
> 加入本层后目录总文件数会同步增加。

| 事实 | 值 |
|---|---|
| 文件总数 | 696（350 份 `.meta` + 346 份非 meta） |
| 目录数 | 61 |
| 程序集定义 | 5 个：`Unity.Pipeline`、`Unity.Pipeline.Editor`、`Unity.Pipeline.CodeGen`、`Unity.Pipeline.Attributes`、`Unity.Pipeline.IlInterpreter` |
| 测试程序集 | **无**。上游 `relatedPackages` 里的 `com.unity.pipeline.tests` 未随包分发 |
| C# 源文件 | Editor 129、Runtime 147、CodeGen 1 |
| 随包二进制 | `Runtime/Plugins/CodeAnalysis/` 5 枚 Roslyn DLL + `CHECKSUMS`；`Runtime/Analyzers/IlInterpreterAnalyzer.dll` 1 枚 |
| 文档 | `Documentation~/` 35 个文件，Unity 不导入（`~` 结尾） |
| 代理文档 | `.agent/` 14 个文件（本层加入前），Unity 不导入、不需要 `.meta` |
| CI | 无。仓库没有 `.github/`，不发覆盖率 |
| 示例 | 无 `Samples~/` |

计数对账：上游 tarball 682 文件（含 `.signature`、`.attestation.p7m` 两个签名文件）→ 去掉 2 个签名
= 680；加 `pipeline.plugin.json` 与其 `.meta` = 682；加 `.agent/` 14 个代理文档 = 696。
`.agent` 的 14 个文件是本层加入前的数量；本层加入后为 20 个（仍不导入、无 meta）。

入口命令组与命令名由包内 `[PipelineCommand]` 特性注册，**不在本层维护副本**；以
`Documentation~/command-reference.md` 与运行期 `unity command` 的输出为准。

## 4. 不可变契约

移植只允许改实现；下面这些面一律逐字保留，改名即视为破坏客户端兼容。

| 面 | 具体内容 | 复核方式 |
|---|---|---|
| 程序集 | 5 个 asmdef 的 `name` 与 `rootNamespace` | `find . -name '*.asmdef'` 逐个读 `name` |
| 命名空间 | `Unity.Pipeline`、`Unity.Pipeline.Editor`、`Unity.Pipeline.CodeGen` 等 | `grep -rn '^namespace'` |
| 命令面 | 命令组、命令名、参数名、`feature_unavailable` 语义 | 与上游 `Documentation~/commands/*` 对读；运行期 `unity command` |
| 协议 | HTTP 路由、NDJSON 帧、退出码（服务端从 100 起）、端口文件名 `.unity-pipeline-runtime-port` | `Documentation~/connectivity.md`、`runtime-setup.md` |
| 序列化线 | 命令参数/结果的 JSON 字段名与模型类型名 | `Editor/Commands/**/…Models.cs`、`Runtime/Models/` |
| 许可 | Unity Terms of Service（非 MIT）；`LICENSE.md` 与 `Third Party Notices.md` 原样保留 | 文件存在且未改口径 |
| 二进制 | Roslyn DLL 字节不可改；`CHECKSUMS` 在构建期校验 | `PipelineRuntimeBuildProcessor.VerifyBundledChecksums()` |

## 5. 依赖与版本窗口

上游 `package.json` 声明：

| 依赖 | 版本 | 用途 |
|---|---|---|
| `com.unity.test-framework` | `1.1.33` | `Editor/Testing/`，`run_tests` |
| `com.unity.modules.jsonserialize` | `1.0.0` | 内建模块 |
| `com.unity.nuget.newtonsoft-json` | `3.0.2` | 命令参数/结果序列化 |
| `com.unity.nuget.mono-cecil` | `1.11.6` | `CodeGen/` IL 后处理 |
| `com.unity.modules.uielements` | `1.0.0` | 内建模块 |
| `com.unity.modules.screencapture` | `1.0.0` | `capture` 命令组 |

插件清单 `pipeline.plugin.json` 的 `upmDependencies` 只重复声明两枚**缺则编不过**的：
`mono-cecil 1.11.6`、`newtonsoft-json 3.0.2`。原因：安装布局会覆盖 `package.json`，
依赖只能靠清单写入工程 manifest；其余依赖由宿主工程提供（test-framework 在 2022 宿主
通常为 1.1.x）。验证 `run_tests` 前先确认宿主 test-framework 版本与 1.1.33 API 面一致。

版本窗口由框架按半开区间判定（`PluginManifest.cs`：`unityVersion >= maxUnityVersion` 即拒）：

```
minUnityVersion = 2022.3.12   （含）
maxUnityVersion = 6000.0.0    （不含）
```

Unity 6.x 走官方 registry 的同名包，与本插件互斥，不存在"两套装配同时在场"的合法状态。

## 6. 与上游的关系边界

- 本目录是**完整 vendored 副本**，不是补丁包；上游每个文件都在，差异以 P01–P16 标注。
- 上游文件里的 `#if UNITY_6000_5_OR_NEWER`、`#if UNITY_7000_0_OR_NEWER` 等门控原样保留；
  2022 下这些分支自然关闭，不需要逐条改成 2022 门控。
- 新增的 2022 门控统一用 `#if UNITY_6000_0_OR_NEWER ... #else ... #endif`（或更精确的
  `UNITY_2023_2_OR_NEWER`），与上游门控风格一致；不引入自定义宏。
