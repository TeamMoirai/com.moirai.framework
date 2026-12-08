# 升级移植工序

面向"上游发布新版本，把 `pipeline/` 迁到新版并保持 2022.3 可用"。每步都有可复核产物；
没有产物的步骤不得标成完成。

## 0. 前置

| 项 | 要求 |
|---|---|
| 目标编辑器 | Unity 2022.3.x，且 `>= 2022.3.12`；本机可用 `D:/Unity/2022.3.62f3` 验证 |
| 上游包 | registry 可直取：`npm view com.unity.pipeline versions --registry https://packages.unity.com` |
| 工作树 | 先 `git status --short`，保留用户已有改动；不 `git add -A` |
| 版本窗口 | `[2022.3.12, 6000.0.0)`；目标上游若把 `unity` 抬到 6000.x 以上，先评估 API 面是否仍可降级，不默认可行 |

先确认目标版本：

```bash
npm view com.unity.pipeline@<版本> version unity --registry https://packages.unity.com
npm view com.unity.pipeline@<版本> time --registry https://packages.unity.com --json
```

## 1. 取上游

```bash
cd /tmp && rm -rf pipeline-upstream && mkdir pipeline-upstream && cd pipeline-upstream
npm pack com.unity.pipeline@<版本> --registry https://packages.unity.com
tar -xzf com.unity.pipeline-<版本>.tgz      # 得到 package/
```

`package/` 含 `.signature` 与 `.attestation.p7m`，**不要**复制进移植目录。

## 2. 重导差异

以 registry tarball 为上游基准（不要用 `Library/PackageCache`，其 meta 被精简过）：

```bash
cd "E:/Workspace/Unity/Game Dev Tools/Client"
diff -rq --strip-trailing-cr /tmp/pipeline-upstream/package \
  "Packages~/com.moirai.framework.plugin/pipeline" \
  | grep -v '\.meta' | grep -v 'Only in .*\.agent'
```

- `--strip-trailing-cr` 必加：上游 LF、本仓库 CRLF，不加会把每个文件都报成差异。
- 先看非 meta 差异，再单独看 meta：meta 差异分两类——**GUID 必然不同**（忽略），
  **importer 体/格式不同**（按 `meta-policy.md` 处理）。
- 产物：一份"上游新增 / 上游修改 / 本地独有"三列表。写进本轮任务记录或临时文件，
  不要只留在终端回滚缓冲里。

## 3. 三分类

对每个差异文件与每条 P01–P16 判一次：

| 情形 | 判定 | 动作 |
|---|---|---|
| 上游文件未变，本地有补丁 | 沿用 | 保留本地实现 |
| 上游文件变了，改动与本地补丁不相交 | 沿用 + 吸收上游 | 取上游版本，再贴本地补丁 |
| 上游在同一位置加了 `#if UNITY_6000_*` 门控 | 作废 | 删本地补丁，取上游 |
| 上游换了实现但仍不覆盖 2022 | 重放 | 按锚点重贴，必要时改锚点 |
| 上游新增文件依赖 6.x-only API | 新增补丁 | 加门控，登记为 P17… 并更新档数 |

典型例子：上游若把 `Material.rawRenderQueue` 包进 `#if UNITY_6000_0_OR_NEWER`，P11 直接作废；
若只是重排了方法，P11 重放。**先读上游新代码，再决定，不按文件名猜。**

## 4. 同步源码与补丁

推荐顺序（减少 Unity 反复导入）：

1. 用上游 `package/` 的非 meta 文件覆盖移植目录对应文件（保留 `.agent/skills/pipeline-2022-port/`）。
2. 按 P 编号升序重放仍需要的补丁；每条贴完立即用锚点字符串确认唯一命中：

   ```bash
   grep -n '<anchor>' <file>   # 必须恰好 1 行
   ```

3. 处理 P08/P09 的路径回退——上游若改了 `CodeAnalysisRelDir` 或侧车文件名，锚点跟着换。
4. 不动 `#if UNITY_6000_*` 上游门控；只加 2022 分支。

## 5. 元数据

1. `package.json`：`"unity"` 改为 `2022.3`；依赖表跟随上游（新增依赖要同步进
   `pipeline.plugin.json.upmDependencies`，否则安装布局缺包）。
2. `pipeline.plugin.json`：`version` = 上游版本；`minUnityVersion` 不变；
   `maxUnityVersion` 保持 `6000.0.0`；`description` 的档数与 API 列举同步。
3. `CHANGELOG.md`：照抄上游新版本段，在其下加 `### Compatibility` 五条（最低版本、analytics/physics、
   Game view、Console/Test Framework、DLL v2 importer）。不改写上游历史段。
4. 两份 multiplayer 文档的"整包最低版本"措辞改为 `Unity 2022.3`。
5. `.meta`：按 `meta-policy.md` 第 3 节重生成；DLL 五枚按 canonical v2 模板校正；
   再跑 `meta-policy.md` 第 5 节的成对校验。
6. 更新本层：`patch-manifest.json`、`references/baseline.md` 的上游身份、`compat-inventory.md` 的
   作废/重放结论、`SKILL.md` 的档数。

## 6. 验证门

按顺序过；前一道不过不进下一道。

### V1 编译（必须）

在 2022.3 工程中装/链入移植包，Editor 程序集 0 error。命令行形态：

```bash
"D:/Unity/2022.3.62f3/Editor/Unity.exe" -batchmode -quit -nographics \
  -projectPath "<2022 工程>" -logFile "<日志>" 
```

判据：日志无 `error CS`；`Library/ScriptAssemblies/` 出现
`Unity.Pipeline.dll`、`Unity.Pipeline.Editor.dll`、`Unity.Pipeline.CodeGen.dll`、
`Unity.Pipeline.Attributes.dll`、`Unity.Pipeline.IlInterpreter.dll`、
`Unity.Pipeline.ScenePreview.dll`。

**本轮已取证（2026-12-08）**：`2022.3.62f3`，嵌入包 `Packages/com.unity.pipeline`，
两次全量导入后 0 error，6 个程序集齐全（含 ScenePreview）。日志尾部出现
`Aborting batchmode due to failure: Scripts have compiler errors.` 即失败；退出码 1。
meta 在嵌入包目录由 Unity 生成，再按 `meta-policy.md` 校正 DLL 后复制回仓库。

### V2 装配唯一性

工程内不得同时存在 registry 版 `com.unity.pipeline` 与嵌入包。查
`Packages/manifest.json` 与 `Library/PackageCache/`；同名程序集出现两份即失败。

### V3 命令面探针

编辑器就绪后：

```bash
unity status
unity command                 # 列出命令组
unity command pipeline list_commands
unity command editor status
```

判据：组/命令与上游 `Documentation~/command-reference.md` 一致；6.x-only 组
（`multiplayer.role`、依赖 MPPM 的 `editor.playmode` 子命令）**缺席**且调用返回 unknown command，
这是预期降级，不是缺陷。

### V4 采集与材质

```bash
unity command capture game_view --output-path <绝对路径>     # Edit Mode
# 进 Play Mode 再采一张
unity command capture scene_view --output-path <绝对路径>
```

材质：`unity command asset create` 新建物理材质（`type=PhysicMaterial` 与 `type=PhysicsMaterial` 各一次）；
`unity command material get_properties` 读一个未覆盖 queue 的材质，`renderQueue` 应为 `-1`，
再 `material set_properties --render-queue -1` 往返，仍为 `-1`。

### V5 控制台真相源

向控制台各写 1 条 log/warning/error：
`unity command console write --message "..." --level error`（`--level` 取 `info`/`warning`/`error`）。
`unity command console status` 的计数应为 1/1/1；`unity command console get -- --tail 20` 能取到条目。
若日志出现 `[Pipeline] Cannot read the Editor console counts…`，说明 2022 反射签名变了：
计数降级、间隙检测关闭，需修 P13。

### V6 跑测

```bash
unity command test run --mode editor
```

再跑一次确认无重复回调；再用 `unity command test run --mode editor --timeout 1` 跑一个长测试，
确认超时返回、控制台只有一条 `Test execution timed out`、后续 run 正常。

### V7 两种布局

- 安装布局：`Packages/com.moirai.framework.plugin.pipeline/`（安装器生成的最小 `package.json`）。
- 嵌套布局：外层包根 + `pipeline/` 子目录。

各做一次 V1/V3；P08 的 Roslyn 校验与 P09 的侧车读取都必须在两种布局下命中（看日志，不看"没报错"）。

### V8 证据落盘

把每道门的结论写进本轮任务记录与 `patch-manifest.json` 的 `verification[].status`：
`passed` / `failed` / `not-run`，附时间、编辑器版本、日志路径。`not-run` 不得写成 `passed`。

### 本轮实测结果（2026-12-08）

环境：`2022.3.62f3`；flat 工程 `.portcheck2022`（嵌入式 `Packages/com.unity.pipeline`），
nested 工程 `.portcheck2022_nested`（`Packages/com.moirai.framework.plugin/pipeline`）。

| 门 | 结果 | 关键读数 |
|---|---|---|
| V1 编译 | 通过 | 0 `error CS`，6 程序集（含 ScenePreview） |
| V2 装配唯一 | 通过 | 两工程均无 registry 包与 PackageCache 副本 |
| V3 命令面 | 通过 | 38 组；`editor status` 含 domain reload 计数；`build list_profiles` 报 Unity 6 限制；`multiplayer.role` 不存在 |
| V4 采集/材质 | 通过 | 物理材质两种拼写可建；`renderQueue -1→2000→-1`；Edit/Play 截图纯品红，Play 时 frameCount 递增 |
| V5 控制台 | 通过 | `console status` counts 1/2/1，groundTruth 1/2/1 一致，无 Cannot read 警告 |
| V6 跑测 | 通过 | 同一用例两次各 1 条 Passed，无重复回调 |
| V7 两种布局 | 通过 | flat/nested 均解析到各自 Roslyn 目录，`VerifyChecksums` 无错误 |

未覆盖：`test cancel` 的运行期行为（1.1.33 无该 API，只能验证编译回退）。

## 7. 已知降级（2022 下预期行为）

| 面 | 行为 | 原因 |
|---|---|---|
| `multiplayer.role` | 命令组缺席 | 上游门控 `UNITY_6000_6_OR_NEWER` |
| MPPM 相关 `editor.playmode` 子命令 | 缺席 | `UNITY_6000_3_OR_NEWER && MPPM_AVAILABLE` |
| 控制台 ground truth | 反射失败时关闭间隙检测，计数仍可用 | `LogEntries` 私有签名变动 |
| Analytics | legacy 限流接口 | 2022 无 `IAnalytic` |
| Profiler 录制 / 内存快照部分命令 | 视上游门控缺席 | `UNITY_6000_5_OR_NEWER` |
| Timeline / Build Profile 相关命令 | 视上游门控缺席 | `UNITY_6000_5_OR_NEWER` |

这些是**移植契约的一部分**，不要为了让命令出现而改上游门控。

## 8. 回滚

- 源码回滚：在插件仓库根 `git checkout -- pipeline/` 恢复到上一提交（先确认没有用户未提交改动）。
- 元数据回滚：随源码一并回滚；不要只回滚 `.cs` 留下新 GUID 的 meta。
- 若已安装到宿主工程：用框架包管理器的卸载入口回收，不手删 `Packages/` 目录。

## 9. 从 0.10.0 迁到 1.0.1 的记录与下一版提示

本轮实际升级（2026-12-08）：`0.10.0-exp.1` → `1.0.1`。

- 上游非 meta 差异：183 个文件改动，外加约 60 个新增文件（Profiling 分析、ScenePreview、
  `CommandContext`/`ExitCode` 指令形态、`TestFilterType` 等）。
- 本轮作废 2 条旧补丁：旧 P09（旧命令名侧车随上游删除）、旧 P16（上游自己把超时清理移到主线程）。
- 本轮新增 2 条：P15（`CancelTestRun` 反射回退）、P16（Scene Preview 编辑器特性在 2022 整体关闭）。
- 1.0.0 把指令从"直接返回结果"改成 `internal static ExitCode Xxx(CommandContext cmd, …)`；
  贴补丁时按新形态定位，不要按 0.10.0 的行号硬套。

下一版升级时：

- 不要机械重放这 16 档；先按第 2 节重导差异，逐条判"沿用 / 作废 / 重放"。
- 新增的 6.x-only API 依赖（尤其是 Build Profile、Scene Preview、Profiler 分析）
  先判"能否关闭"，再判"能否降级"；能整体关闭就不要逐成员打补丁。
- 完成 V1–V8 后再改 `pipeline.plugin.json.version`。
