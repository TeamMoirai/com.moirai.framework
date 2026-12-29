# Save 存档服务

> 单文件多数据块容器、可插拔序列化/加密/压缩、文件级版本迁移总线与无代码组件保存。

Save 服务（`SaveService`）提供 AAA 级存档基础设施：**四种可插拔序列化后端**（JSON 框架内置；MessagePack / MemoryPack / protobuf-net 各由 `plugin` 分支的同名插件提供，见下文《依赖》）、**文件级版本迁移总线**（版本链 + 审计 + 惰性回写）与**块级版本迁移**、**AES 加密管线**（密钥来源可插拔：静态口令 / 运行期口令注入 / HKDF 按用户派生）、**可选 GZip 压缩**与**无代码组件保存**（SourceGenerator 生成强类型捕获器）。命名空间 `Moirai.Atropos.Save`。

## 架构

```text
ISaveService（消费契约，自立：常量出自 SaveServiceDefaults，零基座引用；28 个公共 API 供互调与单测注入）
▲                          ▲
│ 消费                     │ 消费
SaveService（静态外观，写路径未就绪抛 GameException，读路径降级）
├── 能力协商（is ISaveBackend，internal 能力契约取代家族基座强转）
│     require 站点（写路径）：能力缺失抛 GameException 带迁移指引
│     peek 站点（读路径）：能力缺失降级 + 会话级一次性告警（等价未就绪语义）
├── 存储管线（[SerializeReference] 可切换）
│     PlainSaveBackend        明文直通
│     AESEncryptedSaveBackend AES-256-CBC + HMAC（encrypt-then-MAC），内嵌 [SerializeReference] 密钥提供方
├── 存储后端（[SerializeReference] 可切换，ISaveStorage + SaveStorageBackend）
│     FileSaveStorageBackend  本地文件（临时文件 + Flush(true) + 原子替换，默认）
│     CloudSaveStorageBackend 本地镜像 + 远端 KV（远端插拔件：RestCloudSaveKvStore 框架内置 / Unity Cloud Save 由 unity-cloud-save 插件提供）；管线级云同步（意图登记 → 后台泵回传 → 显式对账）
├── 转换链（顺序固定：Serialize → Compress? → Encrypt? → CRC）
│     压缩：ICompressionStrategy + SaveCompressionRegistry（GZip 内建 ID=1；未知 ID 读侧拒载）
│     密钥：IKeyDerivationStrategy + KeyDerivationStrategy（内嵌于 AES 处理器；Static 静态口令默认 / Passphrase 运行期注入 / HkdfPerUser 按用户派生）
├── 序列化后端（SaveBackendIds + ISaveSerializer + SaveSerializerRegistry）
│     Json（框架内置，默认）/ KeyValue（组件捕获格式保留标识）/ MessagePack、MemoryPack、Protobuf 各由 plugin 分支的同名插件提供
│     注册表不硬编码任何后端：框架内置实现、插件提供的实现与项目实现一律标 [RegisterSerializer]，由 SaveServiceCodegen 登记成 ID→工厂，首次查询到该后端才构造；Unregister(ushort) 连工厂记录一起摘除
│     代码式注册：Register(ISaveSerializer)/Register(ushort, Func<ISaveSerializer>)/Register<T>()（重复后端与保留区占号 fail-fast，KEY_VALUE=254 不可占用；自定义后端 ID 从 1000 起分配）
├── 多块容器（SaveFileContainer，手写二进制，块级 key/version/backend/bytes）
├── 数据模型（[SaveData] + SaveDataBlock.OnMigrate 版本迁移）
├── 迁移总线（SaveMigrationManager + ISaveMigrator：文件级版本链，加载/写入管线前置）
└── 无代码保存（[SaveField] + SaveComponent + SaveServiceCodegen 生成器 生成捕获器，[SaveComponentSchema] 模式版本）
```

## 文件格式

```text
[32B 明文头 "MRSA"][载荷]
头：[4B 魔数][4B 格式版本=2][8B UTC ticks][4B 载荷长][4B 载荷 CRC32][4B 压缩提供方 ID][4B 标志]
载荷 = Compress?(Container)；加密处理器下再包 [16B IV][AES-256-CBC][32B HMAC]
容器：[4B 魔数 "MRSB"][4B 容器版本=2][4B 块数]
      逐块 [4B 键字节长][键 UTF8][4B 模式版本][2B 后端][4B 载荷长][4B 载荷 CRC32][载荷]
```

- 文件头永远明文（不解密即可读保存时间）；头 CRC 防整档存储损坏、HMAC 防篡改（先验 MAC 后解密）
- 容器 v2 逐块 CRC32 自校验（头 CRC 放行后的第二道隔离层）：载荷校验不符的坏块跳过并记告警日志，其余健康块照常可救（**部分恢复**）；块框架（长度/键字段）越界的结构性损坏因后续块边界不可知，保留已解析前缀后终止。`TryLoadBlock` 对坏块键返回 `Corrupted`（区别于真无块的 `FileNotFound`）；坏块在下次写回时自然剔除（健康块保留）
- 容器 v1 旧档硬切作废：读取判别为 `UnsupportedVersion`，不做双格式兼容读
- 转换链顺序固定：序列化 → **压缩（可选，加密前）** → 加密 → CRC；读侧反向（解密 → 按文件头 ID 查注册表解压）——未压缩旧档原样透传（魔数/flags sniff 幂等，新旧档共存）
- 文件头 offset 24-27 为压缩提供方 ID（0 = 未压缩）；未知 ID 判别为 `UnsupportedVersion`，标志位与 ID 不一致判别为 `Corrupted`
- 密钥来源（`IKeyDerivationStrategy`）：静态口令 PBKDF2（`StaticKeyDerivationStrategy`，未配置时的占位默认）/ 运行期口令注入（`PassphraseKeyDerivationStrategy`，口令仅内存不落盘，未注入时读 `InvalidArgument`、写 fail-fast）/ HKDF-SHA256 按用户派生（`HKDFPerUserKeyDerivationStrategy`，多账号存档互相不可读）
- 原子写入：临时文件 `xxx.sav.tmp-{guid}` → `Flush(true)` → 替换目标（NTFS 走 `File.Replace`；无该能力的平台转 `FallbackReplace`——旧档先改名到 `xxx.sav.journal`，再把临时文件改名到位，到位失败当场抬回；进程崩在两步之间时由下次初始化按 `.journal` 抬回旧档）；启动期先做中断恢复，再后台清扫孤儿临时文件，两者持根级串行门与所有存档 IO 互斥；删除存档会连带清掉同路径 `.journal`，避免删掉的档被下次恢复抬回。**代价**：中转期间主档路径短暂缺席，此刻 `Exists()` / `EnumerateFiles()` 会把该槽报成不存在——列槽位的面板别把这一瞬当成空槽
- 读写全链路流式：写侧经 `WriteAtomic(Action<Stream>)` 委托写（占位头 → CRC 写透传 → 加密/压缩链 → 容器段流直灌 → 回填真头，零整档缓冲）；读侧头 32B → CRC 增量 → 解密/解压链 → 256KB 段池拉取 → CRC 校验 → 容器 `ReadOnlySequence` 跨段解析（单段快路径直通跨度解析器）；AES 档读为两遍流式（第一遍流式 HMAC 预验——先验证后解密杜绝填充 oracle；冻结 rewind 后第二遍限长 [IV‖密文] 解密链，HMAC 尾留段外，任意时刻关闭安全）
- 同文件读写经串行信号量排队（防并发读-改-写丢块）——串行门在 Handler 编排层，存储后端无感知
- 删除全族（单档/文件夹/根目录清空，同步与异步版）持「根目录 → 文件夹 → 文件」分层门（固定序取门防死锁），与块级读写互斥——存在性判定与删除同临界区完成，杜绝删除后并发写入复活文件；合规性数据清除（`DeleteAllSaveFiles`）结果可靠
- 存储层契约（`ISaveStorage`）：同步原语为契约核心（`Exists`/`TryReadAllBytes`/`WriteAtomic`/`DeleteFile`/`DeleteDirectory`/`EnumerateFiles`/`CreateBackup`/`RestoreBackup`）；流式原语下沉零整档缓冲 IO（`WriteAtomic(filePath, Action<Stream>)` 委托写——可寻址临时流内占位头→转换链→回填真头；`TryOpenRead` 可寻址只读流）；`TryGetWriteTimeUtc` 元数据查询支撑会话级增量守卫；异步包装默认线程池卸载（真异步后端覆盖并声明 `Capabilities`）；能力位含 `SyncReadsAuthoritative`（同步读是否权威——云后端 false，外观裸名同步读在非权威后端上记一次性告警引导改用异步 API）；读取错误分型返回、写入失败抛 `GameException`、删除幂等；实现必须纯 .NET（任意线程可调）

## 存档路径

`Application.persistentDataPath/Data/{folderName}/{fileName}{扩展名}`；扩展名默认 `.sav`（`SaveServiceSettings` 配置，传入文件名自动剥离扩展名后重追加）。

## 手动存档数据脚本（含版本升级）

```csharp
[SaveData("PlayerStats", version = 3, Backend = 1)] // 1 = MessagePack；线标识：0 Json / 1 MessagePack / 2 MemoryPack / 3 Protobuf（254 组件捕获格式保留，0-255 为框架占号，自定义从 1000 起）
public sealed class PlayerStatsData : SaveDataBlock
{
    public int Level;
    public long Gold;

    protected internal override void OnMigrate(int fromVersion)
    {
        // switch 级联惯例：v1→v2→v3 逐级 fallthrough，就地修正字段
        switch (fromVersion)
        {
            case 1: Gold = 0; goto case 2;
            case 2: Level = 1; break;
        }
    }
}
```

- 块写入时记录声明版本；加载时存档版本 < 声明版本 → 级联迁移（内存修正，下次写入持久化）；> 声明版本 → `UnsupportedVersion` 拒绝
- 二进制后端要求类型带各自 AOT 标注：MessagePack `[MessagePackObject]`+SG、MemoryPack `[MemoryPackable]` partial+SG、protobuf-net `[ProtoContract]`+BuildTools SG；未标注类型 IL2CPP 不受支持

## 版本迁移总线（文件级）

块级 `OnMigrate` 处理**单类型**模式演进；迁移总线（`SaveMigrationManager` + `ISaveMigrator`）处理**整档**数据版本——跨块改名、字段改型、废弃块清理等横向变更。两条轨道独立可组合，加载管线上总线**先于** `OnMigrate` 执行。

### 启用与版本模型

- 版本号 int 递增：`0` = 版本化前基线存档；游戏层启动期设置 `GameApp.Save.CurrentSaveVersion = N`（默认 `0` = 总线完全旁路，零开销）
- 采纳仪式：启用版本化且存在旧档时，须注册自版本 `0` 起的迁移链（无元数据块的旧档按版本 `0` 处理；形状未变可注册空迁移器桥接 `0→1`）
- 版本盖章：总线激活后，任何落盘的存档自动在 `__meta` 元数据块写入当前 `SaveVersion`（游戏层无需手动赋值；语义化三段式可按 `主*10000+次*100+修订` 映射为 int，映射规则项目内固化）

### 迁移器（ISaveMigrator）

```csharp
public sealed class SaveMigratorV1ToV2 : ISaveMigrator
{
    public int FromVersion => 1;
    public int ToVersion => 2;
    public int Priority => 0;   // 同一边多个迁移器按 Priority 升序执行
    public string MigratorId => "player_stats_1_2"; // 迁移历史对账用的稳定 ID（不存类型全名）

    public UniTask Migrate(SaveMigrationContext ctx)
    {
        ctx.RenameBlock("oldKey", "newKey");
        ctx.RenameField<PlayerData>("gold", "coins");                   // 块键经 [SaveData] 声明解析（也可显式传键）
        ctx.RetypeField<int, string>("profile", "level", v => v.ToString());
        ctx.TransformBlock<PlayerData>("profile", old => new PlayerData { /* … */ });
        ctx.DeleteBlock("obsolete");
        return UniTask.CompletedTask;
    }
}
```

- 注册：实现类由 SaveServiceCodegen 生成器 扫描经模块初始化器自注册（AOT 安全；要求具体非抽象类、非私有嵌套、可访问无参构造，否则报 MA3002）；也可 `GameApp.Save.RegisterMigrator(...)` 手动注册。非法版本边（`To <= From`）注册期抛 `ArgumentException`——仅允许升级方向，天然防环
- 执行约束：迁移在加载/写入管线内**同步执行**（串行门持有期，可能在主线程）——`Migrate` 必须同步完成，禁止切线程或返回未完成任务（fail-fast `MigrationFailed`）；禁止触达 Unity 主线程 API
- 目标块/字段不存在时操作为无操作（返回 `false`，兼容从未写过该块的旧档）；反序列化失败等真异常中止整条链
- 字段级操作（`RenameField`/`RetypeField`）支持 JSON（需 Newtonsoft.Json）与 KeyValue 块；**二进制后端不支持字段级操作**（命中即记迁移失败并中止整条链——用 `TransformBlock<T>` 保留旧类型整对象迁移，键序纪律见下方分析器）

### 链语义与错误分型

- 版本相等短路；`文件版本 > 当前版本` → `UnsupportedVersion`（拒绝降级）；链缺失/歧义（同起始版本多条不同目标边）/迁移器异常 → `MigrationFailed`（经 `SaveFailedEvent` 事件 `Migrate` 阶段观测）。迁移失败即中止且档不变，失败步不落史
- **写入自愈**：任何读-改-写（块写入/组件块 upsert/块删除回写）触达旧版本档时先迁移再合并——任何落盘文件恒为当前版本，杜绝新形态块落入旧档后被迁移链误变换
- **回写策略**：加载触发迁移成功后按处理器的 `m_MigrationWriteBack`（默认开）惰性回写（避免每次加载重跑迁移链）；关闭时迁移仅作用于内存，同文件同会话不重复迁移（会话级缓存），盘上保持旧版本
- **审计**：每个迁移步向 `SaveMetadata.MigrationHistory` 追加 `"{起始}->{目标}|{迁移器稳定 ID}|{UTC ticks}|ok"`（随回写持久化，游戏层只读）。稳定 ID 取 `ISaveMigrator.MigratorId`——混淆与热更后类型名会漂移，历史里不存类型全名；未声明时回落 `"{From}>{To}#{Priority}"`，同边同级的多个迁移器会撞名，须显式声明。不符合格式的既有记录按不透明串读取且不回写改写；编解码唯一入口是 `SaveMigrationHistory.FormatEntry` / `TryParseEntry`
- **显式迁移**：`GameApp.Save.MigrateSave(fileName)` / `MigrateSaveAsync`——启动期批量修复旧档用；迁移成功**强制回写**（不受回写设置约束）；处理器未就绪返回 `HandlerNotReady`
- 会话缓存失效：`RestoreBackup` 与删除类操作自动失效对应路径（或全量）的会话缓存

### 组件模式版本（无代码链）

- 组件类标注 `[SaveComponentSchema(version)]`（缺省 1）→ 生成器发射捕获器 `SchemaVersion`；保存时按组件类型写入 KVT 块内 `$schemas` 作用域（该保留键不可能与类型全名冲突）
- 恢复时存档版本与捕获器当前版本不符：组件实现 `ISaveComponentMigrator` → 路由到 `OnMigrateComponent(fromVersion, ref reader, recordCount)`（须恰好消费 recordCount 条记录）；未实现 → 记告警并按键匹配容错恢复
- 旧格式块（无 `$schemas`）按当前版本处理（KVT 键匹配天然向后兼容）

### 二进制后端键序冻结（分析器 MA3100/401）

- `SaveServiceCodegen.dll` 内置 `SaveSchemaAnalyzer`：`[SaveData(Backend=MessagePack/MemoryPack/Protobuf)]` 类型的成员键序号（`[Key]`/`[MemoryPackOrder]`/`[ProtoMember]`）与快照比对——MA3100 键序重排告警、MA3101 成员删除且未重写 `OnMigrate` 告警（均 Warning）
- 快照为附加文件 `.SaveSchemaSnapshot`（行格式 `类型全限定名|成员名:序号;…`，序号 -1 = MessagePack 字符串键模式），纳入版本控制随模式演进更新；快照缺失时分析器静默
- **快照生成**：菜单 `Moirai/Save/Export Schema Snapshot` 一键扫描全部二进制后端 [SaveData] 类型并写出项目根目录 `.SaveSchemaSnapshot`（提取规则与分析器逐条对齐，成员按名排序保证 diff 稳定）；二进制线格式变更前重新导出即推进基线
- Unity 编辑器无 AdditionalFiles 界面，经 `csc.rsp` 的 `/additionalfile:` 或 CI `dotnet build` 接线

## 无代码保存（组件勾选字段）

1. 玩法组件声明为 `partial class`，字段标 `[SaveField]`（可选显式存档键，重命名字段时保键稳定）：

```csharp
public partial class Player : MonoBehaviour
{
    [SaveField] private int _hp;
    [SaveField("bag_items")] private List<int> _items;
    [SaveField] private Dictionary<string, int> _inventory;
    [SaveField] private PlayerStats _stats;          // 嵌套 [SaveData] 数据类
    [SaveField] private EnemyAI _target;             // 场景引用（目标须挂 SaveObjectIdentity）
    [SaveField] private Texture2D _icon;             // 资产引用（须登记进 SaveAssetCatalog）
}
```

2. GameObject 挂 **Save Component**：Inspector 里添加目标组件绑定并勾选参与存档的字段（块键空缺时自动派生 `场景命名空间:物体路径`——已保存场景命名空间为场景资产路径（同名 Additive 场景防撞键），未保存/动态场景为场景名；物体路径为场景根到物体的**完整名称链**，同名兄弟/同名场景根自动追加 `[N]` 序号消歧，杜绝跨分支撞键覆盖）。
3. 运行期 `GameApp.Save.SaveComponentsAsync(fileName)` / `LoadComponentsAsync(fileName)` 触发——编译期生成的强类型捕获器零反射捕获，按勾选掩码过滤；未知键跳过、缺失键保留当前值（字段增删天然向后兼容）。

### 支持的字段类型（SG v2）

- **标量**：基元/枚举/string/DateTime/TimeSpan/Unity 数学类型（Vector2/3/4、Quaternion、Color、Rect、Bounds）。
- **集合**：数组 `T[]`、`List<T>`、`Queue<T>`、`Stack<T>`、`HashSet<T>`、`Dictionary<K,V>`；元素递归支持标量与嵌套数据类（含集合套集合）；映射键仅限标量/枚举；**引用类型暂不支持作集合元素**（报 MA3008）。恢复为**替换语义**（读回新容器实例）；null 与空集合严格区分；`Stack<T>` 按栈顶→栈底写出、恢复逆序压栈还原 LIFO。
- **嵌套数据类**：标注 `[SaveData]` 的非 MonoBehaviour class，捕获其**全部 public 实例字段**（键 = 字段名，对齐 JSON 惯例；Key/Version 参数在嵌套语境不使用）。循环引用/抽象类/无可访问无参构造/struct 报 MA3007；`SaveDataBlock` 子类不能作嵌套字段（走手动轨块 API）。
- **场景对象引用**（GameObject/Component 派生字段）：捕获存目标 `SaveObjectIdentity` 的**稳定 ID**（编辑器期 OnValidate 烘焙 GUID，空则自动赋值），恢复经 `SaveEntityRegistry` 反查当前场景内同 ID 对象（Component 字段经 `GetComponent<T>` 解析）。目标未挂 SaveObjectIdentity 时捕获写 Null 并记告警；档内 ID 在当前场景不存在时恢复为 null 并记告警。复制物体（Ctrl+D）会连 ID 拷贝——重复 ID 运行期首到先得并记告警，清空 ID 字段可重新烘焙。每个场景引用字段生成 MA3005 Info 指引。
- **资产引用**（Texture/SO/Material 等其余 UnityEngine.Object 派生字段）：捕获经 `SaveServiceSettings.m_AssetCatalog`（SaveAssetCatalog SO）查 object → AssetService 定位串写入；恢复按定位串经同一目录反查资产——**目录制双向解析，不触发运行时加载**（保持捕获器同步契约、零租约负担）。被引用资产须先登记入册；未登记/无目录时捕获写 Null 并记告警。声明为 `UnityEngine.Object` 基类的字段无法区分场景/资产，报 MA3006 且不参与捕获。程序化修改目录条目（编辑器工具/导入器直改 `m_Entries`）后必须调用 `SaveAssetCatalog.InvalidateLookup()`——查找表延迟构建，缓存不失效既看不到新条目也无法拦截重复登记。

### 生成器诊断

MA3000 字段类型不支持；MA3001 存档键重复；MA3002 迁移器无法自注册；MA3003 所在类型及其嵌套外层链须均为 partial class；MA3004 需实例字段；MA3005 场景引用需 SaveObjectIdentity 指引（Info）；MA3006 引用类型声明为 UnityEngine.Object 基类（Warning，字段跳过）；MA3007 嵌套数据类型无效；MA3008 集合元素/映射键值类型不支持。修改生成器源码（`SourceGenerators/Source~/SaveServiceCodegen/`）后必须 `dotnet build -c Release -t:Rebuild` 强制全量重建 `SourceGenerators/SaveServiceCodegen.dll`（增量构建在输入缓存未过期时会跳过编译产出残缺 DLL）。

### 内置捕获器（引擎组件）

引擎组件无 `[SaveField]` 标注——框架内置手写捕获器，勾选清单来自捕获器字段表（Inspector 无 [SaveField] 字段时自动回退展示）：

| 组件 | 字段 | 说明 |
|---|---|---|
| `Transform` | `localPosition` / `localRotation` / `localScale` | 局部空间——实体父子接线后局部坐标天然正确 |
| `Rigidbody` | `linearVelocity` / `angularVelocity` | 物理运动态持久化；恢复仅作用于非运动学刚体（运动学速度由动画/脚本驱动，写回无物理意义） |
| `ParticleSystem` | `time` | 粒子播放进度；恢复直接写 `ParticleSystem.time`，播放态时方有视觉效果 |

## 动态实体持久化（预制体差分）

运行期经预制体生成的物体（怪物/掉落物/临时建筑等）按「生成表 + 每实体差分块」持久化：

1. **登记预制体**：创建 `SavePrefabRegistry` SO（Create → Moirai → Save Prefab Registry），为每个可持久化预制体登记**稳定键**（存档内引用标识，改名即毁档）与 **AssetService 定位串**（YooAsset 地址），并在存档设置 `m_PrefabRegistry` 引用。
2. **实体根挂 SaveComponent 并勾选字段**（含 Transform 内置捕获器字段以持久化位置/旋转/缩放）。
3. 游戏代码用持久化生成/销毁对替代 `Instantiate`/`Destroy`：

```csharp
// 生成（登记进会话生成表；未激活临时父技巧——先注入稳定 ID/块键，就位后激活，Awake 即见最终状态）
GameObject goblin = GameApp.Save.InstantiatePersistent("goblin", pos, rot);
// 销毁（动态实体移出生成表→数据块下次保存时清理；场景预置对象记入销毁表→恢复时销毁）
GameApp.Save.DestroyPersistent(goblin);
// 保存/恢复（恢复 = DestroyUnwanted → SpawnMissing → 父子接线 → RestoreAll → 激活 + SaveEntityRestoredEvent 事件）
await GameApp.Save.SaveEntitiesAsync("slot1");
await GameApp.Save.RestoreEntitiesAsync("slot1");
```

- **模板差分**：实体捕获与预制体模板基准（每稳定键会话级缓存一份基准 KVT）逐字段比对，**只写相对模板的变动字段**（嵌套对象递归差分；集合任一变动整条携带，元素级差分为 v2 范围）；恢复 = 实例化（天然模板默认值）+ 应用差分，存档增量最小化。基准不可用（预制体未登记/无根 SaveComponent）时退化为全量写入。
- **块布局**：实体表 = 保留块 `__entities`（生成记录 EntityId/PrefabKey/SceneName/ParentId + 预置对象销毁 ID）；实体数据 = 每实体一个 `entity:{EntityId}` 块（实体组件块键由管线在激活前改写）。**组件存取 API 跳过 `entity:` 前缀块**——完整世界存取 = `SaveEntitiesAsync` + `SaveComponentsAsync`，恢复 = `RestoreEntitiesAsync` + `LoadComponentsAsync`（顺序：先实体后组件）。
- **CarryForward 语义**：保存仅 upsert 活跃实体，未访问场景与生成失败实体的块原样滞留；绕过 `DestroyPersistent` 直接 `Object.Destroy` 的实体，其记录与块同样滞留（须走显式销毁移除）。恢复后会话生成/销毁表以档案状态整体替换。
- **增量保存**：会话级脏跟踪（按档键控基准 = 实体表字节 + 逐实体差分载荷 + 档写入时间）——均未变化时零 IO 跳过（无事件）；有变化时单趟合并（读档 → 自愈迁移 → 删陈旧 → upsert → 原子写回）仅写脏块（仅变化块触发 `SaveBlockChangedEvent`）；基准失效（首次保存 / 恢复后 / 档被外部改写——写入时间守卫经 `FileInfo.Refresh` 新鲜元数据判定，防 NTFS 缓存滞后误判）保守走全量合并（孤儿清理由读档后解析）。
- **线程归属**：实体/组件外观异步 API 的 IO 在工作线程，读档续体返回后先切回主线程再执行场景操作与字段写回（Unity API 恒主线程）。
- **父子与场景落位**：生成记录的 ParentId（父级须挂 SaveObjectIdentity，否则父子关系不持久化并记告警）在恢复第二轮接线；SceneName 场景已加载则落位其中，否则落位活跃场景并记告警——**落位回落不改写场景归属**（生成表保持档案原 SceneName，下次会话场景加载时实体回到原场景，不漂移）。稳定 ID 查询走 `SaveEntityRegistry`——场景作用域表（场景卸载清扫）+ 全局作用域表（DontDestroyOnLoad 对象常驻）双表。
- **恢复时序**：生成保持未激活直到差分块写回完成——Awake/OnEnable 即见最终父级与恢复后字段值（游戏逻辑须读档后状态时监听 `SaveEntityRestoredEvent` 事件或在 Start 之后）。差分块损坏的实体记错误日志并按模板默认恢复（不阻断其它实体）。
- **降级契约**：`InstantiatePersistent`/`DestroyPersistent` 不依赖存档处理器（注册表与资源服务可用即可），预制体键未登记/加载失败记错误日志返回 `null`；`SaveEntitiesAsync` 在处理器未就绪时抛 `GameException`；`RestoreEntitiesAsync` 静默降级为空任务。
- **预制体资产不烘焙 ID**：`SaveObjectIdentity.OnValidate` 跳过预制体资产本体（资产上的 ID 会被全部实例共享而必然撞键）；场景内实例仍各自烘焙，动态实体由生成管线在激活前注入每实例唯一 ID。

| API（实体分部） | 说明 |
|---|---|
| `InstantiatePersistent(prefabKey, position, rotation, parent)` | 同步生成持久化实体（模板经 AssetService 加载；失败返回 `null`） |
| `InstantiatePersistentAsync(prefabKey, position, rotation, parent, ct)` | 异步生成（取消时返回 `null`） |
| `DestroyPersistent(target)` | 销毁并登记语义（动态实体移表 / 预置对象记销毁表 / 无身份物体仅销毁） |
| `SaveEntitiesAsync(fileName, folderName, ct)` | 写入实体表与全部活跃实体差分块（预热基准→差分捕获→增量判定→单趟合并；零变化零 IO 跳过；失败抛 `GameException`） |
| `RestoreEntitiesAsync(fileName, folderName, ct)` | 按档案状态整体重建实体（DestroyUnwanted→SpawnMissing→RestoreAll；逐个触发 `SaveEntityRestoredEvent`） |

## 截图与元数据镜像

存档槽位缩略图管线：帧末捕获屏幕（`ScreenCapture.CaptureScreenshotAsTexture`，**仅运行态主线程**）→ GPU Blit 降采样到小尺寸 RenderTexture + 小图回读（保纵横比、不放大，最长边经 `m_ScreenshotMaxDimension` 配置，默认 256；规避 4K 全尺寸 CPU 滤波与回读卡顿）→ 主线程 PNG 编码一次 → 经存储层原子写 sidecar `{存档基名}.screenshot.png`（与存档同目录；云存储后端天然跟随）。

- **元数据镜像**：截图成功后镜像保留块 `__meta`——`ThumbnailFileName`（sidecar 文件名）与 `SceneName`（活动场景名）由管线自动填充；`PlayTimeTicks`（`TimeSpan` ticks）由游戏层按自身累计口径写入。既有元数据损坏时不覆盖（记告警并跳过镜像，保留抢救空间）。
- **保存联动**：`m_CaptureScreenshotOnSave` 开启后，`SaveBlockAsync` / `SaveComponentsAsync` 成功即自动捕获（保留块 `__` 前缀豁免——元数据镜像回写不递归）；联动失败不回传保存结果，联动取消不外溢到保存方令牌。
- **生命周期级联**：`DeleteSave` / `DeleteSaveAsync` 删除存档时级联删除 sidecar（防止同名新档复活陈旧缩略图）；目录级删除天然覆盖。
- **降级契约**：处理器未就绪返回 `HandlerNotReady`；非运行态/批处理模式返回 `NotSupported`（记告警）；sidecar 写入失败返回 `IoFailed` 并记错误日志（不上抛）。截图成功派发 `SaveScreenshotEvent` 事件。

| API（截图分部） | 说明 |
|---|---|
| `CaptureScreenshotAsync(fileName, folderName, ct)` → `SaveError` | 捕获截图 + 写 sidecar + 镜像元数据 + 派发事件（仅运行态主线程） |

## 云存档一体（本地镜像 + 远端 KV）

`CloudSaveStorageBackend`（存储后端插拔件，经处理器的 `m_StorageBackend` 配置）：本地文件镜像 + 远端 KV，读按冲突策略裁决；经存档管线的每次写入与删除**最终**到达远端（意图登记 → 后台泵回传 → 显式对账拉取），离线与强退不丢意图。远端 KV 语义抽象为 `CloudSaveKvStore`（[SerializeReference] 插拔件）——框架内置 **`RestCloudSaveKvStore`**（自定义 REST），UGS 云端后端由 `plugin` 分支的 `unity-cloud-save` 插件提供，项目亦可实现自定义后端。

- **键规范**：云端键 = 相对存档数据根目录（`persistentDataPath/Data/`）的路径，`/` 分隔（如 `Save/slot1.sav`）——不携带本机目录结构，跨设备一致。
- **错误语义**：远端不可达/失败/未登录一律抛异常，后端归一为**离线降级**（降级本地镜像直通并记告警）；缺档非错误（读 `null` / 存在性 `false` / 删除幂等）。
- **REST 后端（`RestCloudSaveKvStore`）**：配置端点根地址 / 键前缀（多租户命名空间）/ 认证头 / 超时；认证值经代码注入的动态令牌提供方优先于静态配置（防密钥随设置资产入库）。REST 契约：`GET/HEAD/PUT/DELETE {baseUrl}/{keyPrefix}{key}`（路径段逐段 URL 转义；读 404 = 缺档）+ `GET {baseUrl}?prefix=` 枚举下推（JSON 信封 `[{"key","size","modified","revision"}]`，返回键须含键前缀——本端剥离并二次校验，前缀外键防御性跳过）。修订号双通道（`X-Save-Revision` 首选 / `ETag` 回退，均无 = 0 回退时间戳裁决）；远端时间戳 `Last-Modified` → 响应 `Date` 回退链；超时归一 `TimeoutException`、非约定状态码归一 `IOException`。HttpClient 纯 .NET 传输（任意线程可调；**WebGL 无 raw socket 不可用**，WebGL 项目选 UGS 或 UnityWebRequest 自定义后端）。
- **UGS 后端（`plugin` 分支的 `unity-cloud-save` 插件，程序集 `Moirai.Plugin.UnityCloudSave`）**：装了 `com.unity.services.cloudsave` 后由该插件 asmdef 的 versionDefines 自动定义 `UNITY_CLOUD_SAVE_INSTALLED`，后端才编得进来、才进 `SaveServiceSettings` 的 Provider 下拉（该包的版本以工程 UPM 面板实际能装到的为准，插件清单未把它写成 `upmDependencies`，需自行安装）。前置 `UnityServices.InitializeAsync()` + 玩家登录（Authentication），未就绪抛异常走离线降级；缺档经 `CloudSaveException.Reason == NotFound` 判 null/false/幂等。Player Files API 承载（配额：每玩家 200 文件 / 1GB）；WriteLock 为 etag 语义字符串（非单调数值）——`WriteAsync` 恒返回 0，裁决走 `FileItem.Modified` 远端权威时间戳通道；SDK 不接收取消令牌（调用前协作式检查，已发出的请求无法中止）。
- **管线级云同步（推送）**：同步原语在落镜像的同时登记待回传意图（先记意图后落数据——意图追加进待同步日志 `<数据根>/.cloud-sync.pending`，进程在两步之间崩溃只多一条无害记录，重放推送镜像当前内容）；处理器持有的后台泵（`RunTrackedAsync` 在途登记，纳入关停排空）以 1 秒合并窗并趟回传（连续提交并成一趟），远端失败按指数退避重试（上限 60 秒），日志随每项回放成功整写收敛。存档后立刻退出由关停收尾直通回传补上（不带合并窗，受单服务预算约束；超预算取消，记录留待下次启动补传——镜像已提交不丢档）；启动维护段加载日志复原上次会话意图并自动补传。远端失败**不阻断本地提交**——本地提交是唯一事实源，远端回传是幂等的事后步骤。镜像独有回传另有失败冷却（默认 30s，冷却期内读路径不重试，积压由重放兜底）。
- **管线级云同步（拉取）**：`GameApp.Save.SynchronizeAsync()` 显式对账（宿主在启动或进入存档界面时 `await`，零隐式网络等待）——先推送待同步变更（本机删除先于拉取确认，不被拉取复活），再列远端键、持文件门逐档调读裁决拉取（等门的读方不会读到同步中途的档）；完成后宿主再列档/读档即见远端最新状态。后端无云同步能力（本地文件后端）空完成。
- **语义表**：同步门面 `SaveBlock` / `DeleteSave` 与异步门面写入删档 = 镜像提交 + 记意图后立即返回（完成 ≠ 已上传）；远端不可达 = 泵按退避重试，日志保留，本地读写不受影响；离线存档 → 联网 = 下一轮重试把积压全部推出（同键合并为一次）；强退 / 崩溃 = 意图先于数据落盘，下次启动维护段后补传；**清空全部存档（`DeleteAllSaveFiles`）= 记为空前缀删除，传播到远端整个命名空间——与 API「清空全部」的语义一致，属高危操作**；读恒走本地镜像，远端内容经 `SynchronizeAsync` 对账后可见。
- **枚举下推**：`EnumerateAsync(prefix, ct)` 前缀重载——默认实现全量枚举后客户端过滤；支持服务端前缀过滤的后端覆写即降低流量（槽位枚举与前缀删除均经此通道）。
- **读裁决**（`ESaveSyncPolicy`）：`Latest` 新者优先 / `LocalWins` 本地权威 / `CloudWins` 云端权威 / `Custom` 逐键委托 `SaveSyncConflictResolver`（未配置回退 Latest 并记告警；裁决条目携带双方尺寸与修订号——枚举路径远端尺寸取清单 SizeBytes，不从空载荷推导）。**裁决去时钟化**：远端提供单调修订号（`CloudKvEntry.Version` > 0）时按版本号裁决——镜像已同步修订号记录于 `{file}.cloudver` sidecar，镜像脏判定用镜像与 sidecar 的本地 mtime 失配（同一本地时钟，客户端与远端时钟偏移不参与）；无版本号后端回退时间戳比较（下载已把远端权威时间戳转写镜像）。单侧存在时自动对齐另一侧（远端独有 → 下载刷新镜像并保留远端时间戳与版本；镜像独有 → 回传补传远端）。`WriteAsync` 返回远端分配的修订号（0 = 后端不提供版本号）。
- **同步原语只作用本地镜像，并登记待回传意图**（同步裸名 API 不见远端；远端同步由后台泵与 `SynchronizeAsync` 驱动）；单槽备份（`.bak`）与本地隔离诊断 sidecar（`.corrupt`）为本地概念不随云同步；目录级删除登记前缀删除意图（数据根目录 = 空前缀，重放清空整个远端命名空间）。
- **能力声明**：`Capabilities.SupportsTrueAsyncIO = true`（远端网络 IO 为真异步）；`SyncReadsAuthoritative = false`（同步读非权威——同步原语只读本地镜像，外观裸名同步读在本后端上记一次性告警，引导经 `SynchronizeAsync` 对账后获取远端内容）；WebGL 等平台同步读不可用的约束不适用于本后端——同步 API 只读本地镜像恒可用。

## 工具链（调试器与编辑器）

- **游戏内调试器窗口** `Profiler/Save`（`SaveServiceDebuggerWindow`，`SaveService.OnInit` 自动注册）：管线状态（处理器/存储后端/压缩/默认后端/截图开关）、槽位清单与选中槽位详情（块表、元数据、坏块红色高亮、截图 sidecar 状态）。文件夹/槽位选择控件常驻，数据区 1s 节流重建。
- **存档浏览器编辑器窗口**（`Moirai/Save/Save Browser`）：浏览 `persistentDataPath/Data/` 下文件夹与槽位；块表（键/版本/后端/大小/逐块错误）；未加密档内容预览（JSON 块原文美化 / KVT 块**结构化树预览**（嵌套对象/集合/映射缩进展开，解析失败回退十六进制采样）/ 其余后端十六进制采样）；备份/恢复备份/删除（含截图 sidecar 级联）/打开目录。编辑器经设置的存档处理器读取（解密链/存储后端/压缩配置与运行时一致）——加密档照常预览；密钥材料不匹配的档按坏块/不可读呈现。
- **资产引用收集器**（`Moirai/Save/Collect Asset References into Catalog`）：扫描已打开场景的 SaveComponent，把资产引用字段当前引用的项目资产登记进 `SaveAssetCatalog`（定位串按文件名寻址约定推导，自定义寻址项目须复核；场景对象实例仅告警）——消除「漏登记 → 捕获写 Null」面。同一次扫描内同一资产只登记一次（本地去重集，不依赖目录延迟缓存）；有新增时自动 `InvalidateLookup` 并保存资产。
- **SaveComponentEditor 补强**：字段勾选清单标注引用类别（场景引用 = GameObject/Component 派生字段，资产引用 = 其余 UnityEngine.Object 字段）并给出 Identity/Catalog 配置提示；每个绑定显示模式版本（SG 发射值优先 → `[SaveComponentSchema]` 声明 → 缺省 1）。

## 公共 API（静态外观）

跨包同步 API 消费现状登记（2026-11-23 审计；迁移决策归各消费包，本包不代执行）：
`com.moirai.juice` AchievementManager（:156 同步 `DeleteSave` 重置清理；:171/:183 已走异步 `LoadAsync`/`SaveAsync`）、`com.moirai.platformer` GameManager（:346-348 同步 `DeleteSaveFolder` ×3，重置流程）与 SaveResetButton（:12-13 同步 `DeleteSaveFolder` ×2，UI 点击）——同步调用均为低频运维/用户触发场景，按「保留同步」登记；高频/大数据量消费方新增时须走异步 API 族（契约 remarks 已逐方法写明）。



### 版本迁移

| API | 说明 |
|---|---|
| `CurrentSaveVersion { get; set; }` | 当前存档数据版本（int 递增；启动期主线程设置，默认 0 = 迁移总线未激活） |
| `RegisterMigrator(ISaveMigrator)` | 手动注册迁移器（自注册之外的补充通道；非法版本边抛 `ArgumentException`） |
| `MigrateSave(fileName, folderName)` / `MigrateSaveAsync(...)` | 显式迁移整档到当前版本（迁移成功强制回写；缺档 `FileNotFound`，未就绪 `HandlerNotReady`） |

### 块级（主体）

| API | 说明 |
|---|---|
| `SaveBlockAsync<T>(data, fileName, key, folderName, ct)` | 5 参友好入口：自动按 `[SaveData]` 解析序列化后端与数据版本，成功后执行保存时截图联动（`m_CaptureScreenshotOnSave`）；读-改-写合并块（原子替换；同文件写串行排队） |
| `SaveBlockAsync<T>(data, fileName, key, folderName, backend, dataVersion, ct)` | 原始块写入（显式后端/版本，不触发截图联动；元数据镜像回写走此重载避免递归） |
| `LoadBlockAsync<T>(fileName, key, folderName, ct)` | 读块，失败返回 default |
| `TryLoadBlockAsync<T>(...)` → `SaveResult<T>` | 错误判别（FileNotFound/Corrupted/IntegrityCheckFailed/UnsupportedVersion…） |
| `DeleteBlockAsync(fileName, key, folderName, ct)` | 删块（最后一块删除时整档移除） |
| `GetBlockInfos(fileName, folderName)` | 块元信息枚举（键/版本/后端/大小/逐块错误分型；坏块列入，`Error != None` 时框架字段仅 `HasMetadata` 为真可信） |
| 同步对 `SaveBlock` / `LoadBlock` / `TryLoadBlock` / `DeleteBlock` | 主线程阻塞版（退出前落盘等场景） |

### 便捷（单对象快速通道，映射保留块 `__main__`）

`SaveAsync<T>` / `LoadAsync<T>` / `TryLoadAsync<T>` / `Save` / `Load` / `TryLoad`——单对象读写快捷入口，与块写入一样解析 `[SaveData]` 并触发保存时截图联动。

`SaveComponentsAsync` / `LoadComponentsAsync` / `InstantiatePersistent*` / `SaveEntitiesAsync` / `RestoreEntitiesAsync` / `CaptureScreenshotAsync` / `SynchronizeAsync` 均为实例扩展方法：能力协商与存储写入始终作用于扩展接收者 `ISaveService`，隔离 `ServiceWorld` 或测试桩不会回落默认世界。

### 元数据 / 槽位 / 备份

| API | 说明 |
|---|---|
| `SaveMetadataAsync` / `TryLoadMetadataAsync`（+同步对） | 槽位元数据（保留块 `__meta`，JSON 后端） |
| `GetSaveFiles(folderName)` / `GetSaveFilesAsync` | 槽位枚举（按时间倒序） |
| `FileExists` / `DetermineSavePath` | 查询与路径 |
| `DeleteSave` / `DeleteSaveFolder` / `DeleteAllSaveFiles`（+Async 对） | 删除（退避重试；单档删除级联截图 sidecar） |
| `TryDeleteSave` / `TryDeleteSaveFolder` / `TryDeleteAllSaveFiles`（+Async 对） | 带存在性判别的删除（返回 bool——`true` = 存在并已删除；`false` = 目标本不存在或处理器未就绪，未发生删除；事件行为与 void 族一致） |
| `CreateBackup` / `RestoreBackup` | 单槽 `.bak` 备份/恢复（原子替换） |

### 降级契约（处理器未就绪）

写路径（`SaveBlock`/`SaveBlockAsync`/`SaveComponentsAsync`/`SaveEntitiesAsync`/`SaveMetadata`/`SaveMetadataAsync`）**抛 `GameException`**——不静默丢档；读返回 default；`TryLoad*` 返回 `Failure(HandlerNotReady)`；删除/枚举 no-op 或空数组；`TryDelete*` 族返回 `false`。

### 事件（GameApp.Save.Events）

`EventBus` 单通道（`EventBus.Subscribe<T>(in T e)` 订阅），事件类型均为只读 struct（`Models/Events/`，字段内联无 Args 孪生）。全部主线程派发：主线程操作内联直发（零闭包），异步操作工作线程完成后经 `MainThreadDispatcher.Send<TState>` 状态化入队（池化工作项 + 静态 lambda 缓存——稳态零分配）。`OnShutdown` 不清理订阅者——订阅方自行退订防泄漏。

| 事件 | 时机 |
|---|---|
| `SaveSlotChangedEvent` | 槽位写入（`Saved` 创建/更新合并语义）/删除/备份创建/备份恢复；目录级批量删除 `FileName` 为 null |
| `SaveBlockChangedEvent` | 块保存/删除完成（fileName+key+后端+字节数）；幂等空删不触发 |
| `SaveProgressEvent` | 组件存取按批回报（每 8 个一批 + 最终必报；`ShouldReportProgress`；`Kind` 分存/取） |
| `SaveFailedEvent` | 失败（`ESaveFailureStage` 阶段 + `SaveError`；`Operation` 分存/取）；写路径同时 fail-fast 上抛 `GameException`；缺档/无块（FileNotFound）不触发 |
| `SaveEntityRestoredEvent` | `RestoreEntitiesAsync` 恢复管线逐个实体触发（激活后；载荷 = 实体 ID + 预制体键 + 实例） |
| `SaveScreenshotEvent` | 截图管线成功完成（fileName+sidecar 文件名+缩略图宽高） |

### 关闭语义（异步关闭与在途操作）

处理器实现 `IAsyncShutdownService`，由容器在异步关闭管线里驱动（`GameServices.ShutdownAsync` / `ServiceWorld.DisposeAsync`，预算与冲刷见 [Kernel](Kernel.md)〈异步关闭〉）：

- **全部异步入口登记在途**：块读写 / 删块 / 删档 / 显式迁移 / 槽位枚举 / 组件块读写删 / 截图 sidecar 写入，调用方令牌一律与服务令牌链接。同步 API 不登记——它们在调用线程内联完成，不存在在途。
- **关闭请求后拒绝新操作**：异步入口同步抛 `GameException`（`Operation '...' was rejected: the service is shutting down.`），不进任务。多步流程（截图镜像、组件存取）在关闭请求后发起的后续步骤同样被拒，整条流程以该异常收尾。
- **排空**：已登记的操作在宿主预算（`GameAppSettings` 的单服务关闭预算，默认 2 秒）内等待结束；预算耗尽记一次 `Fatal` 后放行同步收尾，此时可能有尚未落盘的最后一次写入。
- **在途写入的结局只看提交点**：未过提交点（临时文件落盘、原子替换之前）的写入被取消，临时文件随即可删，原档字节不变；已过提交点的写入照常落盘并如实回报成功。两种结局都不产生半档，目录里不会留下 `.tmp-*` / `.journal` 残留。
- **在途读取一律取消**：关闭中读回的数据不交给调用方。
- **回调先于关闭完成**：排空后入队的主线程事件由容器统一冲刷，订阅方不会在服务关闭之后才收到"已保存"。
- **复活**：处理器实例带 `Disposed` 进新世界重新装配时，关闭协调器随之轮换，异步入口恢复可用。

## 配置（SaveServiceSettings）

| 字段 | 说明 |
|---|---|
| `m_SaveServiceHandler` | 存储管线处理器（PlainSaveBackend / AESEncryptedSaveBackend；存储后端/压缩提供方/迁移回写与密钥提供方均内嵌在处理器上配置——见下表） |
| `m_DefaultSerializer` | 默认序列化后端（未声明 `[SaveData]` 的块）：ProviderDropdown 引用直选，资产直接持有 `ISaveSerializer` 实现实例，不存类型名、不按名解析；容器逐块记录其 2 字节 `BackendId`；引用为 null 时取用即抛 `GameException` 并指出该字段，不静默回退；其 ID 尚未注册时由设置自行登记该实例，已被别的实现占用则记 Warning、以在册实现为准 |
| `m_SaveFileExtension` | 存档文件扩展名（默认 `.sav`） |
| `m_AssetCatalog` | 资产引用目录（SaveAssetCatalog SO）：无代码保存的资产引用字段经目录双向解析定位串；空 = 资产引用字段捕获恒写 Null |
| `m_PrefabRegistry` | 预制体注册表（SavePrefabRegistry SO）：可持久化动态实体登记（稳定键 → AssetService 定位串）；空 = `InstantiatePersistent` 不可用、实体生成记录恢复按未登记键跳过 |
| `m_CaptureScreenshotOnSave` | 保存时截图（默认关）：`SaveBlockAsync`/`SaveComponentsAsync` 成功后自动捕获截图并镜像 sidecar 与元数据（仅运行态主线程生效） |
| `m_ScreenshotMaxDimension` | 截图缩略图最长边（像素，保纵横比不放大，默认 256） |

### 处理器内嵌配置（SaveBackend）

存储管线相关配置内聚于处理器实例（随处理器类型一并替换）：

| 字段 | 说明 |
|---|---|
| `m_StorageBackend` | 存储后端（IO 下沉目标，默认 FileSaveStorageBackend；置空回退文件后端；云存档选 `CloudSaveStorageBackend`——组合远端 KV 插拔件（框架内置 `RestCloudSaveKvStore` 自定义 REST / UGS 那份由 `unity-cloud-save` 插件提供）+ 冲突策略 + 自定义裁决器） |
| `m_CompressionProvider` | 压缩提供方（空 = 不压缩；内置 GZipCompressionStrategy） |
| `m_MigrationWriteBack` | 迁移回写（默认开）：加载触发迁移成功后惰性回写存档；关闭则迁移仅作用于当次加载的内存数据 |
| `m_KeyProvider`（AES 处理器） | 密钥提供方（空 = 回退 `StaticKeyDerivationStrategy.Default` 占位默认；可选 StaticKeyDerivationStrategy / PassphraseKeyDerivationStrategy / HKDFPerUserKeyDerivationStrategy） |

### 配置自检（密钥与默认后端）

三个内置密钥提供方出厂都带着占位材料（`CHANGE_ME_BEFORE_SHIPPING` / `CHANGE_ME_SALT`），随包发布等于不加密。判据只有一条：`KeyDerivationStrategy.UsesPlaceholderCredentials` 看**生效值**（运行期覆盖优先于序列化配置）是否为占位或空——`StaticKeyDerivationStrategy` 查口令与盐、`HKDFPerUserKeyDerivationStrategy` 查主密钥、`PassphraseKeyDerivationStrategy` 查盐文（口令是运行期注入的，出厂即空不算占位）。Inspector 在处理器上把它标成错误提示；构建期由 `SaveSettingsBuildValidator` 走**同一份判据**（`SaveServiceSettings.UsesPlaceholderSaveKey`）再报一次：发布构建直接拦停，开发构建只告警；环境变量 `MOIRAI_SAVE_SETTINGS_STRICT` 是显式覆写通道（`1` 强制开严、`0` 强制关严）。

运行期刻意**不拦**：已有存档可能正是用占位密钥写下的，把它升级成打不开的存档比配置没改更糟。

默认序列化后端的引用为 null 时运行期**直接报错**：`SaveServiceSettings.DefaultSerializer` 抛 `GameException` 并指出字段——静默回退 JSON 会让那份档从此不是操作者以为的格式。构建期 `SaveSettingsBuildValidator` 走 `SaveServiceSettings.DefaultBackendResolves`（引用非 null 且 ID 在册）再报一次。

`[SaveData]` 声明的后端另有一道出包前自检 `SaveDataBackendBuildValidator`：声明的后端未在册（写得出读不回）、或二进制后端（MessagePack / MemoryPack / Protobuf）缺类型级标注时告警，发布构建阻断，严格开关同上。它只判静态形状——序列化库的源生成器有没有给类型产出格式化器，编辑器期无从统一判定，留给 L3 玩家端往返验收。

## 序列化身份守卫

被 `[SerializeReference]` 持有的后端（服务处理器、默认序列化器，以及处理器内嵌持有的存储后端 / 压缩提供方 / 密钥提供方 / 资源加密器等）以**类型全名**作为资产里的持久化身份；类型名对不上时 Unity 不报错，只把引用读成 null。守卫均挂在 `SerializationBaselineBuildValidator` 上，发布构建阻断、开发构建告警，`MOIRAI_SERIALIZATION_STRICT` 覆写：

| 判据 | 说明 |
|---|---|
| 基线类型消失 | `Assets/Settings/Framework/Editor/serialization-manifest.baseline.json`（随宿主工程入库）里的类型找不到，且没有 `[MovedFrom]` 自述该旧名；新增类型直接通过 |
| 迁移器稳定 ID 消失 | 基线里登记过的 `ISaveMigrator` ID（声明值或 `{From}>{To}#{Priority}` 兜底）在当前程序集中找不到——旧档的迁移历史无法再对账 |
| `[SaveData]` 块键删除 | 基线里的块键不再有声明类型：旧档里成了孤儿块。告警级，不阻断（可能是刻意的数据清理） |
| 设置资产必填后端引用为 null | 设置上的引用字段一律必填；后端内部的引用以代码初值非 null 为必填（压缩提供方这类可选件初值即 null，不计） |
| AOT 覆盖 | 基线候选类型所在程序集须被有效 link.xml 覆盖，`.backup` / `.bak` 等非生效文件不计；仅编辑器编译的程序集不进包，不在其列 |

- 基线清单是四源合一的 v3 格式：`[SerializeReference]` 可达类型、存档序列化后端、`[SaveData]` 块声明、迁移器稳定 ID。
- 改名、挪命名空间、挪程序集须在新类型上标 `[MovedFrom]`。
- 改动被持有的类型、后端、`[SaveData]` 块或迁移器后重建基线并随同一提交入库：菜单 `Moirai/Serialization/Regenerate Serialization Baseline`（等价于 `SerializationManifestScanner` 四源采集 → `BuildManifest` → `SaveManifest`，路径取 `SerializationManifestScanner.BASELINE_PATH`，随宿主工程入库）。
- 出包前对账另带一步自动重建：对账无任何阻断级问题、且基线与当前声明面的差异**仅为新增**时，`SerializationBaselineBuildValidator` 直接把基线重建到当前声明面并告警提示随本次变更提交；存在未受保护删除或迁移器 ID 缩小时绝不自动重建（重建会把删除洗进新基线，守卫失效），照常阻断。
- 热更 DLL 构建前另有一道 `SerializationCompatibilityGate`（挂在 `BuildDLLCommand.BuildAndCopyDlls` 开头）：跑同一套对账，再加 `SaveBackendAotGate`——位于热更程序集内的序列化器实现一律阻断。存档读写在 AOT 侧管线进行，热更程序集里的实现要到热更域加载后才存在，救不了 AOT 侧读档；要么把实现移进 AOT 程序集，要么在 AOT 侧显式 `Register(backendId, factory)`。

存档后端的持久化身份另有两条，都不含类型名：容器逐块记录的 2 字节 `BackendId`（一经发行不得重排）与 `[RegisterSerializer]` 声明（见《依赖》一节）。

## 依赖

三支二进制序列化后端与 UGS 云端后端都不在框架里，各由 `plugin` 分支的同名插件发行（程序集 `Moirai.Plugin.MemoryPack` / `.MessagePack` / `.Protobuf` / `.UnityCloudSave`）。表里列的是各插件的安装前置——先备齐依赖与宏，再装插件，最后才可能在 `SaveServiceSettings` 的下拉里选到它。

| 前置 | 版本 | 对应插件 | 说明 |
|---|---|---|---|
| MessagePack | 3.1.8 | `messagepack` | NuGetForUnity 引入；运行时 DLL 自动引用，分析器 DLL 需 `RoslynAnalyzer` 标签；宏 `MESSAGEPACK_INSTALLED` 是手写档（工程侧自己定义，插件 asmdef 不走 versionDefines） |
| protobuf-net | 3.3.8 | `protobuf` | 同上（`protobuf-net.dll` 与 `protobuf-net.Core.dll` 两支都要）；宏 `PROTOBUF_INSTALLED` 手写档 |
| MemoryPack | 1.21.4 | `memorypack` | 同上（`MemoryPack.Core`）；宏 `MEMORYPACK_INSTALLED` 手写档 |
| com.unity.services.cloudsave | 以工程 UPM 面板实际能装到的为准 | `unity-cloud-save` | 装好后由插件 asmdef 的 versionDefines 自动定义 `UNITY_CLOUD_SAVE_INSTALLED`；插件清单没把它写成 `upmDependencies`，需自行安装 |

缺 DLL 时对应后端在 `SaveSerializerRegistry.GetRequired` fail-fast——`[SaveData(Backend = …)]` 显式声明后端仍走这条路，依赖存在与否由代码侧负责；`SaveServiceSettings` 的默认后端下拉只列已编译入包的序列化器，配不出未接入的后端。

注册表**不硬编码任何后端**：框架内置的 `JsonSaveSerializer`、`plugin` 分支插件带来的 MessagePack / MemoryPack / protobuf-net 三支序列化器，与项目自己的实现，一律靠类上的 `[RegisterSerializer]` 标注，在模块初始化期登记成 ID→工厂，真正被查询到才构造那一个（实现均无状态），因此装了依赖但没用的后端不常驻对象；插件不在场或依赖未接入时类型本身不存在，登记也就不存在，查询照旧 fail-fast。线格式 ID 由框架保留并固定：Json=0、MessagePack=1、MemoryPack=2、protobuf-net=3、组件捕获格式=254——不装插件这些槽位也不许别处占用，存量存档因此照旧可读。

项目自定义后端有两条接法：

- **声明式（内置与项目同形的唯一入口）**：实现类标 `[RegisterSerializer]`，SaveServiceCodegen 生成器把 `SaveSerializerRegistry.Register(<编号>, static () => new Xxx())` 写进各自程序集的模块初始化器，引导代码为零。特性**不带编号**——唯一真源是实现自述的 `BackendId`，且须是编译期常量表达式（`=> 1000`；框架内部也可写 `=> SaveBackendIds.XXX`，但 `SaveBackendIds` 是 internal，工程侧只能写数字）；生成器据此静态判重，形状非法（未实现接口/抽象/泛型/无可访问无参构造）、编号非常量、编号落在框架保留区 0-255、同编译单元内撞号分别报 **MA3009/310/311/312** 且一律 Error——注册跑在模块初始化期，放过去就是程序集加载即抛。跨程序集撞号生成器看不见，运行期由注册表记一次 Fatal 并保留先到那份——这条路径刻意不抛：注册跑在模块初始化期，在那里抛出实测会让 Unity 在源生成扫描阶段原生崩溃。
- **代码式**（测试注入、运行期换实现时用）：`SaveSerializerRegistry.Register<MyBackend>()`、`Register(new MyBackend())`，或同样延迟到首次查询才构造的 `Register(1000, () => new MyBackend())`。

换掉某个已占用的后端要先 `Unregister(id)` 再 `Register(...)`——`Unregister` 会连 ID→工厂记录一并摘除，所以注销不会被下一次查询悄悄"复活"；被摘掉的内置实现要显式重新登记（如 `Register(new JsonSaveSerializer())`）才回得来。

后端下线用**废弃**而不是注销：`SaveSerializerRegistry.MarkDeprecated(id)` 保留序列化器与读取工厂（历史块仍可读），写路径（块写入、`SaveBlockBatch.Add`）随即 fail-fast 抛 `GameException`；`Unregister` 连读取一并失效，只适用于确认无历史块引用的动态后端。框架内置的四个线格式（Json / MessagePack / MemoryPack / Protobuf）与组件捕获格式（KEY_VALUE）不可废弃；`Unregister` 会连废弃标记一并清除，先注销再登记即恢复可写。换后端时旧后端的实现须留在包内（按废弃保留读取），不提供由其他后端代读其块载荷的通道。

## 测试

目录：`Tests/EditorMode/Service/Save/`；写入进行中关闭的时序用例依赖真实 PlayerLoop，在 `Tests/PlayMode/Service/Save/`。

| 测试类 | 覆盖点 |
|---|---|
| `SaveFileContainerTests` | 容器往返、坏块跳过、结构性前缀保留、非当前版本拒载 |
| `SaveContainerTests` | 头 CRC 重算放行的部分恢复、整档拒绝、坏块列报、写回收留 |
| `SaveEventTests` | 事件触发时机/次数/参数、失败阶段分型、后台派发主线程化、进度批次 |
| `SaveBackendTests` | 原子写、孤儿清扫、损坏分型、参数校验、便捷映射与降级、RawBlocks 往返 |
| `FileSaveStorageBackendTests` | 原子写、幂等删除（连带清中转日志）、精确枚举、备份恢复、回退替换与中断恢复、能力自描述 |
| `SaveCompressionTests` | GZip 往返、压+加组合、未压缩档兼容读、头部分型、注册表 |
| `KeyDerivationStrategyTests` | 静态派生、口令注入、HKDF 按用户隔离 |
| `AESEncryptedSaveBackendTests` | 加密全链路 |
| `SaveEncryptorTests` | AES/HMAC 机件 |
| `SaveMigrationAndBackendTests` | 四后端往返、块级版本迁移级联 |
| `SaveMigrationBusTests` | 版本链、改名改型、整块变换、回写开关、审计、写入自愈、显式迁移 |
| `SaveCapturerTests` / `SaveCapturerMatrixTests` | 组件捕获器：字段增删、集合/嵌套/场景引用/资产引用矩阵 |
| `SaveSerializerRegistryTests` | 注册校验、重复 fail-fast、保留标识、泛型注册、注销不复活与热替换、内置按需实例化复用同一实例 |
| `SaveSerializerSelfRegistrationTests` | `[RegisterSerializer]` 实现经生成器自注册（夹具内无 Register 调用）、不顶掉内置标识 |
| `SaveKeyValueElementTests` | KVT 元素级：序列/映射/嵌套、null、类型不符、缓冲区边界 |
| `SaveObjectIdentityTests` | 注册/注销、空 ID、重复 ID 首到先得、销毁失效、Resolve |
| `SaveAssetCatalogTests` | 资产目录双向查找、类型不符、重复首到先得、缓存失效、InvalidateLookup 程序化契约 |
| `SaveKvDifferTests` | 模板差分：标量/嵌套/集合/新增/类型漂移/体积收缩/坏档 |
| `SaveEntityTableTests` | 实体表往返、空表、可空字段、未知记录容错 |
| `SaveEntityPersistenceTests` | 动态实体闭环、差分、销毁标记、父子接线、SaveEntityRestoredEvent |
| `SaveEntityIncrementalTests` | 实体增量保存闭环：零变化跳过、仅脏块写回、销毁清陈旧、外部改写/恢复后走全量 |
| `RestCloudSaveKvStoreTests` | REST 后端：读写往返（修订号/时间戳）、存在探测、幂等删除、前缀枚举、认证头优先级、远端失败/超时归一、ETag 回退 |
| `SaveBuiltInCapturerTests` | Transform / Rigidbody / ParticleSystem 内置捕获器 |
| `SaveScreenshotTests` | sidecar、缩略图、PNG 编码、元数据镜像、级联删除、非运行态降级 |
| `SaveCloudStorageBackendTests` | 写双发、读策略矩阵、单侧对齐、离线降级、backfill 重放 |
| `SaveBlockComposerTests` | 块组合器 |
| `SaveHardeningTests` | 加固路径回归 |
| `SaveServiceSettingsDefaultSerializerTests` | 默认序列化器引用直选：返回资产持有的同一实例、引用为 null 取用即抛并提示字段、自定义类型成为 ID 属主 |
| `SaveDataBackendBuildValidatorTests` | `[SaveData]` 后端判据：未在册、缺类型标注、无标注要求的后端只查在册 |
| `SaveCorpusRegressionTests` / `SaveCorpusGeneratorTests` | 回归语料只读加载（样本说明见 `Tests/Fixtures~/Save/README.md`）；重建器 `[Explicit]`，只在有意识换代语料时手动执行 |
| `SaveHandlerAsyncShutdownTests` | 关闭后全部异步入口同步拒绝、排空等待带预算、超时记 Fatal、复活后恢复可用 |
| `SaveInFlightShutdownTests`（PlayMode） | 写入进行中关闭世界：排空后存档完整、未过提交点的写入被取消且原档完好、预算耗尽不留半档、无临时文件残留、回调先于关闭完成 |
| `SaveMigrationHistoryTests` / `SaveMigrationContextBinaryTests` | 迁移历史格式编解码、二进制块上的字段级操作判迁移失败 |
| `SaveSerializerRegistryDeprecationTests` | 后端废弃：历史块可读、写入 fail-fast、内置线格式不可废弃、注销连废弃标记清除 |
| `SerializationManifestTests` / `SerializationCompatibilityGateTests` | 清单 v3 四源往返与排序、迁移器 ID 对账、热更程序集内的序列化器拦截 |

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [Asset](Asset.md) · [Kernel](Kernel.md)
