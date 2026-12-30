# Resource 资源服务

> 基于 YooAsset 封装的资源管理系统，采用 generation 校验的 Lease/Binding 架构，具备零 GC 分页槽位数组、时间轮过期回收、引用计数、多包加载、取消控制与加密解密能力。

Resource 服务（`AssetService`）对 [YooAsset](https://github.com/tuyoogame/YooAsset) 做了面向业务的封装。模块已全面重构为 **Lease/Binding 架构**：资源通过 generation 校验的槽位句柄（`AssetLeaseHandle`）和类型化租约（`AssetLease<T>`）管理，UI/渲染组件可通过 `AssetOwner` + `IAssetBindingRegistry` 进行声明式绑定。通过 `AssetService` 静态外观访问。

内部引擎使用**分页槽位数组**（`AssetSlot[][]`、`LeaseSlot[][]`、`BindingSlot[][]`、`OwnerSlot[][]`）配合 generation 校验、**自研零 GC 哈希映射**（`AssetUlongIntMap`，Murmur 终结器混合；`AssetIndexMap<TKey,TValue>`）、以及**时间轮**过期系统（idle 桶 + keep-alive 桶，每帧 O(1) 处理）。加载去重通过池化的 `LoadingOperationState` 对象实现。帧驱动编排（配置注入、时间轮推进、销毁态槽位回收、卸载调度、GC 节流、低内存响应）由 `AssetService.OnInit` / `Tick` 随服务生命周期自动接线，编辑器下的播放模式可通过 EditorPrefs 切换。

## 核心特性

- **Lease API（推荐）：** `AssetLeaseHandle` / `AssetLease<T>` 提供安全的、作用域化的资源引用。`AssetLease<T>` 实现 `IDisposable`，支持 `using` 语句自动释放。
- **Binding API（推荐）：** `AssetOwner` MonoBehaviour + `IAssetBindingRegistry` 提供声明式资源-组件绑定（Sprite、Material、PrefabSource、SubSprite），`OnDestroy` 时自动释放所有绑定。
- **扩展方法：** `Image.SetSprite(location)`、`SpriteRenderer.SetSprite(location)`、`Image.SetSubSprite(location, spriteName)`、`Image/SpriteRenderer/MeshRenderer.SetMaterial(location)`、`MeshRenderer.SetSharedMaterial(location)` —— 全部通过绑定系统自动管理生命周期。
- **异步绑定安全：** 版本校验的绑定请求防止过期异步结果覆盖较新的绑定。
- 四种播放模式：`EditorSimulateMode`（编辑器模拟）、`OfflinePlayMode`（单机）、`HostPlayMode`（联机热更）、`WebPlayMode`（WebGL，支持微信小游戏文件系统）。玩家构建里若资产仍配成 `EditorSimulate`，`AssetServiceSettings.PlayMode` **只在读取结果上**归一为 `OfflinePlay`（并在首次读取打一条 Error），不回写那份共享设置实例——配置原值留在资产里，Inspector 与工具都还能看见它错在哪。
- **时间轮过期：** 空闲资源（引用计数 = 0）在 `IdleAssetExpireTime` 秒后被释放；`IdleAssetCapacity` 超容时按每帧限量淘汰最长空闲者。Keep-alive 租约可临时延长生命周期。`ProcessAssetMaintenance` 每帧以 O(1) 复杂度处理两座轮盘，并轮转回收销毁态所有者/绑定槽位。
- **加载去重：** 同地址并发加载共享同一个 `LoadingOperationState`（池化 `MemoryObject`），支持等待者计数与取消。
- 资源加密：`AssetEncryptionStrategy` 的 `FileOffsetEncryptionStrategy`（32 字节偏移）与 `FileStreamEncryptionStrategy`（XOR 流加密），附带 Web 端解密实现
- 热更下载：请求远端清单版本、更新 Manifest、创建下载器、清理缓存文件一应俱全

## 核心类型

命名空间：`Moirai.Atropos.Asset`

### 租约 / 标识类型

| 结构体/接口 | 说明 |
|---------|------|
| `AssetReference` | 可序列化资源弱引用基类（对齐 Addressables 的 `AssetReferenceT` 与 YooAsset 官方 `AssetReference` 扩展）：序列化面只有 `m_GUID` 与 `m_PackageName` 两个字符串，资源本体不进序列化快照；`TryGetLocation` 按 GUID 解析定位地址，`RuntimeKeyIsValid` 检查引用键。检视器经 GUID 引用资源，运行时按需异步加载，不产生强引用 |
| `AssetReference<T>` | 类型化弱引用：`LoadAssetAsync(ct)` 自持租约加载（已加载幂等回放、在途并发并入同一次加载、失败/取消回 `null` 可重试）、`ReleaseAsset()` 释放（未加载时空操作）、`Asset`/`IsLoaded` 读缓存；编辑器另有 `EditorAsset` 经 `AssetService` 按 GUID 直读预览 |
| `SpriteReference` | 精灵引用门面：数据为 `AssetReference<Sprite>` 弱引用 + 打包方式判别（`ESpritePackageType`：Common 常规散图/合图、Config 经 `GameApp.ConfigTable.LoadSpriteByID` 取 SpriteAtlas 图集精灵）+ 子图名/配置表 ID 各占一字段。`SetSprite(Image/SpriteRenderer)` 异步取像并赋给目标：普通与配置表精灵走保活窗口，合图子精灵按名经绑定服务挂目标元素；`DataSave/DataLoad` 自带版本号；编辑器面 `LoadEditorSubSprite` 按名直取子精灵 |
| `AssetLeaseHandle` | generation 校验的槽位句柄（`readonly struct`），用于安全引用资源记录。字段：`Index`、`Generation`。静态 `Invalid` 表示无效句柄。`IsValid` 检查有效性。 |
| `AssetLease<T>` | 类型化租约（`struct`，实现 `IDisposable`），持有资源对象并在 `Dispose` 时自动释放。支持 `using` 语句。字段：`Asset`、`Handle`、`IsValid`。 |
| `AssetKey` | `readonly struct`，描述资源位置、包名、类型和种类。工厂方法 `AssetKey.Asset<T>(location, packageName)` 创建类型化键。`HasResolvedIds` 检查内部 ID 解析状态。 |
| `EAssetKind` | 枚举：`Unknown / Asset / Sprite / Material / Prefab / SubAssets` |
| `EAssetState` | 枚举：`Released / Loading / Active / KeepAlive / Idle` |
| `AssetInfo` | 诊断快照结构体：LoadKeyId、Package、Location、TypeName、Kind、State、DirectRefCount、BindingRefCount、KeepAliveRefCount、RefCountTotal、IdleExpireIn 等 |
| `AssetBindingInfo` | 绑定诊断快照结构体：Active、BindingIndex、OwnerId、TargetComponentId、Lease、Version、SlotType、HasAppliedAsset 等 |
| `AssetOwnerInfo` | 所有者诊断快照结构体：Active、OwnerIndex、OwnerId、GameObjectId、Generation、BindingCount |

### 服务接口与组件

| 类/接口 | 说明 |
|---------|------|
| `AssetService` | 静态外观（`[ProviderHandlerHost]`），定义加载、租约、绑定、卸载、包操作全部 API；全部静态方法/属性经 `Handler` 属性转发（fail-fast：未就绪时按需初始化，工厂缺失时抛异常，不静默降级）。配置注入在 `OnInit` 接线，每帧驱动（时间轮推进 / 卸载调度 / GC 节流 / 销毁态回收）在 `Tick` 推进 |
| `YooAssetBackend` | 默认后端，`partial` 按职责拆分：主文件（基础属性、卸载调度、资产信息查询、预制体实例化）/ Records（三个原生句柄算子）/ Leases（接缝上 Lease 取还的转发）/ Loading（向 YooAsset 要句柄、挂载与失败文案）/ Initialization（包与清单初始化）/ Scene（场景句柄）/ Attributes（检视器标注）。**记账不在此**，见下面三件内核类型 |
| `AssetBackendBase` | 记录内核宿主基类（`public abstract`，框架内 YooAsset 后端与插件派生后端的共同父类）：内核懒建、容量与预热、绑定服务、租约与每帧维护转发、回收模板（bundle 级卸载走 `UnloadUnusedBundles` 钩子由后端覆写）；后端只补三个原生句柄算子。内核能力经这层的一组 `protected internal` 派生接缝取用，签名里不出现内核类型 |
| `AssetRecordStore` | 资源记录内核（`internal sealed partial`，在 `Runtime/Services/Resource/Internal/`，按 `.cs` + `.Records`/`.Leases`/`.Loading`/`.Expiry` 分段 partial 拆文件），由 `AssetBackendBase` 持有：带 generation 校验的资产槽与租约槽、两条 packed key 索引表、在途加载去重、两座过期时间轮与容量淘汰。它看向后端只有 `IAssetRecordHost`：三个原生句柄算子加三个配置读数 |
| `AssetKeyCodec` | packed key 的位域编解码与 `assetKind` / `assetType` 互推（纯静态、零状态） |
| `AssetNameRegistry<TValue>` | 单条名称轴的登记、引用计数与 ID 回收；package / location / type 三轴各持一份 |
| `AssetBindingRegistry` | 绑定服务实现（`internal sealed`），`partial` 按职责拆分：主文件（所有者注册、释放、槽位快照）/ Bindings（绑定注册与组件应用）/ Async（异步绑定安全的预约与代次判定）/ Maintenance（关停、重置与销毁态回收）/ Slots（分页槽位借还） |
| `AssetBackend` | 记录宿主链的家族基座（`AssetBackend → AssetBackendBase`，非后端契约）：承载与 `IAssetService` 契约无关的宿主级共享实现；框架内置实现 `YooAssetBackend`（`: ServiceBase, IAssetService`），实验性的 Addressables 后端由 `plugin` 分支的 `addressables` 插件提供 |
| `IAssetBindingRegistry` | 声明式资源-组件绑定服务接口，经 `GameApp.Asset.Bindings` 访问 |
| `AssetOwner` | MonoBehaviour 组件（`[DisallowMultipleComponent]`），`OnDestroy` 时自动释放所有绑定。提供 `ReleaseBindings()`、`EnsureFor(target, bindingService)`。单个所有者抛出只记账不截断其余绑定，末尾汇总重抛。 |
| `AssetBindingExtension` | 静态扩展类：`Image/SpriteRenderer.SetSprite`、`Image/SpriteRenderer.SetSubSprite`、`Image/SpriteRenderer/MeshRenderer.SetMaterial`、`MeshRenderer.SetSharedMaterial` |
| `AssetBindingTypes` | 绑定相关枚举与接口：`EAssetBindStatus`、`EAssetBindingOption`、`EAssetBindingSlotType` |
| `EAssetHasResult` | 资源存在性检查结果（三值语义）：`NotExist`（不存在）/ `AssetOnline`（存在但需从远端下载）/ `AssetOnDisk`（存在且已在磁盘） |
| `AssetEncryptionStrategy` | 加密配置的抽象基类（`[SerializeReference]` 挂在 `YooAssetBackend` 上）：`CreateEncryptor()` 供打包侧、`CreateDecryptor()` 供运行侧；内置 `FileOffset*` 与 `FileStream*` 两套实现，打包侧与运行侧必须选同一套 |
| `FileStreamEncryptor` / `FileOffsetEncryptor` | 打包侧加密服务（实现 YooAsset `IEncryptionServices`） |
| `FileStreamDecryptor` / `FileOffsetDecryptor` 及 Web 变体 | 运行时解密服务（实现 `IDecryptionServices` / `IWebDecryptionServices`） |
| `RemoteService` | 远端资源地址查询服务（internal），拼接主/备 URL |
| `AssetUlongIntMap` | 自研开放寻址 `ulong→int` 哈希映射，Murmur3 终结器混合键值，SoA 布局，热路径零 GC（internal） |
| `AssetIndexMap<TKey,TValue>` | 泛型开放寻址哈希映射，struct 键/值，热路径零 GC（internal） |
| `LoadingOperationState` | 池化 `MemoryObject`，用于异步加载去重：跟踪 AssetHandle/SubAssetsHandle、等待者计数、完成状态（internal） |

## 快速上手

### 取用族 TryLoadAsset（不想管租约时用）

只想要对象、不接管所有权时用这一族：编辑器非播放态经内部 `AssetService` 直读 `AssetDatabase`（地址经编辑器地址索引换算 GUID，完整资产路径直通）；运行期走租约，内部取租约 → 读出对象 → 即刻归还，归还时按 `IdleAssetExpireTime`（默认 60 秒）保活。Play 中服务未初始化时返回 `false` / `null`，与真机一致；调用方不必再写 `#if UNITY_EDITOR` 分支。 <br />
运行时与编辑器预览统一经 `GameApp.Asset`（契约实例的取用族扩展方法 `AssetServiceExtensions`）：编辑器非播放态没有服务世界时访问器返回只读直读兜底实例，取用族自动分流到 `AssetDatabase`，调用方无需判断播放态或写 `#if UNITY_EDITOR`。两种状态下返回的都是保活窗口内的借用引用，跨帧/长期持有请改用 `LoadLease`。

```csharp
if (GameApp.Asset.TryLoadAsset("Assets/AssetRaw/UI/icon.png", out Sprite icon))
{
    // 在保活窗口内使用；要长期显示就每帧回本入口取，别把 icon 存起来跨过窗口
}

Texture2D tex = await GameApp.Asset.TryLoadAssetAsync<Texture2D>("Assets/AssetRaw/UI/atlas.png", ct);
// 异步形以 null 表失败：异步方法不能带 out 参数
```

编辑器预览与工具面统一使用预览安全入口（调用方不判断播放/初始化状态）：`TryLoadAssetByGuid<T>` / `TryLoadAssetByGuid(guid, assetType, ...)`、`TryLoadAssetByName<T>` / `TryLoadAssetByNameAsync<T>`、`TryGetAssetPathFromGuid`。编辑态按 GUID/路径直读；播放态经 GUID 解析 location 后走运行时加载与子资产管线。

模板与编辑器工具在无 `ServiceWorld` 时同样调用 `GameApp.Asset.TryLoadAsset*` / `TryLoadAssetByNameAsync`：编辑器非播放态直读 `AssetDatabase`，运行期自动走当前 `IAssetService`；取用族在未就绪时返回 `false`/`null`，而租约、绑定、卸载等非预览成员仍 fail-fast。实例字段 `IAssetService.PlayMode` 由后端显式实现（`AssetBackend` 映射设置资产），`IsInitialized` 默认只依赖 `IAssetServiceBackend.IsInitialized`。

需要自己掌握引用计数生命周期时，改用下面的 Lease API。

### 弱引用 AssetReference（Inspector 经 GUID 引资源）

可序列化弱引用：对齐 Addressables 的 `AssetReferenceT` 与 YooAsset 官方 `AssetReference` 扩展，序列化面只有 `m_GUID` 与 `m_PackageName` 两个字符串，不产生序列化强引用。运行时经后端清单按 GUID 解析定位地址后按需异步加载（YooAsset 收集器须勾选 **IncludeAssetGUID** 并重新生成清单）；编辑器非播放态加载与定位统一经 `AssetService` 直读（`TryLoadAssetByGuid` 不要求资产已收录，`TryGetLocation` 经收集器地址索引）。

```csharp
[SerializeField] private AssetReference<AudioClip> m_Bgm;

// 只解析定位地址，交给按 location 加载的 API
if (m_Bgm.TryGetLocation(out string location)) GameApp.Audio.Play(location, options);

// 自持租约加载（Addressables 语义）：已加载幂等回放，在途并发并入同一次加载
AudioClip clip = await m_Bgm.LoadAssetAsync(this.GetCancellationTokenOnDestroy());
m_Bgm.ReleaseAsset(); // OnDestroy 等生命周期点释放；未加载时为空操作
```

检视器由 `AssetReferenceDrawer` 绘制：包名行走下拉，选项经编辑器桥 `AssetPackageBridge.GetPackageNames()`（无参——它自己从 `AssetServiceSettings` 取当前后端，仅编辑器可用，不落 Runtime 接缝；YooAsset 读收集器设置，首项为默认资源包，当前值不在清单中时置顶），无清单退回自由文本，留空使用默认资源包。「这一后端要不要接管包名行」由被判定方自报：`AssetBackend.ConsumesPackageNames`（`protected internal virtual`，Editor 侧以友元身份读取），住插件装配的后端自己声明，编辑器装配既不引用插件装配也不用 `is` 具体后端类型判定。Addressables 后端只有一张隐式目录、自报不消费包名，因此不绘制包名行。对象字段选中即写回 GUID，并显示路径与打包归属提示。解析接缝 `AssetBackend.TryGetLocationByGuid` 为 abstract，由各后端显式实现：YooAsset 走清单 GUID 映射，Addressables 插件那份走目录 GUID key（定位地址即 GUID 本身）。

### SpriteReference 精灵引用门面（直接引用 / 配置表 ID 双模式）

序列化面为 `AssetReference<Sprite>` 弱引用加一个打包方式判别字段：`Common` 覆盖常规散图与合图（合图子图名由引用行拖入实捕获，留空取整资产精灵），`Config` 经配置表 ID 取 SpriteAtlas 图集精灵。取像统一走 `SetSprite(Image/SpriteRenderer)`：普通与配置表精灵为保活窗口口径，合图子精灵按名经绑定服务挂目标元素（租约随元素生命周期）。

```csharp
[SerializeField] private SpriteReference m_Icon;

// 取像并赋给目标；内部按打包方式与子图名自动分流（散图/配置表/合图子图）
m_Icon.SetSprite(targetImage, cancellationToken: this.GetCancellationTokenOnDestroy());
```

检视面为属性驱动：引用行显示按 GUID + 子图名解析到的精灵（拖入即写回 GUID 并按导入器模式捕子图名——Multiple 记名、Single/Polygon 留空），包名行由 `[AssetPackageDropdown]` 接管，`Config` 模式以 `[ShowIf]` 显隐配置表 ID。`DataSave/DataLoad` 存档块自带版本号（版本 + 打包方式 + GUID/包名/子图名/配置表 ID）。

### Lease API（自持所有权时用）

Lease API 通过 `IDisposable` 提供显式所有权与自动释放：

```csharp
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using UnityEngine;

// 同步租约 + using 语句（作用域结束时自动释放）
using var lease = GameApp.Asset.LoadLease<Sprite>("Assets/AssetRaw/UI/icon.png");
Sprite icon = lease.Asset;

// 异步租约 + CancellationToken
var cts = new CancellationTokenSource();
using (var lease2 = await GameApp.Asset.LoadLeaseAsync<Texture2D>(
    "Assets/AssetRaw/UI/atlas.png", cts.Token))
{
    Texture2D tex = lease2.Asset;
    // ... 使用 tex
} // lease2.Dispose() 自动调用

// AcquireDirect 手动管理句柄生命周期
AssetKey key = AssetKey.Asset<GameObject>("Assets/AssetRaw/Prefabs/Hero.prefab");
AssetLeaseHandle handle = GameApp.Asset.AcquireDirect(key);
if (GameApp.Asset.TryGetLeaseAsset(handle, out Object asset))
{
    // ... 使用 asset
}
GameApp.Asset.Release(handle);

// 异步 AcquireDirect
AssetLeaseHandle handle2 = await GameApp.Asset.AcquireDirectAsync(key, cts.Token);
// ... 使用 handle2
GameApp.Asset.Release(handle2);
```

### Binding API（推荐）

通过扩展方法进行声明式绑定 —— 绑定随所属 `AssetOwner` 一起释放，没有任何手动归还步骤：

```csharp
// 为 Image 设置精灵（自动管理：释放旧绑定，绑定新资源）
image.SetSprite("Assets/AssetRaw/UI/icon.png", setNativeSize: true);

// 为 SpriteRenderer 设置精灵
spriteRenderer.SetSprite("Assets/AssetRaw/UI/icon.png");

// 设置图集内的子精灵
image.SetSubSprite("Assets/AssetRaw/UI/atlas.png", "btn_ok");

// 设置共享材质
meshRenderer.SetSharedMaterial("Assets/AssetRaw/Mat/skin.mat");

// 设置材质实例（创建运行时副本）
meshRenderer.SetMaterial("Assets/AssetRaw/Mat/skin.mat", needInstance: true);

// 异步材质绑定
meshRenderer.SetMaterial("Assets/AssetRaw/Mat/skin.mat", isAsync: true);
```

当首次对某组件调用 `SetSprite`/`SetMaterial` 扩展方法时，会自动在 GameObject 上添加 `AssetOwner`（如未存在）并注册到绑定服务。`OnDestroy` 时 `AssetOwner` 自动释放所有绑定。

两点收口值得注意：

- **销毁态兜底：** 场景卸载、退出播放等场合 `OnDestroy` 未必跑得到，此时所有者槽位连同其租约会一直占着。每帧维护入口按配额轮转查验槽位，把"组件已被引擎销毁（fake null）但槽位仍活跃"的所有者与目标已销毁的绑定强制回收。
- **关停与重置分界：** `Shutdown()` 是终态——排空后保持关闭位，之后的注册一律 `ServiceShutdown`（槽位页已整体释放，放行即写空表）；强制回收全部资源走 `Reset()`，排空同一套但完成后放行。两条路径都逐槽隔离异常，一项抛出不截断同轮其余项。

### 预制体实例化

```csharp
// 异步实例化：销毁实例即自动归还预制体源租约
GameObject hero = await GameApp.Asset.LoadGameObjectAsync(
    "Assets/AssetRaw/Prefabs/Hero.prefab", parent);

// 同步实例化
GameObject go = GameApp.Asset.LoadGameObject("Assets/AssetRaw/Prefabs/Item.prefab", parent);
```

> **说明：** `LoadGameObject` / `LoadGameObjectAsync` 返回的是**实例化副本** —— 它们内部经 `AcquirePrefabSourceLease` 取得预制体源租约，并在实例上挂载 `AssetOwner` 绑定该租约。`Destroy` 实例即自动归还源租约；调用方不持有预制体源，因此不要销毁源预制体对象本身。需要自行掌握资源生命周期时改用 Lease API：`LoadLease<T>` / `LoadLeaseAsync<T>` 以显式所有权承担引用，不存在手工配对释放的步骤。

## 架构

### 分页槽位数组与 Generation 校验

所有内部状态通过 struct 槽位的分页数组管理：

- `AssetSlot[][]` —— 资源记录（资产、句柄、引用计数、过期队列链接、状态）
- `LeaseSlot[][]` —— 租约记录（资产 ID、种类、状态、generation）
- `BindingSlot[][]` —— 绑定记录（所有者、目标、租约、版本、槽位类型）
- `OwnerSlot[][]` —— 所有者记录（GameObject ID、generation、绑定链）

每页 256 个槽位（8 位页索引）。槽位从空闲链表栈分配，通过单调递增的 `Generation` 计数器校验。`AssetLeaseHandle` 仅在槽位索引和 generation 同时匹配时有效，防止槽位回收后的 use-after-free。

### 64 位打包 AssetKey

资源标识打包为单个 `ulong` 键：包 ID（12 位）+ 位置 ID（32 位）+ 类型 ID（12 位）+ 资产种类（4 位）+ 句柄种类（4 位）。字符串与 `Type` 到 ID 的映射由三条名称轴各持一份 `AssetNameRegistry<TValue>` 完成（计引用、可回收 ID），位域排布与越界判定在 `AssetKeyCodec`。ID 超出该轴位宽时**抛 `GameException` 而非静默截断**——截断会让两条不同资源编出同一个键。

### 自研零 GC 数据结构

- `AssetUlongIntMap` —— 开放寻址 `ulong→int` 映射，使用 Murmur3 终结器混合键值，SoA（Structure of Arrays）布局（`_keys[]`、`_values[]`、`_states[]`），70% 负载因子，墓碑标记删除。热路径操作（TryGetValue/Set）零 GC 分配。
- `AssetIndexMap<TKey,TValue>` —— 泛型开放寻址映射，用于 struct 键/值，绑定服务使用它进行 `OwnerSlotKey → 绑定索引` 查找。

### 时间轮过期

两个环形桶数组（各 256 个桶）驱动每帧 O(1) 过期处理：

- **Idle 桶：** 当资产引用计数归零时，进入 idle 桶，计划在 `IdleAssetExpireTime` 秒后过期。
- **Keep-alive 桶：** 当租约以 `KeepAliveOnRelease` 选项释放时，资产的 keep-alive 引用计数递增，计划在 `IdleAssetExpireTime` 秒后过期。
- **容量上限：** 空闲记录数超过 `IdleAssetCapacity` 时，挑过期刻度最早（即最长空闲）的一条释放，不必等到期；一趟最多释放 8 条，没摘完就把淘汰请求留到下一帧。把上限调小同样只是发出请求，不当场淘汰——那等于把一次 O(n) 突发挂在一次属性赋值上。淘汰排在轮盘走查之后，避免走查途中同步摘除让已捕获的 next 指针失效、整桶被跳过。

`ProcessAssetMaintenance(unscaledTime, expireBudget, destroySweepBudget)` 由外观每帧调用：先回收销毁态槽位（走查内同步摘除会破坏轮盘游标，故它排在预算判定之前），再处理两个队列中已过期的资产，收尾按 `IdleAssetCapacity` 淘汰超容的空闲记录（每趟最多 8 条）。记账实现全在 `AssetRecordStore`，此入口只是后端接缝上的一层转发。

### 加载去重

同一资源的并发加载共享单个 `LoadingOperationState`（池化 `MemoryObject`）。首个调用者通过 `TryBeginLoading`（返回 `true`）发起加载，后续调用者获得 `false` 并通过 `WaitForLoadingAsync` 等待。加载完成/失败时，`CompleteLoading`/`FailLoading` 通知所有等待者并释放池化对象。

## Lease API 参考

### AssetLeaseHandle

```csharp
public readonly struct AssetLeaseHandle
{
    public static readonly AssetLeaseHandle Invalid;
    public readonly int Index;
    public readonly uint Generation;
    public bool IsValid => Index >= 0 && Generation != 0;
}
```

### AssetLease\<T\>

```csharp
public struct AssetLease<T> : IDisposable where T : UnityEngine.Object
{
    public T Asset { get; }
    public AssetLeaseHandle Handle { get; }
    public bool IsValid { get; }
    public void Dispose(); // 调用 GameApp.Asset.Release(Handle)
}
```

### AssetKey

```csharp
public readonly struct AssetKey
{
    public readonly string PackageName;
    public readonly string Location;
    public readonly Type AssetType;
    public readonly EAssetKind AssetKind;
    public bool HasResolvedIds { get; }

    public AssetKey(string location, string packageName = "", Type assetType = null,
        EAssetKind assetKind = EAssetKind.Unknown);

    // 工厂方法：创建类型化资源标识键
    public static AssetKey Asset<T>(string location, string packageName = "") where T : UnityEngine.Object;
}
```

### AssetService 租约方法

| 方法 | 说明 |
|--------|------|
| `AssetLeaseHandle AcquireDirect(AssetKey key)` | 同步获取直接租约。失败返回 `Invalid`。 |
| `UniTask<AssetLeaseHandle> AcquireDirectAsync(AssetKey key, CancellationToken)` | 异步获取直接租约。 |
| `void Release(AssetLeaseHandle handle)` | 释放租约（递减引用计数）。 |
| `AssetLease<T> LoadLease<T>(AssetKey key)` | 同步加载并返回类型化租约。 |
| `AssetLease<T> LoadLease<T>(string location, string packageName = "")` | 按地址同步加载并返回类型化租约。 |
| `UniTask<AssetLease<T>> LoadLeaseAsync<T>(AssetKey key, CancellationToken)` | 异步加载并返回类型化租约。 |
| `UniTask<AssetLease<T>> LoadLeaseAsync<T>(string location, CancellationToken, string packageName)` | 按地址异步加载并返回类型化租约。 |
| `bool TryLoadAsset<T>(string location, out T asset, string packageName = "")` | 取用族：编辑器非播放态经 `AssetService` 直读 `AssetDatabase`；运行期内部取租约、读出对象后即刻归还（归还时保活 `IdleAssetExpireTime` 秒），不向调用方交租约；Play 中未初始化返回 `false`。 |
| `UniTask<T> TryLoadAssetAsync<T>(string location, CancellationToken, string packageName)` | 上条的异步版。异步方法不能带 `out` 参数，以 `null` 表失败；Play 中未初始化返回 `null`。 |
| `bool TryLoadAssetByGuid<T>(string guid, out T asset, string packageName = "")` | 预览安全入口：编辑器非播放态按 GUID 直读；运行时经清单解析 location 后走取用族。另有按类型与按名子资产重载。 |
| `bool TryLoadAssetByName<T>(string location, string assetName, out T asset, string packageName = "")` / `UniTask<T> TryLoadAssetByNameAsync<T>(...)` | 按名取子资产（图集子精灵等）：编辑器 `LoadAllAssetsAtPath` 按名匹配并回退 `SpriteAtlas.GetSprite`，运行时图集走 `SpriteAtlas.GetSprite`。 |
| `bool TryGetLocationFromGuid(string guid, out string location, string packageName = "")` | 编辑器非播放态经收集器地址索引（可寻址包返回寻址地址，非可寻址包返回资产路径）；运行时经后端清单按 GUID 解析。 |
| `bool TryGetAssetPathFromGuid(string guid, out string assetPath)` | 编辑器非播放态按 GUID 返回资产路径；播放/运行时返回 `false`。 |
| `bool TryGetLeaseAsset(AssetLeaseHandle handle, out Object asset)` | 从租约句柄读取 Unity 资产对象。 |
| `IAssetBindingRegistry Bindings { get; }` | 访问绑定服务。 |

### 编辑器预览取资产（仅编辑器）

编辑器非播放态没有可用的后端运行时（服务世界没起来、包没初始化），预览因此不走租约：`GameApp.Asset` 返回只读直读兜底实例，由 `AssetServiceExtensions` 直读 `AssetDatabase`，取到的对象不建记录、不进引用计数，避免 Inspector 每次重绘白租一份。

- **单一判定**：`AssetService.IsEditorDirectReadAvailable`（`!Application.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode`）是编辑态直读的唯一判据；Play 中与真机走同一运行时路径，服务未初始化时 `TryLoadAsset*` 返回 `false` / `null`。
- **入口分工**：编辑器预览、编辑器工具、游戏侧工具与运行时业务统一调用 `GameApp.Asset.XX`；编辑态无 App 绑定时返回只读直读兜底（`IsInitialized == false`），服务世界关闭中与运行期未绑定仍 fail-fast 抛 `InvalidOperationException`。
- **编辑器地址索引**：`EditorAssetAddressIndex` 按包从 YooAsset 收集器配置延迟构建 location ↔ GUID 缓存：可寻址包按寻址规则产出地址，非可寻址包沿用资产路径（与运行时清单口径一致）；收集器设置变更、`projectChanged` 与撤销重做时失效。非播放态按 location 取资产时，完整资产路径（`Assets/` / `Packages/`）直通，否则走地址 → 索引 → GUID → 路径 → `AssetDatabase`。
- **预览安全入口**（`GameApp.Asset` 上的 `IAssetService` 扩展，调用方不判断播放/初始化状态、不写 `#if UNITY_EDITOR`）：`TryLoadAsset<T>` / `TryLoadAsset`（按类型）、`TryLoadAssetAsync<T>`、`TryLoadAssetByName<T>` / `TryLoadAssetByNameAsync<T>`；按 GUID 取路径与解析定位地址可经 `TryGetAssetPathFromGuid` / `TryGetLocationFromGuid`。
- **调用方收口**：`AssetReference`、`SpriteReference`（`LoadEditorSubSprite` 保留签名改为委托）、`LocalizerBase`、配置表图标入口及游戏侧编辑器工具统一委托 `GameApp.Asset`；编辑器预览失败时 `out` 参数归一为 `null`。

## Binding API 参考

### AssetOwner

```csharp
[DisallowMultipleComponent]
public sealed class AssetOwner : MonoBehaviour
{
    public int OwnerId { get; }
    public ulong GameObjectId { get; }
    public uint Generation { get; }
    public bool IsRegistered { get; }

    public EAssetBindStatus ReleaseBindings(); // 释放此所有者上的所有绑定

    // 确保目标组件的 GameObject 上存在 AssetOwner
    public static AssetOwner EnsureFor(Component target, IAssetBindingRegistry bindingService);

    public static void WarmupReleaseBuffer(int capacity);
}
```

### IAssetBindingRegistry

| 方法 | 说明 |
|--------|------|
| `EAssetBindStatus RegisterOwner(AssetOwner owner)` | 注册所有者。 |
| `EAssetBindStatus ReleaseOwner(AssetOwner owner)` | 释放所有者及其所有绑定。 |
| `EAssetBindStatus ReleaseOwner(int ownerId, uint generation)` | 按 ID + generation 释放。 |
| `void Warmup(int ownerCapacity, int bindingCapacity)` | 预分配绑定数据结构。 |
| `EAssetBindStatus BindSprite(AssetOwner, Image, AssetKey, options)` | 绑定精灵到 Image。 |
| `EAssetBindStatus BindSprite(AssetOwner, SpriteRenderer, AssetKey, options)` | 绑定精灵到 SpriteRenderer。 |
| `UniTask<EAssetBindStatus> BindSubSpriteAsync(AssetOwner, Image, AssetKey atlasKey, string spriteName, options, CancellationToken)` | 异步从图集绑定子精灵。 |
| `EAssetBindStatus BindImageMaterial(AssetOwner, Image, AssetKey, options)` | 绑定材质到 Image。 |
| `UniTask<EAssetBindStatus> BindImageMaterialAsync(AssetOwner, Image, AssetKey, options, CancellationToken)` | 异步绑定材质到 Image。 |
| `EAssetBindStatus BindSharedMaterial(AssetOwner, Renderer, AssetKey, options)` | 绑定共享材质到 Renderer。 |
| `UniTask<EAssetBindStatus> BindSharedMaterialAsync(AssetOwner, Renderer, AssetKey, options, CancellationToken)` | 异步绑定共享材质。 |
| `EAssetBindStatus BindMaterialInstance(AssetOwner, Renderer, AssetKey, options)` | 绑定材质实例（运行时副本）到 Renderer。 |
| `UniTask<EAssetBindStatus> BindMaterialInstanceAsync(AssetOwner, Renderer, AssetKey, options, CancellationToken)` | 异步绑定材质实例。 |
| `int GetOwnerInfos(AssetOwnerInfo[], int, int)` | 诊断：批量查询所有者状态。 |
| `int GetBindingInfos(AssetBindingInfo[], int, int)` | 诊断：批量查询绑定状态。 |

### EAssetBindStatus

枚举值：`Success / InvalidKey / MissingOwner / MissingTarget / StaleOwner / Cancelled / LoadFailed / ApplyFailed / ServiceShutdown`

### EAssetBindingOption

标志枚举：`None / KeepAliveOnRelease / SetNativeSize`

### 扩展方法（AssetBindingExtension）

| 扩展方法 | 说明 |
|-----------|------|
| `Image.SetSprite(string location, bool setNativeSize = false, CancellationToken, string packageName = "")`
| `SpriteRenderer.SetSprite(string location, CancellationToken, string packageName = "")`
| `Image.SetSubSprite(string location, string spriteName, bool setNativeSize = false, CancellationToken, string packageName = "")`
| `SpriteRenderer.SetSubSprite(string location, string spriteName, CancellationToken, string packageName = "")` | 从图集中设置 SpriteRenderer 子精灵。 |
| `Image.SetMaterial(string location, bool isAsync = false, string packageName = "")` | 设置 Image 材质。 |
| `SpriteRenderer.SetMaterial(string location, bool isAsync = false, string packageName = "")` | 设置 SpriteRenderer 材质。 |
| `MeshRenderer.SetMaterial(string location, bool needInstance = true, bool isAsync = false, string packageName = "")` | 设置 MeshRenderer 材质（实例或共享）。 |
| `MeshRenderer.SetSharedMaterial(string location, bool isAsync = false, string packageName = "")` | 设置 MeshRenderer 共享材质。 |

### 异步绑定安全

> **空目标与已销毁目标的口径：** 扩展层每个入口都先验目标组件与其 `gameObject`，命中即**静默不做**（不抛、不打日志）；绑定服务对空 owner / 空目标回 `EAssetBindStatus.MissingOwner` / `MissingTarget`，由调用方决定是否记录。关停期撞上已销毁对象是常态，这里刻意不用异常表达"没什么可做"。

异步绑定方法（如 `BindSubSpriteAsync`、`BindImageMaterialAsync`、`BindSharedMaterialAsync`、`BindMaterialInstanceAsync`）使用**版本校验的绑定请求**防止过期结果：

1. 异步加载开始前，预留绑定槽位并递增 `Version`。
2. 异步加载完成后，`IsBindingRequestCurrent` 检查所有者 generation、目标组件 ID 和绑定版本是否全部匹配。
3. 如果所有者已销毁、目标已替换、或有更新的绑定请求取代了当前请求，则丢弃过期结果并释放租约。

## 容量与过期属性

在 `AssetServiceSettings`（Framework 设置资产）或通过 `AssetService` 配置：

| 属性 | 默认值 | 说明 |
|----------|---------|------|
| `AssetRecordCapacity` | 64 | 资源记录预热容量（AssetSlot 页）。 |
| `AssetLeaseCapacity` | 128 | 租约槽位预热容量（LeaseSlot 页）。 |
| `BindingOwnerCapacity` | 64 | 绑定所有者预热容量（OwnerSlot 页）。 |
| `BindingSlotCapacity` | 128 | 绑定槽位预热容量（BindingSlot 页）。 |
| `IdleAssetExpireTime` | 60s | 无引用资源句柄空闲过期秒数。 |
| `IdleAssetCapacity` | 256 | 空闲资源记录容量上限；超出即淘汰最长空闲者，0 表示不留空闲记录。 |
| `ExpireProcessCountPerFrame` | 16 | 每帧过期处理最大数量。 |
| `ExpireProcessCountWhenUnloading` | 256 | 卸载时过期处理最大数量。 |

### WarmupAssetRecords

```csharp
void WarmupAssetRecords(int assetCapacity, int leaseCapacity);
```

预分配内部数据结构（槽位页、索引映射），避免运行时扩容。设置容量属性时自动调用。

### GetAssetInfos（诊断）

```csharp
int GetAssetInfos(AssetInfo[] results, int startIndex, int maxCount);
```

批量查询资源记录状态。返回实际写入数量。每个 `AssetInfo` 包含包名、位置、类型、种类、状态、引用计数（直接/绑定/keep-alive）及过期信息。

## 卸载 API

| 方法 | 说明 |
|--------|------|
| `void UnloadUnusedAssets()` | 释放已过空闲过期时间的无用资源（引用计数=0）。同时清空 AssetInfo 缓存并调用 `package.UnloadUnusedAssetsAsync()`。 |
| `void UnloadUnusedAssets(bool force)` | `force=true`：忽略空闲过期时间，立即处理 keep-alive 队列并释放所有无用记录。 |
| `void ForceUnloadAllAssets()` | 强制卸载所有包上的所有资产（WebGL 不支持 —— 仅打印警告）。 |
| `void ForceUnloadUnusedAssets(bool performGCCollect)` | 触发驱动器的强制卸载路径（可选 GC.Collect）。 |
| `void ProcessAssetMaintenance(float unscaledTime, int expireBudget, int destroySweepBudget)` | 每帧资源维护：时间轮过期处理（idle + keep-alive 桶）+ 空闲容量淘汰 + 销毁态槽位回收。**internal**，由 `GameApp.Asset.Tick()` 内部调用。 |

## 配置与扩展

### 播放模式与加密

编辑器中在 `AssetServiceSettings` 资产的 `PlayMode` 字段上配置（`Tools/Framework Settings` → `[服务]资源设置`；真机下 `EditorSimulate` 静默降级为 `OfflinePlay`，归一不回写资产原值也不打日志，远程热更随之整体关闭——发行前该字段必须是 `HostPlay`/`WebPlay`）：

- `PlayMode`：四种播放模式，决定 `InitializePackageAsync` 走模拟构建、内置文件系统、缓存文件系统还是 Web 文件系统
- 加密方式由 `YooAssetBackend.EncryptorHandler` 这个 `[SerializeReference]` 配置决定（不配即为无加密），运行时据此创建对应解密服务
- `PackageName`：默认资源包名（默认 `DefaultPackage`），多包项目通过各 API 的 `packageName` 参数指定其它包

以下运行时配置属性已上移至抽象契约，外观与 Handler 均可读写（Handler 序列化字段为默认值来源）：

| 属性 | 默认值 | 说明 |
|------|--------|------|
| `Milliseconds` | 30ms | 异步系统每帧最大时间切片；外观 setter 即时应用 `SetAsyncOperationMaxTimeSlice`，负值抛 `GameException` |
| `AutoUnloadBundleWhenUnused` | false | 引用计数为零时自动卸载资源包（初始化与卸载决策时读取） |
| `DownloadingMaxNum` | 10 | 下载并发数（创建下载器时传入 `ResourceDownloaderOptions`） |
| `FailedTryAgain` | 3 | 下载失败重试次数（创建下载器时传入 `ResourceDownloaderOptions`） |

其余配置：

- `UpdatableWhilePlaying`：边玩边下载
- `MinUnloadUnusedAssetsInterval / MaxUnloadUnusedAssetsInterval`：无用资源回收的最小/最大间隔（默认 60s / 300s）
- `UseSystemUnloadUnusedAssets`：是否在系统卸载周期中调用 `GameApp.Asset.UnloadUnusedAssets()`

### 热更流程相关 API

```csharp
// 初始化指定资源包（needInitMainFest: true 时顺带请求并更新清单，单机 OtherPackage 场景）
await GameApp.Asset.InitializePackageAsync("DefaultPackage", needInitManifest: true);

// 布尔薄壳：可写远程地址，不更新清单，收成成败布尔；
// 并发去重/幂等语义与 InitializePackageAsync 一致；
// hostServerURL/fallbackHostServerURL 非空时写入 HostServerURL/FallbackHostServerURL；
// HostPlay/WebPlay 模式下两属性均为空时抛 GameException（fail-fast）。
bool succeed = await GameApp.Asset.TryInitializePackageAsync();
bool succeed2 = await GameApp.Asset.TryInitializePackageAsync("OtherPackage", "https://cdn.example.com/res");

// 联机模式：请求远端版本 -> 更新清单 -> 创建下载器 -> 下载
var op = await GameApp.Asset.RequestPackageVersion();
GameApp.Asset.PackageVersion = op.PackageVersion;
await GameApp.Asset.LoadPackageManifestAsync(GameApp.Asset.PackageVersion);
var downloader = GameApp.Asset.CreateAssetDownloader();   // 之后轮询 downloader

// 下载量查询：定位地址待下载字节数（用于更新 UI 剩余下载量展示；定位/包无效抛 GameException）
long downloadBytes = GameApp.Asset.GetDownloadSize("Assets/AssetRaw/UI/logo.png");
bool needRemote = GameApp.Asset.IsNeedDownloadFromRemote("Assets/AssetRaw/UI/logo.png");

// 远端地址与缓存清理
GameApp.Asset.SetRemoteServicesUrl("https://cdn.example.com/res", "https://backup.example.com/res");
GameApp.Asset.StartClearCache(EAssetClearMode.ClearUnusedBundleFiles);            // 清理未使用的缓存文件
GameApp.Asset.ClearAllBundleFiles();             // 清空沙盒路径
```

### 资源查询与句柄

```csharp
EAssetHasResult result = GameApp.Asset.HasAsset("Assets/AssetRaw/UI/icon.png");
// NotExist：定位无效或清单中不存在；AssetOnline：存在但需远端下载；AssetOnDisk：已可用
bool valid = GameApp.Asset.IsLocationValid("Assets/AssetRaw/UI/icon.png");
AssetInfoEntry[] infos = GameApp.Asset.GetAssetInfos("Preload");   // 按标签批量获取

// 需要精细控制句柄生命周期时，使用租约 API（不经 AssetOwner 自动管理）
using var lease = GameApp.Asset.LoadLeaseAsync<GameObject>("path").GetAwaiter().GetResult();
// ... 使用 lease.Asset，using 结束自动释放
```

### 配置自检

设置项按**只报不改**处理：值单看都合法、只是相互关系不成立的那几类，会在 `AssetService.OnInit` 各打一条 Warning；构建期由 `AssetSettingsBuildValidator` 拿**同一份判据**再走一遍，默认也只告警——设环境变量 `MOIRAI_RESOURCE_SETTINGS_STRICT=1` 才会把构建拦停（本包被他人消费，因一项配置拦停别人的构建是工单，不是提醒）。

刻意不做运行期夹取：夹取会把配置错误洗成"看起来本来就对"的值，这与 `PlayMode` 读取时"只归一返回值、不回写资产"是同一个取向。

| 设置项 | 触发条件 | 不修会怎样 |
|---|---|---|
| `ExpireProcessCountWhenUnloading` | 小于 `ExpireProcessCountPerFrame` | 帧驱动取二者较大值，卸载档预算永远顶不上去 |
| `ExpireProcessCountPerFrame` | ≤ 0 | 时间轮只在正预算下推进，空闲/保活记录永不过期 |
| `DestroySweepBudget` | ≤ 0 | 销毁态轮转一帧都不跑，被 `OnDestroy` 截断留下的租约永不回收 |
| `IdleAssetExpireTime` | > 255 | 过期刻度按一秒一格落进 256 格轮盘，超过一圈的值会被跳过直到轮盘绕回，释放最多晚一整圈 |
| `MaxUnloadUnusedAssetsInterval` | ≤ 0 | 调度判据是"距上次卸载 ≥ 该值"，非正数使其恒真，卸载变成每帧一次 |
| `MinUnloadUnusedAssetsInterval` | 大于上限 | 预约卸载先被周期触发抢掉，下限形同废弃 |
| `MinGCCollectInterval` | < 0 | 节流失效，每次收集请求都真跑 `GC.Collect` |

## 注意事项

- **Addressables 后端是插件，不在框架里：** 实验性的 Addressables 后端由 `plugin` 分支的 `addressables` 插件发行（程序集 `Moirai.Plugin.Addressables`，目录 `addressables/`），经 `Moirai/Framework Package Manager` 装上后才会出现在 `AssetServiceSettings` 的 Provider 下拉里；没装时框架只有内置的 `YooAssetBackend`。它住在装配外，却与 `YooAssetBackend` 经共同基类 `AssetBackendBase` 共用同一套记录内核（`AssetRecordStore`），异步租约 / 绑定 / 预制体实例化 / 图集子精灵 / 场景加载 / 缓存维护与低内存回收均已对齐。内核类型保持 `Moirai.Atropos` 的 `internal`：宿主基类开出一组 `protected internal` 派生接缝供装配外的派生后端取用内核能力，因此独立程序集既不要求 `InternalsVisibleTo`，也不把内核或宿主基类扩成 `public`；门控宏 `ADDRESSABLES_INSTALLED` 由插件自己 asmdef 的 versionDefines 定义（框架 asmdef 已不再持有该条），插件不在场时整支后端根本不存在。
- **Addressables 的同步族与下载族抛错：** `LoadLease<T>` / `AcquireDirect` / `AcquireBinding` / `AcquirePrefabSourceLease` / 同步 `LoadGameObject` 一律抛 `GameException`——Addressables 没有同步加载 API，返回 `null` 只会把错误推到后面的空引用上。`RequestPackageVersion` / `LoadPackageManifestAsync` / `CreateAssetDownloader` / `GetDownloadSize` 同理：它的更新流程是 Check→Update 两步式，`DownloadStatus` 也没有 `TotalDownloadCount` 与 `FailedFiles` 的对应项。
- **Addressables 的降级查询：** `IsNeedDownloadFromRemote` 恒为 `false`、`GetPackageVersion` 恒为空串、`GetAssetInfo` 恒为 `default`、按标签的 `GetAssetInfos` 恒为空数组（对应能力只有异步版本，或 `IResourceLocation` 根本不带标签与体积）。`HasAsset` 只要地址可定位就报 `AssetOnDisk`，区分不出"需远端下载"（`AssetOnline` 永不出现）；图集子精灵仅支持 `SpriteAtlas` 形态的地址。非强制档的 `UnloadUnusedAssets()` 在这一后端不做任何事（YooAsset 那一档推进的是 bundle 卸载操作，没有对应物），强制档与低内存回收走的是记录释放。生产环境请使用 `YooAssetBackend`。
- **Lease API：** `AssetLease<T>` 是 `struct` —— 务必调用 `Dispose`（使用 `using` 语句）。Dispose 后 `IsValid` 返回 `false`，`Asset` 为 `null`。
- **Binding API：** `SetSprite`/`SetMaterial` 扩展方法在目标 GameObject 上不存在 `AssetOwner` 时自动添加。GameObject 销毁时所有绑定自动释放。
- **预制体实例化：** `LoadGameObject` / `LoadGameObjectAsync` 返回的是实例化副本，预制体源租约挂在实例的 `AssetOwner` 上；`Destroy` 实例即归还租约，不要销毁源预制体对象本身，也不要把实例当成自己持有的共享资源。
- **异步取消：** `LoadLeaseAsync<T>` 被取消（`cancellationToken` 触发）时返回无效租约（`IsValid` 为 `false`、`Asset` 为 `null`）并释放内部句柄，调用方需判空；`LoadGameObjectAsync` 被取消时同样返回 `null`。
- WebGL 平台不支持 `ForceUnloadAllAssets`，调用只会打印警告。
- 加密方式的打包侧（`FileStreamEncryptor` 等）与运行时解密侧需一致，`BundleStream` 的 XOR 密钥为固定常量（`KEY = 64`），仅作防直读用途。
- `GetAssetInfo` 对默认包结果做了字典缓存，切换清单（热更完成）后如需最新信息请先调用 `UnloadUnusedAssets()`（会清空缓存）。
- 低内存时系统回调 `GameApp.OnLowMemory` 会触发 `ForceUnloadUnusedAssets(true)`，随后执行 `Resources.UnloadUnusedAssets` 与 `GC.Collect`。

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [Procedure](Procedure.md) · [Save](Save.md) · [ObjectPool](ObjectPool.md)
