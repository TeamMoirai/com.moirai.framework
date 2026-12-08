# `.meta`、GUID 与 PluginImporter 口径

## 1. 事实

- 移植目录共 400 份 `.meta`：344 份文件 meta + 56 份目录 meta。
- 不需要 meta 的范围：`Documentation~/`（36 个文件，`~` 结尾 Unity 不导入）、`.agent/`（20 个代理文档）。
- 上游 tarball 的 `.meta` 是混合形态：一部分只有 `fileFormatVersion` + `guid` 两行，
  一部分带完整 importer 体。不能拿"上游有完整 body"作为判断依据。
- 移植体全部是 Unity 2022 重生成的完整体，且 GUID 与上游不同（逐份比对无一致）。

## 2. 为什么重生成，而不是复制上游 meta

1. **GUID 避碰**：官方同名包可能同时存在于同一台机器的其他工程
   （`Library/PackageCache/com.unity.pipeline@…`）。复制上游 GUID 会让两个包在同一缓存域里撞车。
2. **importer 格式版本**：Unity 6 的 `PluginImporter serializedVersion: 3` 是 map 形态，
   Unity 2022 只认 `2` 的列表形态（见第 3 节）。
3. **完整性**：上游精简 meta 在 2022 首次导入时才补 body；批量复制会留下半份状态。
4. 成本为零：本包没有任何资产用 GUID 互相引用（asmdef 按名字引用，DLL 按文件名引用，
   场景/预制体不随包分发），重分配 GUID 不需要资产迁移。

## 3. 生成方式

### 3.1 推荐：让 Unity 2022 生成

1. 只复制上游的**非 meta** 文件到移植目录（或先删掉目标目录所有 `.meta`）。
2. 用 2022.3 打开宿主工程，等导入结束。
3. Unity 为每个文件/目录写 `.meta`（`MonoImporter` / `DefaultImporter` / `AssemblyDefinitionImporter` /
   `TextScriptImporter` / `PluginImporter`）。
4. 删掉自动生成后仍需人工校正的部分：5 枚 DLL 的 `defineConstraints` 与平台表（自动生成的
   DLL meta 通常按默认开放，不保留 Runtime 程序集的平台约束）。

### 3.2 模板

普通 C#：

```yaml
fileFormatVersion: 2
guid: <32 位 hex>
MonoImporter:
  externalObjects: {}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {instanceID: 0}
  userData: 
  assetVersion: 1
```

目录：

```yaml
fileFormatVersion: 2
guid: <32 位 hex>
folderAsset: yes
DefaultImporter:
  externalObjects: {}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
```

asmdef：

```yaml
fileFormatVersion: 2
guid: <32 位 hex>
AssemblyDefinitionImporter:
  externalObjects: {}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
```

文本（`.json` / `.md` / `.txt`）：

```yaml
fileFormatVersion: 2
guid: <32 位 hex>
TextScriptImporter:
  externalObjects: {}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
```

### 3.3 Roslyn DLL 的 canonical v2 meta

以 `Runtime/Plugins/CodeAnalysis/UnityPipeline.Microsoft.CodeAnalysis.dll.meta` 为准：

```yaml
fileFormatVersion: 2
guid: <32 位 hex>
PluginImporter:
  externalObjects: {}
  serializedVersion: 2
  iconMap: {}
  executionOrder: {}
  defineConstraints:
  - UNITY_EDITOR || ENABLE_RUNTIME_PIPELINE_DEV || ENABLE_RUNTIME_PIPELINE
  - UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION || ENABLE_PROFILER || ENABLE_RUNTIME_PIPELINE
  - UNITY_EDITOR || ENABLE_RUNTIME_PIPELINE_DEV || !UNITY_INCLUDE_INSTRUMENTATION
  - UNITY_EDITOR || ENABLE_RUNTIME_PIPELINE_DEV || !ENABLE_PROFILER
  isPreloaded: 0
  isOverridable: 1
  isExplicitlyReferenced: 0
  validateReferences: 1
  platformData:
  - first:
      Any:
    second:
      enabled: 0
      settings: {}
  - first:
      Editor: Editor
    second:
      enabled: 1
      settings:
        CPU: AnyCPU
        DefaultValueInitialized: true
        OS: AnyOS
  - first:
      Standalone: Linux64
    second:
      enabled: 1
      settings:
        CPU: AnyCPU
  - first:
      Standalone: OSXUniversal
    second:
      enabled: 1
      settings:
        CPU: AnyCPU
  - first:
      Standalone: Win
    second:
      enabled: 1
      settings:
        CPU: AnyCPU
  - first:
      Standalone: Win64
    second:
      enabled: 1
      settings:
        CPU: AnyCPU
  - first:
      Windows Store Apps: WindowsStoreApps
    second:
      enabled: 0
      settings:
        CPU: AnyCPU
  userData: 
  assetBundleName: 
  assetBundleVariant: 
```

要点：

- `Any` 必须 **enabled 0**；平台逐个显式开 Editor / Linux64 / OSXUniversal / Win / Win64。
- 四条 `defineConstraints` 与 `Runtime/Unity.Pipeline.asmdef` 完全一致；漏一条就会在
  release player（无 PROFILER / 无 instrumentation）里把 Roslyn 带进去或该带不带的场景编错。
- `serializedVersion` 必须是 `2`；`3` 是 Unity 6 的格式，2022 的导入结果不可依赖。
- 5 枚 DLL 只允许 `guid` 不同，其余字段必须同构。

**已统一（1.0.1）**：5 枚 DLL meta 全部按 3.3 的模板生成，只差 `guid`；0.10.0 遗留的
3 枚空平台键与 `Any: enabled 1` 已清除。校验方式：

```bash
for f in Runtime/Plugins/CodeAnalysis/*.dll.meta; do
  printf '%s v%s cons=%s stray=%s\n' "$f" \
    "$(grep -m1 'serializedVersion' "$f" | tr -dc '0-9')" \
    "$(grep -c '^  - UNITY_EDITOR' "$f")" \
    "$(grep -c '^      : Any$' "$f")"
done
# 期望 5 行均为 v2 / cons=4 / stray=0
```

`Runtime/Analyzers/IlInterpreterAnalyzer.dll.meta` 必须保留 `labels: [RoslynAnalyzer]`、`isOverridable: 0`
与"全平台关闭 + Exclude 1"的形态；重新生成 meta 会丢掉 analyzer 标签，把它当普通插件导入。
不要按 3.3 改写它——它没有那四条 `defineConstraints`，照抄会把 analyzer 锁进 Runtime 的编译条件。
本轮做法：Unity 生成后用上一版 meta 覆盖，只保留新 `guid`（或直接沿用旧 `guid`）。

## 4. GUID 规则

- 32 位小写 hex；全局唯一。生成：`python -c "import uuid;print(uuid.uuid4().hex)"`。
- `.meta` 与文件/目录同名成对：`Foo.cs` ↔ `Foo.cs.meta`；目录 `Editor` ↔ `Editor.meta`。
- `~` 结尾目录（`Documentation~`）与点目录（`.agent`、`.git`）不生成 meta。
- 移动/改名文件用 `git mv` 保留 meta，不删了重建。

## 5. 成对校验

交付前跑一遍（在移植目录根执行）：

```bash
# 1) 每个非 ~ / 非点目录文件都有 meta
find . -type f ! -name '*.meta' \
  ! -path './Documentation~/*' ! -path './.agent/*' \
  | while read f; do [ -f "$f.meta" ] || echo "MISSING-META $f"; done

# 2) 每个 meta 都有宿主文件或目录
find . -name '*.meta' | while read m; do b="${m%.meta}"; [ -e "$b" ] || echo "ORPHAN-META $m"; done

# 3) 5 枚 DLL meta 的 serializedVersion 与 defineConstraints 条数
for f in Runtime/Plugins/CodeAnalysis/*.dll.meta; do
  printf '%s: v%s, constraints=%s\n' "$f" \
    "$(grep -m1 'serializedVersion:' "$f" | tr -dc '0-9')" \
    "$(grep -c '^  - UNITY_EDITOR' "$f")"
done
```

期望：1)、2) 无输出；3) 五行均为 `v2, constraints=4`。

> 文件名含空格时（`Third Party Notices.md`），上面的 `while read` 能处理；不要把 `find`
> 结果塞进未加引号的词分割循环，否则会误报孤儿 meta。

## 6. 与 `.gitignore` 的交互

仓库 `.gitignore` 有 `[Bb]uild/` 与 `*~` 规则，历史上会误伤 `Build/` 源码与 `Documentation~`。
移植提交用显式路径 `git add`，不要 `git add -A`；提交后 `git show --name-only` 复核
`Documentation~/` 与 `Editor/Commands/Build/` 是否在列。
