# Changelog

格式遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，版本号遵循 [SemVer](https://semver.org/lang/zh-CN/)。

本文件按 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/) 保留已发布历史段；`[Unreleased]` 只写尚未发行的净结果，按**后覆盖**维护（被后续变更推翻的中间态直接改掉或删掉，不留重复条目）。发版由工作流把 `[Unreleased]` 定名为版本段并在上方新建空白 `[Unreleased]` 段，不在文件内清空已发布历史。排版：段首可写一段摘要（第一个 `###` 之前，发版时进 Release notes 的 `>` 引言之后、也是 release commit 的 body）；`###` 是变更类型，段内 `####` 按模块分组，一条只说一个事实、写成一行不折行，发版时整段进 `<details>` 详细日志。面向外部读者压缩精简，只写净结果与迁移口径。标记 ⚠ 的是破坏性变更，发版时必须递增主版本号。

## [Unreleased]

## [2.0.2] - 2026-12-24

### Fixed

#### Settings
- 修复关闭 Domain Reload 时 `FrameworkSettings<T>.Instance` 静态缓存跨 Play 会话/回 EditMode 滞留上一会话实例的问题：统一登记到会话级清理中心，在进入 Play 与回到 EditMode 时自动清空缓存。

#### Tests
- 新增 `GameApp` 内部自启抑制接缝并在玩家测试程序集恢复 `PlayerTestBootstrap`（仅玩家进程抑制 `AfterSceneLoad` 自启），修复玩家测试宿主空场景进入 UI 启动失败态的问题；同步验证文档。

#### Source Generators
- 拆分 `UIBindingCodegen` 撞号诊断：`ViewModel` 属性/字段不存在改报新号 `UIBINDG010`（原 `UIBINDG001` 保留给 `[ViewModel]` 类型实参缺失），避免 `.editorconfig` 调级误伤两类错误；该生成器开启确定性构建并同步探针与预编译 DLL。

#### Events
- 修复 `EventBus.Publish` 使用 `EDispatchMode.Queued` 时在主线程被同步内联执行的问题：统一经 `MainThreadDispatcher.Post` 排入下一主线程泵送派发，保持脱离调用栈语义。

#### Optional Dependencies
- 补齐 Input System 与 TMP 可选宏守卫并移除 Runtime 程序集残留的 HybridCLR.Runtime 死引用：未安装 Input System 或未安装 TMP/uGUI2 时，框架程序集不再因无守卫 `using`/类型引用编译失败。

#### IL2CPP
- 模板 `Templates~/@Requirements/Scripts/GameLogic` 补齐覆盖自身程序集 `Moirai.GameLogic` 的 `link.xml`，避免按模板新装后触发序列化 AOT 覆盖审计/IL2CPP 构建校验的“程序集未覆盖”阻断。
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

#### MemoryPool
- 新建内存池设置的 UniTask 承诺缓存上限默认值改为 `0`（不干预 UniTask 全局池设置），避免框架默认改写宿主与其他包共享的进程级缓存上限；已有资产保留原序列化值，确需上限可显式配置正数。

#### Save
- ⚠ 移除反射式注册入口 `SaveSerializerRegistry.Register(ushort, Type)`，一律改调 `SaveSerializerRegistry.Register(ushort, Func<ISaveSerializer>)`（调用方由传序列化器 `Type` 改为传工厂委托，如 `Register(id, () => new MySerializer())`）；迁移历史审计串只解析四段式现行格式 `起始->目标|迁移器ID|UTC ticks|结果`，三段式旧历史串按不透明字符串保留且不回写，解析历史记录的代码须容忍未解析字符串（存档数据本体不受影响）；回归语料换代为单一 `baseline` 目录。

#### Settings
- 设置基座 `FrameworkSettings<T>` 合并原加载器逻辑；`GameSettings` 默认存储收敛为 `PersistentSettingStore`，`PlayerPrefsSettingStore` 保留为可选后端（`GameAppSettings` Provider 下拉切换）。
#### Editor
- ⚠ 菜单路径 `Tools/Moirai/...` 统一到 `Moirai/...` 根菜单：手动入口改到 `Moirai` 根菜单下，按菜单字符串自动调度的编辑器脚本须把 `Tools/Moirai/` 前缀改为 `Moirai/`。
