# Moirai Framework Plugins

![Branch](https://img.shields.io/badge/branch-plugin-2ea44f)
![Unity](https://img.shields.io/badge/Unity-2022.3%2B-000000?logo=unity&logoColor=white)
![Version](https://img.shields.io/badge/version-0.1.0-blue)
![License](https://img.shields.io/badge/license-MIT-green)

这是 `com.moirai.framework` 的 `plugin` 分支，与 `master`、`installer` 无共同历史，只作插件目录（catalog）分发通道，由框架内的**包管理器**窗口消费。

## 目录

- [目录形状](#目录形状)
- [当前插件清单](#当前插件清单)
- [插件作者必须遵守](#插件作者必须遵守)
- [清单字段](#清单字段)
- [安装与卸载的落盘约定](#安装与卸载的落盘约定)

## 目录形状

```
com.moirai.framework.plugin/
├── package.json              # 分支自身的包元数据，只给包管理器读校验
├── README.md / AGENTS.md
└── <id>/ 或 <id>~/          # 一个插件一个顶层目录，扁平不嵌套；~ 写法见下
    ├── <id>.plugin.json      # 该插件的清单，只给包管理器解析
    ├── *.asmdef              # 必需，见下
    └── ...
```

顶层目录一律扁平，按 `<id>` 命名，或写成带一个尾 `~` 的 `<id>~/`；**不**再套功能层级。`~` 写法给引擎版本专用的魔改包用——Unity 对 `~` 结尾的目录视而不见，分支被整条检出成嵌入包时它不参与编译；包管理器照常发现与安装，落点仍是 `Packages/<分支包名>.<id>/`。`<id>/` 与 `<id>~/` 不得同时在场（同 id 多目录判冲突）。功能归类写在清单的 `function` 字段里，由窗口在菜单树上分组。
特例：`pipeline`（目录 `pipeline~/`）是 vendored 进来的官方 Unity Pipeline 全包，保留其自带的 `package.json`、多级子目录结构与 `Unity.Pipeline.*` 装配名。

## 当前插件清单

除 `pipeline`（vendored 自官方 `com.unity.pipeline`）外，其余各支自 `com.moirai.framework` 迁出或新写：迁出支类型名与命名空间逐字不变，框架侧只留默认/内置后端；`uitk`/`fairygui` 为 UI 后端插件新写（框架只带 UGUI 内置后端）。装好插件后在对应 settings 的 Provider 下拉里重选后端。

下表按清单的 `function` 字段分组，覆盖全部 20 个插件目录：

| 分组 | 插件 id | 程序集 | 宏 | UPM 依赖 | 停止提供（`maxUnityVersion`） |
|---|---|---|---|---|---|
| 字符串 | `newtonsoft-json` | `Moirai.Plugin.NewtonsoftJson` | `NEWTONSOFT_JSON_INSTALLED`（自动） | com.unity.nuget.newtonsoft-json 3.2.2 | — |
| 字符串 | `zstring` | `Moirai.Plugin.ZString` | `ZSTRING_INSTALLED`（自动） | com.cysharp.zstring 2.6.0 | — |
| 存档 | `memorypack` | `Moirai.Plugin.MemoryPack` | `MEMORYPACK_INSTALLED`（手写） | — | — |
| 存档 | `messagepack` | `Moirai.Plugin.MessagePack` | `MESSAGEPACK_INSTALLED`（手写） | — | — |
| 存档 | `protobuf` | `Moirai.Plugin.Protobuf` | `PROTOBUF_INSTALLED`（手写） | — | — |
| 存档 | `unity-cloud-save` | `Moirai.Plugin.UnityCloudSave` | `UNITY_CLOUD_SAVE_INSTALLED`（自动） | — | — |
| 对象 | `photon-fusion` | `Moirai.Plugin.PhotonFusion` | `FUSION2`（手写） | — | — |
| 日志 | `serilog` | `Moirai.Plugin.Serilog` | `SERILOG_INSTALLED`（手写） | — | — |
| 日志 | `unity-logging` | `Moirai.Plugin.UnityLogging` | `UNITY_LOGGING_INSTALLED`（自动） | com.unity.logging 1.3.10 | `6000.3.0`（Unity 6.3 起停供） |
| 日志 | `zlogger` | `Moirai.Plugin.ZLogger` | `ZLOGGER_INSTALLED`（自动） | com.cysharp.zlogger 2.5.10 | — |
| 补间 | `litmotion` | `Moirai.Plugin.LitMotion` | `LITMOTION_INSTALLED`（自动） | com.annulusgames.lit-motion 1.0.0、com.cysharp.unitask 2.5.11 | — |
| 补间 | `primetween` | `Moirai.Plugin.PrimeTween` | `PRIME_TWEEN_INSTALLED`（手写） | com.kyrylokuzyk.primetween 1.4.11 | — |
| 资源 | `addressables` | `Moirai.Plugin.Addressables` | `ADDRESSABLES_INSTALLED`（自动） | com.unity.addressables 2.10.3 | — |
| UI | `uitk` | `Moirai.Atropos.UI.UITK` | — | — | — |
| UI | `fairygui` | `Moirai.Atropos.UI.FairyGUI` | — | — | — |
| 音频 | `fmod` | `Moirai.Plugin.Fmod` | `FMOD_INSTALLED`（手写） | — | — |
| 音频 | `wwise` | `Moirai.Plugin.Wwise` | `WWISE_INSTALLED`（手写） | — | — |
| 网络 | `network-udp` | `Moirai.Plugin.NetworkUdp` | — | — | — |
| 网络 | `network-websocket` | `Moirai.Plugin.NetworkWebSocket` | — | — | — |
| AI 辅助 | `pipeline` | `Unity.Pipeline.*`（5 个装配） | — | com.unity.nuget.mono-cecil 1.11.6、com.unity.nuget.newtonsoft-json 3.0.2 | `6000.0.0`（Unity 6.x 整批拒装，改用官方注册表同名包） |

「手写宏」那几支的依赖来自 NuGetForUnity 或厂商 SDK（不在 UPM 里），前置逐步写在各自清单的 `description`；`primetween` 是唯一的例外——它的包在 UPM 里，宏却必须手写在工程侧：插件目录里那份经 `.asmref` 编进第三方 `PrimeTween.Runtime` 的扩展看不见插件 asmdef 的 versionDefines，只有工程级宏能同时喂到两边；
宏没定义时后端整文件被预处理裁掉，下拉里就不会出现它。

音频两支（`fmod`/`wwise`）的 `.asmdef` 只引框架：装上 FMOD / Wwise 集成后还要把它们的程序集（如 `FMODUnity`、`Ak.*`）加进 `references`，
本目录无法读到那些装配的 GUID，所以没有预先写死。

## 插件作者必须遵守

1. **每个插件自带 `.asmdef`。** Unity 要求包内脚本关联程序集定义，缺失的脚本会静默不参与编译——不会报错，只会"功能不存在"。包管理器只校验并拒绝安装，不代为生成。
2. **程序集名全局唯一。** 建议 `Moirai.Plugin.<Id>`。同名程序集在别的装配里平时完全隐形，只有同时引用双方的装配（通常是测试集）才报 CS0433。
3. **插件目录内不要放 `package.json`。** 分支根那一份只给包管理器读校验；插件目录里再放一份会与安装时生成的那份冲突。清单文件名固定为 `<id>.plugin.json`，安装时工具会在 `Packages/<分支包名>.<id>/package.json` 生成供 Unity 识别的嵌入包清单。
4. **`.meta` 与源文件一起提交。** GUID 由 `.meta` 携带，缺了会在别人机器上重新生成，序列化引用随即断链。
5. **`minUnityVersion` 与 `minFrameworkVersion` 会被真比较**，任一不满足即拒绝安装；**`versionOperator` 会被真解析**，只认 `>=`、`>`、`=`、`<=`、`<`。
6. **上限 `maxUnityVersion` / `maxFrameworkVersion` 可写可空**：留空=无限制，写了就是"不再提供的第一个版本"，区间按 `[min, max)` 判（等于上限即已停止提供）。版本号一律写**编辑器内部号**（Unity 6.3 = `6000.3.0`）。上限不高于地板属空区间，整条清单判非。给"有生命周期的插件"用：官方弃用的包自己声明停止的那一档，不必让框架去记。
7. **要 NuGet 包就把安装前置写进 `description`。** `upmDependencies` 只覆盖 UPM 包（写进工程 `manifest.json`）；`ZLogger.dll` 这类来自 NuGet 的依赖，得让使用者先用 NuGetForUnity 装好——这一步写进 `description`，窗口详情面的说明框会原样展示。

## 清单字段

```json
{
    "id": "blackboard",
    "name": "Blackboard",
    "function": "Data",
    "description": "……",
    "author": "……",
    "version": "0.1.0",
    "minUnityVersion": "2022.3.0",
    "minFrameworkVersion": "1.1.0",
    "tags": [ "MOIRAI_BLACKBOARD" ],
    "dependencies": [ { "id": "system-extensions", "version": "1.0.0", "versionOperator": ">=" } ],
    "upmDependencies": [ { "id": "com.cysharp.unitask", "version": "2.5.11" } ]
}
```

| 字段 | 含义 | 约束 |
|---|---|---|
| `id` | 插件标识，同时是宿主目录名（可带一个尾 `~`） | `[a-z0-9._-]+`，全分支唯一；`<id>/` 与 `<id>~/` 不得同时在场 |
| `name` | 显示名 | — |
| `function` | 窗口菜单树的分组名 | 仅作分类，不参与路径 |
| `description` | 说明，**安装前置也写这里** | 窗口详情面原样展示（折行） |
| `author` | 作者 | — |
| `version` | 插件版本 | 语义化三段，`x.y.z` |
| `minUnityVersion` | 最低 Unity 版本 | 与当前编辑器比较，不满足拒绝安装 |
| `minFrameworkVersion` | 最低框架版本 | 与当前 `com.moirai.framework` 包版本比较，不满足拒绝安装（与 `minUnityVersion` 同款硬性要求） |
| `maxUnityVersion` | Unity 侧不再提供的第一个版本 | 可空=无限制；`[min, max)` 半开，等于上限即已停止提供。例：`unity-logging` 写 `6000.3.0`（官方弃用公告：com.unity.logging 在 Unity 6.2 之后不再支持，6.3 = 内部号 6000.3 起停） |
| `maxFrameworkVersion` | 框架侧不再提供的第一个版本 | 可空=无限制；不高于 `minFrameworkVersion` 时空区间，整条清单判非 |
| `tags` | 脚本宏 | 安装时添加、卸载时移除，成对 |
| `dependencies` | 指向同分支其它插件 `id` | 传递解析，按拓扑序安装；缺失即中止 |
| `upmDependencies` | 外部 UPM 包 | 写进**工程的** `Packages/manifest.json`，不写进分支根 `package.json` |

## 安装与卸载的落盘约定

- 刷新 = 在工程 `Library/<分支包名>/` 建检出并扫描，清单结果只缓存进 `Library/MoiraiPackageManager/MoiraiFrameworkPackage.cache.json` 的 `catalogCache`；`ProjectSettings/MoiraiFrameworkPackage.json` 只留设置与已装账本，未勾选的插件内容不落盘、不下载。
- 安装 = 只把勾选的插件目录（`<id>/` 或 `<id>~/`）从检出复制到工程 `Packages/<分支包名>.<id>/`，并生成一份最小 `package.json` 供 Unity 当嵌入包加载。
- 已装状态与 UPM 依赖归属记在 `ProjectSettings/MoiraiFrameworkPackage.json`。
- 用户手工加进 `manifest.json` 的同名依赖条目，包管理器不覆盖也不删除；共享依赖按引用计数回收，仅在最后一个使用者卸载且条目属自己写入时才移除。
- 卸载某个仍被在场插件依赖的包，会在弹窗里先问。
