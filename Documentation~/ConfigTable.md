# ConfigTable 服务

> Luban 配置表桥接层：框架侧定义注册契约与能力接口，具体配置代码由 Luban 从 Excel 生成到项目程序集。

`ConfigTable` 服务在 Runtime 侧只有 `ConfigTableService` 静态门面（`[ProviderHandlerHost]`）与一组契约接口：`IConfigTableService` 是配置表后端的容器注册键，本身不声明查表能力；查表能力按**能力接口**另行声明——多语言（`IConfigTableLocalizationCapability`）、窗口地址（`IConfigTableUIWindowCapability`）与图标（`IConfigTableSpriteCapability`），消费方按需协商。配置表由什么方案生成、能查什么各工程不同，框架因此不替后端规定「必须有哪几张表」。真正的表数据与 `Tables` 表集合由 Luban 转表工具从模板生成到项目的 `GameProto` 程序集，游戏侧的 `LubanHandler`（`: ServiceBase, IConfigTableService` 并实现三个能力接口）在编辑器脚本重载时经 `[DidReloadScripts]` 调用 `ConfigTableServiceSettings.InjectConfigTableHandler<LubanHandler>()` 写入设置，运行期由门面按设置懒加载安装。

## 核心特性

- 框架与配表解耦：框架只依赖契约与能力接口，Luban 生成代码落在业务程序集，移除配表不影响框架其他服务编译
- 能力协商：外观、UI、本地化与资产服务都按「后端是不是某个能力接口」取数；后端没声明的能力一律降级，并只提示一次，不再逐调用刷 Error
- 懒加载 `Tables`：业务代码首次访问 `LubanHandler.Tables` 时才加载；路线（二进制 `ByteBuf` / JSON `JSONNode`）与扩展名封在生成模板的装载入口 `FromByteSource` 里，换路线不用改读表代码
- 编辑器友好：非运行模式下配置 `TextAsset` 经 `AssetService.TryLoadAsset` 的编辑态分支直接读取，无需启动资源系统
- 多语言桥接：多语言表按语言分份导出到 `Table/<语言码>/`，bean 仅含一个变体字段；可用语言由转表期生成的 `L10nLanguages.Codes` 自报，词条按语言逐列取。[Localization](Localization.md) 服务据此只装载、也只解析当前语言列（缺译直接露 key，不读其它语言列）
- 图标与窗口地址：`TbSprite` / `TbSpriteAtlas` / `TbUIWindow` 表驱动图标加载与窗口资源定位
- 编辑器工作流：一键复制内置 Config 模板（含 Luban 可执行文件、示例表、生成模板）、转表脚本调用、导出路径同步

## 核心类型

命名空间：`Moirai.Atropos.ConfigTable`

| 类/接口 | 说明 |
|---------|------|
| `ConfigTableService` | 静态外观（`[ProviderHandlerHost]`）：`LoadSpriteByID` / `GetUIWindowLocation` 按能力协商转发；编辑器直读入口 `GetLocalizationLanguageCodesForEditor` / `GetLocalizedStringsByLanguageForEditor`。后端懒加载优先从设置取（经 `ConfigTableSettingsPolicy`），未配置则回退默认后端 |
| `IConfigTableService` | 配置表后端的注册契约（实现类 `: ServiceBase`，绑定即注册进容器）。未安装游戏侧后端时使用 `DefaultConfigTableBackend`——它不提供任何能力 |
| `IConfigTableLocalizationCapability` | 多语言能力：`GetLocalizationLanguageCodes()` 自报语言，`GetLocalizedStringsByLanguage(code)` 按语言取一列词条（`null` = 数据未就绪） |
| `IConfigTableUIWindowCapability` | 窗口地址能力：`TryGetUIWindowLocation(id, out location)` |
| `IConfigTableSpriteCapability` | 图标能力：`LoadSpriteByID(id, cancellationToken)` |
| `ConfigTableServiceSettings` / `ConfigTableSettingsPolicy` | 设置资产（`[ProviderDropdown]` 选择后端）/ 门面读取设置的唯一取数口 |
| `Moirai.GameProto.Config.LubanHandler` | 游戏侧后端（`: ServiceBase, IConfigTableService` 并实现三个能力接口），编辑器脚本重载时自动安装，桥接 Luban 生成代码与框架 |
| `Moirai.GameProto.Config.Tables` | Luban 生成的表集合（`TbUIWindow`、`TbSprite`、`TbSpriteAtlas` 及业务表），经 `LubanHandler.Tables` 懒加载访问。**不含多语言表**——那些按语言分份，见下一行 |
| `Moirai.GameProto.Config.L10nTables` | 多语言表集合（`TbLocalizedStrings`、`TbLocalizedAudio`、`TbLocalizedImages`）。`LubanHandler` 按语言各建一份，懒加载保证只装用到的那张表 |
| `Moirai.Atropos.ConfigTable.LubanSettings` | 编辑器设置（`FrameworkSettings`，面板「[框架]Luban 配置」）：配置表根目录、数据/代码导出路径 |
| `Moirai.Atropos.ConfigTable.Editor.LubanTools` | 转表菜单：`Tools/Config/Luban 转表 &X`、`Tools/Config/打开表格目录` |

## 架构：注册契约 + 能力接口

```
ConfigTableService（静态外观：能力协商，缺能力降级并只提示一次）
        │ IConfigTableService（容器注册键）
        ▼
配置表后端 ──► DefaultConfigTableBackend（兜底：不提供任何能力）
            └► LubanHandler（游戏侧）── IConfigTableLocalizationCapability / IConfigTableUIWindowCapability / IConfigTableSpriteCapability
                                    ▲                    ▲                          ▲
                          Localization 默认后端     UI 开窗（窗口地址）        资产（SpriteReference 的 Config 档）
```

- **门面与消费方只面向契约，不面向具体后端**：需要哪种能力就 `is` 哪个能力接口，后端换了生成方案只要仍实现该能力，消费方不用改
- **缺能力的三条降级口径**：外观 `LoadSpriteByID` / `GetUIWindowLocation` 返回 `null` 并提示一次；UI 开窗回退窗口自身配置的地址并提示一次；本地化按「数据未就绪」处理（引擎只报一次、按节流重试）。拿到带能力的后端后闸门复位
- **编辑器直读**：非播放态没有已注册的后端，`...ForEditor` 入口直读设置里配置的那份实例（不装进容器、不初始化）。它们在播放态读已注册的后端，行为与运行期一致

## 快速上手

```csharp
// 业务代码：直接访问生成的 Tables（静态、懒加载，首次访问自动读表）
if (LubanHandler.Tables.TbUIWindow.DataMap.TryGetValue("MainWindow", out var uiConfig))
{
    string prefabPath = uiConfig.DefaultRes;
}

// 框架层 API（经 ConfigTableService 外观转发，无需引用 GameProto 程序集）

// 1. 按 ID 异步加载图集 Sprite（TbSprite + TbSpriteAtlas 联查；后端缺能力时为 null）
Sprite icon = await ConfigTableService.LoadSpriteByID("icon_hero", cancellationToken: destroyToken);

// 2. 获取 UI 窗口资源路径（表内没有该窗口、或后端缺能力时为 null）
string location = ConfigTableService.GetUIWindowLocation("MainWindow");
```

## 自定义配置表后端

后端实现注册契约，并按自己能提供的能力挑着实现能力接口：

```csharp
[Serializable]
public sealed class JsonConfigBackend : ServiceBase, IConfigTableService, IConfigTableSpriteCapability
{
    public UniTask<Sprite> LoadSpriteByID(string id, CancellationToken cancellationToken) { ... }
}
```

在 `Tools/Framework Settings` 的「[服务]配置表设置」里把后端换成自定义类型（`[ProviderDropdown]` 下拉）。约定：

- **不实现的能力就是「没有」**：不要为了满足契约写「报错返回空」的方法——消费方按能力协商各自降级，缺能力只提示一次
- **多语言能力必须随表自报语言**：`GetLocalizationLanguageCodes()` 返回空即数据未就绪，本地化侧拒载并保持重试，不存在可回落的全局注册表；自报顺序即语言列序
- **取列返回 `null` 表示未就绪**（下次访问重试），空字典表示「已装载的空列」（不再重试）；缺译写成空字符串而不要省掉键
- **类型即持久化身份**：后端被设置资产以 `[SerializeReference]` 持有，改名、挪命名空间必须带 `[MovedFrom]`
- 编辑器脚本重载时自动安装：在游戏侧后端里加 `[DidReloadScripts]` 钩子调用 `ConfigTableServiceSettings.InjectConfigTableHandler<T>()`，设置里还是兜底后端时换成 `T`

## 配置与工作流

### 初始生成

1. 打开菜单 `Tools/Framework Settings`，选 `LubanSettings`（「[框架]Luban 配置」）
2. 点击「生成 Config 到指定目录」：将包内 `Templates~/Config`（含 `Excels` 示例表、`Luban` 可执行文件、`Templates` 生成模板、`Defines`）复制到所选目录；目录名不含 "Config" 时自动创建 Config 子目录，位于 Assets 内时自动追加 `~` 后缀避免 Unity 导入
3. 初次使用需先执行 build-luban 编译最新版 Luban，或将编译好的 Luban 导入配置目录的 `[Luban]` 文件夹

### 日常转表

- 菜单 `Tools/Config/Luban 转表`（菜单项标记快捷键 `Alt+X`）执行配置目录下的 `gen.bat`（OSX/Linux 为 `gen.sh`），生成数据到 `ClientDataOutPutPath`（默认 `Assets/AssetRaw/Default/Config/Table`）、代码到 `ClientCodeOutPutPath`（默认 `Assets/Scripts/GameProto`）
- 转表是**三趟串行**：常规表（语言无关，`luban.conf`）→ 多语言代码（`luban_l10n.conf`，各语言共用一份类）→ 按语言逐个导数据（同一 conf 加 `--variant default=<语言码>`，输出到 `Table/<语言码>/`）。一次进程只解析一版变体，所以有几种语言就跑几趟；顺序不能颠倒，常规趟的 bin saver 会把输出目录连同语言子目录一起清掉
- 入口只有 `gen.sh` 一份逻辑（bash 驱动），`gen.bat` 只是 Windows 启动器（找到 bash 后调 `gen.sh`）。参数：`gen.sh [client|server|all] [--format=bin|json] [--load=lazy|eager]`，无参数即客户端。服务端输出目录尚不存在时用 `all` 会把它一并建出来
- 两条生成路线由 `config.ini` 的 `DATA_FORMAT` 定缺省：`bin` = `-c cs-bin -d bin`（`ByteBuf`），`json` = `-c cs-simple-json -d json`（SimpleJSON 的 `JSONNode`）。运行期不需要改读表代码——路线与扩展名封在生成模板的装载入口 `FromByteSource` 里，`LubanHandler_Init` 只负责取字节。一次转表只出一条路线，两条路线写同一批文件名，换路线就整批重跑
- 加载类型由 `config.ini` 的 `LAZY_LOAD` 定缺省（`true`）：走 `Templates/Client_LazyLoad/<codeTarget>/tables.sbn`，`Tables` 构造期一张表都不读，首次访问某张表才装载并就地解引用；`false` / `--load=eager` 走 `Templates/Client_Eager/<codeTarget>/tables.sbn`（构造期加载全部表）。Luban **没有**任何"懒加载"开关或 xarg，这两套只能靠覆盖 `tables.sbn`；`--customTemplateDir` 按 code target 分目录找模板，所以 `cs-bin` 与 `cs-simple-json` 各需一份副本。两套模板都带框架装载入口 `FromByteSource`（运行期处理器只认它），缺一份时 `gen.sh` 直接失败，不再静默退回内置模板
- 支持的语言清单只在 `config.ini` 的 `L10N_LANGUAGES` 里写一次，`gen.sh` 由它派生变体声明 xml 与运行期常量 `L10nLanguages.cs`；新增语言还要在 `Excels/L10n/*.xlsx` 的子列头补 `<字段>@<语言码>`
- 菜单 `Tools/Config/打开表格目录` 直接打开配置工程
- 移动配置表目录后，在设置界面使用「重定向 Config 目录」重新指定；修改导出路径后点击「更新配置路径」，自动同步 `config.ini` 各键（含 `CODE_OUTPUT_PATH_L10N`、`L10N_LANG_LIST_CODE`）与 `Templates/LubanHandler_Init.cs` 中的 `CONFIG_PATH` 常量

### 生成产物

| 产物 | 说明 |
|------|------|
| `Gen/` 下的表代码 | 各表 Bean 与 `Tables` 集合；**不含多语言表**，语言无关的表按 key 存译文标识，逐语言重导没有意义 |
| `Gen/L10n/` 下的表代码 | 多语言表 Bean（单字段变体 bean）、各语言共用的类，以及 `L10nLanguages.cs`。多语言那趟与主趟**共用一个代码根**，`L10n/` 这一层是 Luban 按模块名建的——把该趟的输出目录直接设成 `Gen/L10n/` 会得到 `Gen/L10n/L10n/`。所以该趟必须关掉清理（`outputSaver.<codeTarget>.cleanUpOutputDir=0`，`codeTarget` 随路线为 `cs-bin` 或 `cs-simple-json`，否则主趟的 `Tables.cs`/`Test/`/`UI/` 会被当多余文件删掉），旧版残留交给主趟的递归清理，顺序仍是 常规 → 多语言 → 常量 |
| `Gen/L10nTables.cs` | 多语言表的 manager 类（无模块名，故落在代码根下、与 `Tables.cs` 同级）。`LubanHandler` 按语言各建一份（懒加载） |
| `Gen/Tables.cs` / `Gen/L10nTables.cs` 的 `FromByteSource` | 生成模板给出的框架装载入口：按「不含扩展名的数据文件名」取字节构造，路线与扩展名封在模板里，运行期处理器不再反射构造 |
| `Table/<语言码>/l10n_*.bytes` | 每种语言一份多语言数据，含全部键（缺译是空串） |
| `LubanHandler.cs` | 游戏侧后端：实现 `IConfigTableService` 与三个能力接口（按语言取列、窗口地址、Sprite 加载）并自动安装 |
| `LubanHandler_Init.cs` | 配置加载器：桥接 Luban 生成代码与资源系统（`Tables` 懒加载入口、按语言子目录装载多语言表） |
| `ExternalTypeUtil.cs` | Luban 扩展类型工具 |

## 注意事项

- 生成代码为转表产物，手动修改会在下次转表时被覆盖；定制逻辑应写在业务侧或修改 `Templates` 模板
- 懒加载把"表读不到"的报错时机从启动期推迟到首次访问：读不到时抛带完整路径的 `GameException`（`Config asset is missing or not loadable yet`），不留半初始化状态，下次访问照常重来；读表不再逐张打 Info 日志。排查时按访问顺序看，不要按转表顺序看
- 配置数据按 PRELOAD 预加载标签打包，运行时经 `AssetService` 加载，需确保资源系统已就绪。收集规则是递归的，`Table/<语言码>/` 同样继承 PRELOAD——按语言分份省下的是解析与词条常驻，资产字节仍在启动期全部解码；要连字节一起按语言走，需要先把这些子目录摘出 PRELOAD 并给按语言取列补异步实现
- 未安装游戏侧后端时由 `DefaultConfigTableBackend` 占位：它不提供任何能力，图标与窗口地址返回 `null`、[Localization](Localization.md) 按数据未就绪处理，各自只提示一次
- 修改 `m_ClientDataOutPutPath` / `m_ClientCodeOutPutPath` 后必须手动执行「更新配置路径」，否则 `config.ini` 仍指向旧目录
- 配置根目录位于 Assets 内时会自动加 `~` 后缀（如 `Assets/Config~`），Unity 不会导入该目录，转表脚本仍可正常访问

---
[« 返回文档索引](Index.md) · [主 README](../README.md) · [Localization](Localization.md)
