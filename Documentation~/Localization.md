# Localization 服务

> 基于「语言头 + 词条列」数据源的多语言服务，支持文本、图片、音频与 Timeline 的自动注入和内联解析。

`Localization` 服务通过 `LocalizationService` 静态外观访问。数据源由 `LocalizationServiceSettings` 选择（默认 `ConfigTableLocalizationBackend`，读 [ConfigTable](ConfigTable.md) 的 Luban 多语言表），可用语言随数据源自报。首次访问多语言 API 时懒式装载**语言头与当前语言的一列词条**；语言按「命令行参数 → 编辑器设置 → 本地存档 → 系统语言」的优先级决定，切换语言时先重新注入所有已注册的 `LocalizerBase` 组件、再触发 `onLanguageChanged`。除按 ID 取文本外，`GameApp.Localization.Localize` 还支持在任意字符串中内联解析 `{l10n:ID}` / `{i18n:ID}` / `{g11n:ID}` 占位符。

## 核心特性

- `Language` 语言对象：携带 `Name`（枚举名）、`Code`（ISO-639-1）、`DisplayName`（本地显示名），内置 `SystemLanguage` 全量语言并支持自定义语言；内置语言与 `BuiltinLanguages` 为共享实例，不在访问时重建
- 列式装载：常驻内存 = 语言头 + 当前语言的一列词条，切换语言只装载目标列；目标列取不到时**拒绝切换并保持当前语言**，不把坏数据混进运行态
- 语言检测优先级：命令行 `-force-language` → 编辑器 `LocalizationServiceSettings.EditorLanguage`（存语言 Code，空串与 Unspecified 都算未选）→ `SettingUtility` 存档 → `Application.systemLanguage`（中文未区分简繁时回落简体）；检测出的语言没随这批词条发行时先落默认语言 English，连它也没发行才按语言表首项兜底，不会让整套界面停留在露 key 状态
- 文本查询：`GetTextFromId`（支持 `string.Format` 参数；缺译即露 key）、`TryGetTextFromId`（单趟解析：命中给译文、缺失给 `false` + `null`——资源模式本地化器的「有则注、无则报」判断走它，不再 `Has` + `GetTextFromId` 双查）、`Has`
- 缺译即露 key：当前语言该词条为空或仅空白时直接返回 ID，不借别的语言顶上（详见「缺译即露 key」）；`TextLocalizer` 展示走这条口径
- 内联解析：`GameApp.Localization.Localize` 将 `{l10n:ID}`、`{i18n:ID}`、`{g11n:ID}` 替换为本地化条目
- 组件注入：`TextLocalizer`（TextMesh / UGUI Text / TMP_Text）、`ImageLocalizer`（Image / RawImage / SpriteRenderer / Renderer 材质）、`AudioLocalizer`（AudioSource）；载荷语义由各注入器自定——文本注入器的 `string` 就是译文，图片/音频注入器按 `int` = 语言下标、`string` = 资源 location、资产直注派发
- 语言切换自动刷新：所有 `LocalizerBase` 在 `ChangeLanguage` 时统一重新注入（池化快照遍历 + 单个失败隔离，万级本地化器下切换不落常驻垃圾），注入完成后才抛事件
- Timeline 支持：`TextLocalizerTrack` + `TextLocalizerPlayableAsset` 在时间轴片段上切换文本 ID

## 核心类型

命名空间：`Moirai.Atropos.Localization`

| 类/接口 | 说明 |
|---------|------|
| `LocalizationService` | 静态外观（`[ProviderHandlerHost]`）：查询、切换、`Localize`、导出语言自报（`ExportedLanguages`）与编辑器预览 API（分部文件 `GameApp.Localization.Preview.cs`）；静态事件 `onLanguageChanged` 由外观直接暴露。外观不强转具体后端类型：需要引擎的读数经能力接口 `ILocalizationEngineAccess` 协商 |
| `ILocalizationService` | 服务契约，同时是容器注册键与后端对外的形态：当前语言读数、三个 `ChangeLanguage`、`ReloadTexts`、`LoadAsync`、文本查询与本地化器登记 |
| `LocalizationBackend` | 后端家族基座（薄适配，约 200 行）：把三个数据源取数口接到内置引擎，承接生命周期与异步关闭。派生类只决定「数据从哪来」 |
| `ConfigTableLocalizationBackend` | 默认后端：语言自报与各语言词条列读自配置表后端的多语言能力（`IConfigTableLocalizationCapability`）；配置表后端不提供该能力即数据未就绪。编辑器非播放态直读设置里配置的那份配置表后端 |
| `LocalizationEngine` | 引擎（`internal`，普通 C# 对象）：语言头、已装载列、当前语言、切换状态机、本地化器重注入与变更广播 |
| `LocalizationTextStore` | 词条存储（`internal`）：语言头 + 已装载列；装载时把空白格剔出查询字典，热路径单次字典查找 |
| `LanguagePreference` | 偏好检测链（`internal`）：命令行 → 编辑器语言 → 存档 → 系统语言的纯函数 |
| `LocalizationMarker` | 内联标记扫描器（`internal`）：单遍、无正则 |
| `ILocalizationSource` / `ILocalizationEngineAccess` | 引擎取数口 / 门面取引擎的内部接缝（`internal`） |
| `LocalizationServiceSettings` / `LocalizationSettingsPolicy` | 设置资产（数据源选择、编辑器语言）/ 存档键读写口径 |
| `Language` | 语言类（`IEquatable<Language>`，按 `Code` 比较）：`Name`、`Code`、`DisplayName`、`BuiltinLanguages`，支持与 `SystemLanguage` 互转；内置条目为共享只读实例 |
| `LocalizerBase` | 本地化器抽象基类（MonoBehaviour）：`Prepare` 获取目标组件引用，`Localize` 执行注入 |
| `ILocalizationInjector` | 注入器接口：`Inject<T1, T2>(localizedData, localizer)` |
| `TextLocalizer` / `ImageLocalizer` / `AudioLocalizer` | 文本 / 图片 / 音频本地化器，见「组件注入」 |
| `UITextInjector` / `TMPInjector` / `TextMeshInjector` | 文本注入器，分别写入 UGUI Text、TMP_Text、TextMesh |
| `ImageInjector` / `RawImageInjector` / `SpriteRendererInjector` / `TextureInjector` | 图片注入器，分别作用于 Image、RawImage、SpriteRenderer、Renderer 材质属性 |
| `AudioSourceInjector` | 音频注入器，作用于 AudioSource |
| `TextLocalizerTrack` / `TextLocalizerPlayableAsset` / `TextLocalizerPlayableBehaviour` | Timeline 轨道与 Playable，绑定 `TextLocalizer` 按片段切换文本 |
| `ComponentFinder` | 静态工具：按泛型顺序在 GameObject 上查找组件 |
| `CommandLineUtility` | 命令行解析（`-force-language`），见 `Runtime/Foundation/Utilities/CommandLine/CommandLineUtility.cs` 同名类的分部定义 |

## 架构：门面 / 后端 / 引擎

```
LocalizationService（静态外观，纯转发 + 能力协商）
        │ ILocalizationService
        ▼
LocalizationBackend（薄适配：生命周期 + 三个数据源扩展点）──► ConfigTableLocalizationBackend（默认）
        │ 持有
        ▼
LocalizationEngine（状态机：装载 / 切换 / 重注入 / 广播）──► LocalizationTextStore（语言头 + 已装载列）
        │ ILocalizationSource 取数
        └─ LanguagePreference（检测链）
```

- **外观只面向契约**：用户面经 `GameApp.Localization` 取 `ILocalizationService`，未绑定抛 `InvalidOperationException`；`LocalizationService` 收敛为 internal 注册描述符与内部诊断入口。`PreloadAsync` / `Localize` / `ToLanguage` 等便捷形态由 `LocalizationServiceExtensions` 提供；预览与诊断读数需要引擎，经 `is ILocalizationEngineAccess` 协商取得，不强转具体后端
- **后端只管数据来源**：真正会变的只有「数据从哪来」。`LocalizationBackend` 不含状态机，派生类不覆写任何引擎行为
- **引擎不寄生在序列化对象里**：后端被 Settings 以 `[SerializeReference]` 还原，构造器不保证执行；引擎是普通 C# 对象，由后端惰性创建（`[NonSerialized]`），随会话 `Reset` 复位
- **内部钩子**：后端 `OnInit` / `OnShutdown` 经注册描述符的 `Internal_NotifyHandlerInitialized` / `Internal_NotifyHandlerShuttingDown` 完成语言事件中继与挂起本地化器回灌；调试面板由后端实现 `IServiceDebuggerPanels` 经调试器自动发现，不依赖 `IDebuggerService`

## 快速上手

```csharp
// 访问服务（静态外观，直接调用静态方法）
GameApp.Localization.ChangeLanguage("English");

// 本地化数据为懒式加载：首次调用任一查询/切换 API 时自动装载语言头与当前语言列，无需手动初始化

// 按文本 ID 取本地化字符串（该语言缺译或 ID 不存在时原样返回 ID）
string title = GameApp.Localization.GetTextFromId("main_title");

// 带 string.Format 参数（表内占位符写坏时退化为未格式化原文，不会抛出）
string welcome = GameApp.Localization.GetTextFromId("welcome_player", "Moirai");

// ID 检查与单趟取值
bool has = GameApp.Localization.Has("main_title");
if (GameApp.Localization.TryGetTextFromId("main_title", out var text)) { /* text 即译文 */ }

// 切换语言（三种方式，Name 与 Code 均不区分大小写）
GameApp.Localization.ChangeLanguage(Language.ChineseSimplified);
GameApp.Localization.ChangeLanguage("zh-Hans");
GameApp.Localization.ChangeLanguage(0);                 // 按语言头内的列下标

// 启动期预热（可选）：把首查询承担的装载挪到可等待的窗口
await GameApp.Localization.PreloadAsync();
```

## 自定义数据源

后端只覆写三个取数口，其余（装载、切换、重注入、广播、偏好、告警）全部由基座与引擎承接：

```csharp
[Serializable]
[ServiceDependency(typeof(IAssetService))]              // 用到的兄弟服务都要声明
public sealed class RemoteLocalizationBackend : LocalizationBackend
{
    // 语言自报：本数据源提供哪几门语言，顺序即语言头列序；数据未就绪时返回空序列
    protected override IReadOnlyList<string> LoadLanguageCodes() => ...;

    // 按语言取一列词条（key → 译文）；数据未就绪时返回 null
    protected override Dictionary<string, string> LoadLanguageColumn(string languageCode) => ...;

    // 取数本身是异步的资源时覆写；默认让出一帧后走同步口
    protected override async UniTask<Dictionary<string, string>> LoadLanguageColumnAsync(string languageCode) { ... }
}
```

在 `Tools/Framework Settings` 的「[服务]本地化设置」里把数据源换成自定义类型（`[ProviderDropdown]` 下拉）。约定：

- **语言自报是语言真相源的唯一一条**：有哪些语言、列序如何，全由 `LoadLanguageCodes` 决定；空自报即数据未就绪，不回落任何全局注册表。自报里认不出的语言码按自定义语言直通（`new Language(code, code)`），按 Name 或 Code 都能选中、存档里的 Code 也能在语言头里认回来
- **列式供数**：每次取数只交一门语言的列，不存在「整批行表」形态，列序错位这类数据损坏从结构上不可能发生
- **空格即缺译**：译文为空或仅空白视为该语言缺译（装载时剔出查询字典），查询直接露 ID，不借别的语言顶上；语言自报了但整列没词条也合法，装一次、条条缺译
- **未就绪与失败分得开**：返回 `null` 表示「现在还取不到」（引擎按节流重试），抛出异常表示「取数出了错」（引擎报一次 Error 后同样重试）
- **类型即持久化身份**：后端被 Settings 以 `[SerializeReference]` 持有，改名、挪命名空间必须带 `[MovedFrom]`

## 装载与就绪

- **懒装载**：服务注册期（`OnInit`）不加载任何资源。触发装载的是会读词条的成员——`GetTextFromId` / `TryGetTextFromId` / `Has` / `Localize`、三个 `ChangeLanguage`、`CurrentLanguageIndex` / `LoadedLanguages` 与各诊断读数；`CurrentLanguage`、`IsDataLoaded`、`IsCurrentLanguageRightToLeft`、`ExportedLanguages` 只读快照，不触发装载。`IsDataLoaded` 只表示当前语言的列已落实——语言头就位但列取不到、或异步装载在途时都为 `false`（此时「查不到」不等于缺译）
- **未就绪时的查询**：返回 ID 原文，不计缺译（「查不到」不等于缺译）。自动重试按时间节流，默认 1 秒一次，不再每查询重试；未就绪期间只报一次 Error，成功后闸门自动复位：
  - 自报为空：`Failed to load localization language header, generate config first!`（没转表）
  - 自报读取抛出：`Failed to read the language self-report from {数据源}: {原因}`（读表出错，与「没生成配置」分开报，不把排查方向带偏）
  - 列取不到：`Failed to load localized column for {语言} (source returned no data).` 或带异常
- **未就绪时的显式切换**：记下切换意图并报一次 `No language available!`；首次装载成功时优先应用该意图，意图所指的语言没发行则告警 `Language {语言} is not available.` 并回落到检测链结果
- **首启语言**：待应用意图优先 → 检测链结果（认不出落默认语言 English）→ 语言表首项
- **切换语义**（三个 `ChangeLanguage` 重载一致）：
  - 重入拒绝：切换进行中（本地化器重注入或事件回调里）再切，报 Error 并忽略
  - 目标语言没随数据源发行：保持当前语言，每门语言只告警一次，不抛异常
  - 与当前语言相同：直接返回，不重注入、不广播、不写存档
  - 目标列取不到：**拒绝切换并保持当前语言**，报一次 Error
  - 落实后先重注入全部本地化器、再触发 `onLanguageChanged`；单个本地化器抛异常不影响其余与事件
- **异步预加载**：`await GameApp.Localization.PreloadAsync()`——幂等 + 在途去重（并发调用共享同一任务，已加载立即完成）；在途期间同步查询按「未就绪」降级，完成后自动重注入全部本地化器。默认数据源让出一帧后走同步口，真异步的数据源覆写 `LoadLanguageColumnAsync`
- **换批重载**：`ReloadTexts()` 在配置表热更、远程词库下发后调用。先把目标语言的列装进新存储再换入，重载失败保留上一份可用快照；成功后重注入并广播（语言未变也广播，词条内容可能已更新）；当前语言被新语言头砍掉时落待应用意图，否则落首项
- **关服**：后端实现 `IAsyncShutdownService`，异步关闭阶段预算内等待在途装载收尾；装载在途时服务复位，让出期间的结果按世代校验作废，不会写进下一次会话

## 语言偏好与存档

- 检测链（命令行 → 编辑器语言 → 本地存档 → 系统语言）由引擎在**每次语言操作前**重走一遍，读数不缓存成状态：不存在「门面把偏好交接给处理器」的协议，自建后端实例也不需要谁来交接
- 来路标签有四种：`CommandLine` / `EditorSetting` / `SavedSetting` / `SystemLanguage`。读数入口是 `GameApp.Localization.GetCurrentLanguage(onlySupported, ref settingSource)`；`ChangeLanguage(language, logSource: true)` 会把来路打进 `Change the language:` 日志
- **语言配置的键名与读写口径定义在 `LocalizationSettingsPolicy`，写入点只有外观的显式切换入口**：`GameApp.Localization.ChangeLanguage(...)` 把本轮受理到的语言 Code 写进配置项——立即生效的切换与「未就绪但记下了意图」都算受理；语言没发行、重复选当前语言、切换重入、下标越界都不受理，不动配置项。首启检测链给出的语言不写，免得把系统语言固化成用户选择；直接拿后端实例调 `ChangeLanguage` 也不写
- 外观只写键、不落盘：落盘时机属于设置界面，用户确认的那一步统一 flush 一次，只在面板上预览过又放弃的切换因此写不进档
- 认不出的语言代码落 `DefaultLanguage`，不回退到别的语言。`ToLanguage(str, onlySupported)` 与 `GetCurrentLanguage(onlySupported, ref settingSource)` 的 `onlySupported` 为 `true` 时，未收录进语言头的语言回落到默认语言 English；需要区分「写错了」与「就是要默认语言」时用 `Language.BuiltinLanguages` 按 Name / Code 自行比对
- 编辑器语言只影响编辑器：改了之后 `InvalidateEditorPreview()` 让检测链读数与预览一起生效，非播放态不触发任何切换

## 订阅语言切换

```csharp
GameApp.Localization.onLanguageChanged += language =>
{
    Debug.Log($"语言已切换: {language.DisplayName}");
    // 事件在所有 LocalizerBase 重注入完成、且当前语言已更新之后触发，
    // 这里取到的文本已经是新语言；非 LocalizerBase 管理的内容在此刷新
    titleText.text = GameApp.Localization.GetTextFromId("main_title");
};
```

外观把后端的语言变更中继到静态事件：订阅与摘除在任何时刻都有效（服务就绪之后才订阅的回调同样收得到），回调里经外观取文本已是新语言。服务关闭时订阅表整体清空，订阅者的 `OnDisable` 再来摘除是空操作。事件逐订阅者隔离：某个订阅者抛出异常只记一条 Error，其余订阅者仍收到这次变更，也不向触发切换的调用方冒泡；后端自己的 `onLanguageChanged` 同样逐订阅者隔离。

## 内联占位符解析

任意字符串中的 `{l10n:ID}`、`{i18n:ID}`、`{g11n:ID}` 标记都会被替换为对应本地化文本，适合配表文案组合：

```csharp
string hint = GameApp.Localization.Localize("按 {l10n:btn_confirm} 继续");
```

单遍扫描、无正则：无标记时零分配直返原串，有标记时经池化构建器一次拼装；未解析的标记（ID 不存在或解析失败）原样保留。

## 缺译即露 key

查询按「当前语言列 → ID 原文」解析。译文为空或仅空白即视为缺译，**没有任何跨语言兜底**：直接返回 ID。

取向是「表必须填全，漏翻要看得见」——拿另一种语言的译文顶上一格，界面确实不露 key 了，策划与 QA 却再也不会发现这一格没翻。

- 缺译告警只每个 key 报一次（Warning），且**仅在编辑器与开发构建生效**；发布构建不追踪、不分配
- 追踪规模上限 256 个 key：超限后告警一次，不再逐 key 报（防异常配置刷爆日志）
- 数据未就绪期间的「查不到」不算缺译，不告警
- 首启语言（检测链结果）没随这批词条发行时先落默认语言 `GameApp.Localization.DefaultLanguage`（English），连它也没发行才按语言表首项兜底，避免整套界面从第一条查询起就露 key

## 带参取文

```csharp
string price = GameApp.Localization.GetTextFromId("UI.Common.CreditPrice", 120);
string line  = GameApp.Localization.GetTextFromId("Log.Buy.Confirmed", item, count, total);
```

- 只有 `GetTextFromId(id, params object[])` 一条带参路径，零参调用走 `GetTextFromId(id)` 重载，不构造 `params` 数组
- **格式化文化跟随游戏语言**：德语设备跑英语包时数字仍显示 `1.5` 而非 `1,5`
- 需要不装箱的格式化时直接组合：`StringUtility.Format(GameApp.Localization.GetTextFromId(id), arg1, arg2)`——装了 ZString 时不建 `object[]`、不装箱值类型
- 表内占位符与参数不匹配时退化为未格式化原文并只报一次 Error，不会把异常抛到查询上

## 组件注入

- 文本：在挂有 `TextMesh`、UGUI `Text` 或 `TMP_Text` 的物体上添加 `TextLocalizer`， Inspector 中填写 `m_TextId`；运行中可调用 `ChangeID(string textId)` 动态换文案，`Clear()` 清空
- 图片：`ImageLocalizer` 按发现顺序作用于 Image / RawImage / SpriteRenderer / Renderer；`m_Sprites` / `m_Textures` / `m_Texture2Ds` 数组元素须与表自报的语言列序一致（按 `CurrentLanguageIndex` 索引），`Renderer` 走材质属性（默认 `_MainTex`，可用 `m_PropertyName` 指定）
- 音频：`AudioLocalizer` 将 `m_Clips[CurrentLanguageIndex]` 注入 AudioSource；该下标处是空元素时清空音源，不会留着上一语言的语音继续播

## Timeline 本地化

安装 Timeline 包（`TIMELINE_INSTALLED` 宏）后，创建 `TextLocalizerTrack` 轨道并绑定场景中的 `TextLocalizer`，每个 `TextLocalizerPlayableAsset` 片段设置 `m_TextId`，播放到该片段时自动切换文本，离开片段时清空。

## RTL 与按语言字体

- `Language.IsRightToLeft` 按 Code 白名单识别阿拉伯语（ar）与希伯来语（he）两个，不从语族或文字系统推断；外观 `GameApp.Localization.IsCurrentLanguageRightToLeft` 读取当前语言方向。`TextLocalizer` 在目标为 TMP 时自动把该值写入 `isRightToLeftText`
- `TextLocalizer` 两个可选数组按「当前语言列下标」换字体：`m_TmpFontAssets`（TMP_FontAsset[]）与 `m_UguiFonts`（Font[]）——与 `ImageLocalizer`/`AudioLocalizer` 数组同一约定，越界或空元素保持原字体
- UGUI Text 与 TextMesh 无 RTL 排版能力（只有 TMP 这条路）

## 编辑器内预览

`TextLocalizer` / `ImageLocalizer` / `AudioLocalizer` 的 Inspector 在 ID 字段下方显示一行「译文预览 [Preview]」，解析路径与运行期同源，只是数据源按状态分两条：

- **播放态**读已注册的服务：语言、译文与注入器已经取到的资产都是真值。数据未就绪（`IsDataLoaded` 为 `false`，含异步装载在途）时统一返回 `Unavailable` 且不触发任何懒装载，不会把「还没装载」错分成「表内无此 ID」或「该语言留空」；就绪后才按 `MissingId` / `BlankCell` 分档
- **非播放态**向数据源要**全部语言列**建一份预览存储（引擎的 `BuildPreviewStore`，按自报语言逐列取数）：Inspector 里选哪门编辑器语言都能预览。没有已注册的处理器时经 Settings 里配置的那份实例取数，不进 Play。资源模式那条地址再经 `GameApp.Asset.TryLoadAsset` 的编辑态分支解析成资产
- 任一列取不到时预览整体不可用，并分得开两种原因：自报为空报 Warning `Localization preview unavailable: generate config first!`；报了语言却给不出预览列报 Error 并点名数据源
- 文本类显示译文；取不到时按 `EPreviewResolveStatus` 分档点明「表内无此 ID」或「该语言留空」，不拿 key 冒充译文。解析入口是 `GameApp.Localization.ResolvePreviewText`（唯一）
- 图/音的资源模式显示 `ID → 地址 → 资产类型 '名字'`，并点名三种在编辑器里就能看出来的错：地址指向的资产取不到、类型不符（注入器会拒绝）、类型可自动转换（运行期会为此告警一次）
- 图/音的索引模式显示预览语言、将要取用的数组下标以及该下标上的元素（`缺项` / `空引用` / 资源名）——「新增语言后数组没补齐」这类错位在这里当场能看见，不必等运行时
- 类型判据始终向注入器要（接缝是 `IInjectorAssetPreview`；非播放态没有 `Awake`，预览会临时补建注入器，只建对象、不碰目标组件），预览侧不留第二份类型对照表
- 语言取 Inspector 里的「编辑器语言」，候选为 Unspecified 加数据源自报的语言、落盘值为语言 Code，按语言头认身份（自定义语言按 Code 或 Name 都能命中）；未设置或该语言不在表内时取英语列，再退到首列
- 预览**不写回**目标组件（不标脏场景、不留「忘了还原」的错文案）；某格缺译时预览直接露 ID，那正是策划要看见的信息
- 预览缓存随项目资产变更自动失效（`EditorApplication.projectChanged` 钩子，含转表回写与编辑器语言切换），也可手动调 `GameApp.Localization.InvalidateEditorPreview()`

## 注意事项

- 本地化数据来自 Luban 配置表：必须先在 `Tools/Framework Settings` 的 `LubanSettings`（「[框架]Luban 配置」）中生成并转表，否则装载失败并提示 `Failed to load localization language header, generate config first!`（该错误只打一次；未就绪期间查询返回 ID 原文，重试按 1 秒节流）
- 本地化数据为懒式初始化：首次访问多语言 API（查询/切换）时才从配置表加载——届时 `Resource` 服务必然已就绪；启动期想避开首查询的装载可用 `PreloadAsync()`
- 可用语言由数据源自报：多语言按语言分份导出后，语言取自转表期生成的 `L10nLanguages.Codes`，由游戏侧配置表后端（`LubanHandler`）经 `IConfigTableLocalizationCapability` 交给 `ConfigTableLocalizationBackend`；配置表后端不提供该能力（兜底后端）即数据未就绪。外观侧 `GameApp.Localization.ExportedLanguages` 给出解析后的语言序列（已去空码与去重码），不触发词条装载、非播放态也读得到，**要列语言选项而词条还没装载时取它**；装载后 `LoadedLanguages` 答的是同一份语言头。`ChangeLanguage` 传入未收录语言时保持原语言不变并告警（每种语言只警告一次），不抛异常
- 编辑器非运行模式下 `TextLocalizer.ChangeID` / `ImageLocalizer.ChangeID` 直接返回 `false`（编辑态没有后端可取资产，写进组件还会把场景标脏）；要看效果用组件 Inspector 的预览行
- 数据未就绪（表未加载完）时，各 Localizer **静默推迟注入**——不按缺译刷错误日志；首次加载成功触发的语言切换会把全部已注册本地化器重注入一遍。可用 `GameApp.Localization.IsDataLoaded`（不触发加载）区分「未就绪」与「真缺失」——它表示当前语言的列已落实，语言头就位但列取不到或异步装载在途时均为 `false`
- 编辑器预览的资源加载统一委托 `AssetService`：非播放态按 GUID/路径直读 `AssetDatabase`，不要求服务已初始化或资产已收录；播放态走与运行期一致的加载路径
- `ImageLocalizer` / `AudioLocalizer` 的数组是按语言索引注入的，配表新增语言后需同步补齐数组元素
- 常驻内存只有语言头 + 当前语言列；`GameApp.Localization.ResidentChars` / `EntryCount` / `LoadedLanguageCount` 是调试面板「数据规模」的读数来源

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [ConfigTable](ConfigTable.md)
