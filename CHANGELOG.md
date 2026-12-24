# Changelog

格式遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，版本号遵循 [SemVer](https://semver.org/lang/zh-CN/)。

本文件只留 `[Unreleased]` 一段，按**后覆盖**维护：只记尚未发行的净结果，发版时该段定名后移到 [GitHub Releases](https://github.com/TeamMoirai/com.moirai.framework/releases) 并清空。被后续变更推翻的中间态不留条目——同一件事被推翻时改掉或删掉原条目。排版：段首可写一段摘要（第一个 `###` 之前，发版时进 Release notes 的 `>` 引言之后、也是 release commit 的 body）；`###` 是变更类型，段内 `####` 按模块分组，一条只说一个事实、写成一行不折行，发版时整段进 `<details>` 详细日志。面向外部读者压缩精简，只写净结果与迁移口径，诊断与来龙去脉不进本文件。标记 ⚠ 的是破坏性变更。

## [Unreleased]

### Fixed

#### Tests
- 新增 `GameApp` 内部自启抑制接缝并在玩家测试程序集恢复 `PlayerTestBootstrap`（仅玩家进程抑制 `AfterSceneLoad` 自启），修复玩家测试宿主空场景进入 UI 启动失败态的问题；同步验证文档。

#### Events
- 修复 `EventBus.Publish` 使用 `EDispatchMode.Queued` 时在主线程被同步内联执行的问题：统一经 `MainThreadDispatcher.Post` 排入下一主线程泵送派发，保持脱离调用栈语义。

#### Optional Dependencies
- 补齐 Input System 与 TMP 可选宏守卫并移除 Runtime 程序集残留的 HybridCLR.Runtime 死引用：未安装 Input System 或未安装 TMP/uGUI2 时，框架程序集不再因无守卫 `using`/类型引用编译失败。

#### IL2CPP
- 移除运行程序集与计时器类型级的空引用/数组越界检查关闭标注，Player 构建恢复默认运行时边界与空值异常，不再将越界风险转为原生内存破坏。

#### Foundation
- 修复 `PathUtility.CommonPath` 在后续路径更短时的越界异常，补齐 null/空集/空元素参数校验并消除逐字符拼接分配（返回字符级公共前缀）。

### Added

#### Foundation
- `KeyedAsyncLock` 按 key 的异步串行锁；`VersionedRef<T>` / `VersionedObjectTable<T>` 版本化句柄表；`LogRingBuffer` 有界日志环形缓冲；`ObjectPool<T>` / `ArrayPool<T>` / `PoolDiagnostics` 对象池与数组池。
#### Events
- `EventBus.SubscribeWithHandle<TEvent>` 返回 `SubscriptionHandle`：值类型句柄退订幂等，槽位复用后旧句柄失效。
#### Tests
- 会话泄漏守卫（`SessionLifecycleLeakTests`）、程序集边界守卫（`AssemblyBoundaryTests`）、0GC 分配计量（`PoolingAllocationTests` 与句柄订阅路径）。

### Changed

#### Save
- 迁移历史只认四段式现行格式：三段式旧格式不再兼容读取（不符合格式的既有记录按不透明字符串保留且不回写改写）；移除反射式注册入口 `SaveSerializerRegistry.Register(ushort, Type)`（一律走 `Register(ushort, Func<ISaveSerializer>)`）；回归语料换代为单一 `baseline` 目录（旧格式样本随换代弃用）。

#### Settings
- 设置基座 `FrameworkSettings<T>` 合并原加载器逻辑；`GameSettings` 默认存储收敛为 `PersistentSettingStore`，`PlayerPrefsSettingStore` 保留为可选后端（`GameAppSettings` Provider 下拉切换）。
#### Editor
- 菜单路径 `Tools/Moirai/...` 统一到 `Moirai/...` 根菜单。
