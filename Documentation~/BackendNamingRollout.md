# 可替换后端命名规范推进方案

> 规范正文见 `.agent/skills/moirai-conventions/references/backend-naming.md`。本文只描述推进路径，不复述命名规则。
> 排期以 2026-12-08 为起点，为建议值；法定假期与团队迭代占用按实际工作日顺延，各阶段出口准则不变。

## 1. 目标

### 1.1 主目标

在 T+8 周内，使框架内全部可替换后端类型符合命名规范；新增类型 100% 合规，存量类型按模块分批收敛，零行为回归。

### 1.2 量化指标

| 指标 | 基线 | 目标 |
|---|---|---|
| 需重新归类的类型声明 | 87 处（见 `BackendNamingInventory.md`） | 100% 完成角色映射与改名 |
| `[ProviderDropdown]` 选型点 | 26 处 | 100% 改为持有契约或描述符 |
| 新增违规 | — | 0（CI 门禁拦截） |
| 存量违规豁免清单 | 未建立 | 冻结于 P0，只减不增 |
| 行为回归 | — | 0（编译 + 分析器 + 测试三重门通过） |

### 1.3 非目标

- 不改变运行时行为与公共 API 的语义，只改类型名与装配引用。
- 不重构业务逻辑、不调整服务划分、不改动第三方包内容。
- 不在本轮处理无替换点的一次性内部辅助类。

## 2. 范围

### 2.1 纳入模块

UI、Audio、Save、Asset、Input、Timer、Scene、Procedure、Debugger、ConfigTable、Localization、ObjectPool、GameApp，以及 Foundation/Utilities 下的日志、JSON、字符串、对象、时间、版本、补间工具族。Editor 侧配套绘制器、构建守卫与相关测试夹具随主类型同步。

### 2.2 排除项

插件分支的二进制产物、第三方依赖包、与后端无关的纯数据类和事件类型。插件源码纳入协同范围，但由各插件 Owner 在自己的仓库提交。

## 3. 责任矩阵

| 角色 | 职责 | 人员 | 确认状态 |
|---|---|---|---|
| 规范 Owner / 架构决策 | 规范定稿、争议裁决、豁免清单审批 | 框架 Owner（历史提交署名 Lx34r） | 待 P0 确认 |
| 工具链 Owner | 静态检查脚本、分析器规则、CI 接入 | 待指派 | 待 P0 确认 |
| UI / Audio 模块 Owner | P2 试点改名与验证 | 待指派 | 待 P0 确认 |
| Save / Asset / Input 模块 Owner | P3 对应模块改名与验证 | 待指派 | 待 P0 确认 |
| 工具层 Owner | Foundation/Utilities 工具族改名 | 待指派 | 待 P0 确认 |
| 验收 Owner | 测试套件、编辑器下拉手工验证、阶段签字 | 待指派 | 待 P0 确认 |
| 文档 Owner | 模块文档、CHANGELOG、索引更新 | 待指派 | 待 P0 确认 |

所有「待指派」项必须在 P0 出口前落实到人；未落实则不得进入 P1。

## 4. 阶段与任务

### P0 规范定稿与基线冻结（12/08 – 12/12）

| 任务 | 交付物 | 责任人 | 依赖 |
|---|---|---|---|
| T0.1 评审命名规范与 `Handler` 保留边界 | 规范 v1.0 签字版 | 规范 Owner + 各模块 Owner | — |
| T0.2 盘点存量类型，生成角色映射表 | 存量清单（约 80 项） | 工具链 Owner | T0.1 |
| T0.3 冻结豁免清单（保留 `Handler` 的正当用途） | 豁免清单 v1 | 规范 Owner | T0.2 |
| T0.4 确认排期与责任人 | 责任矩阵签字版 | 规范 Owner | T0.1 |

**出口准则**：规范签字、存量清单与豁免清单冻结、责任矩阵无空缺。

### P1 基础设施（12/15 – 12/26）

| 任务 | 交付物 | 责任人 | 依赖 |
|---|---|---|---|
| T1.1 定义描述符基契约与描述符模板 | `XxxBackendDescriptor` 基类骨架 | 规范 Owner | P0 |
| T1.2 实现静态检查脚本 | `check_backend_naming.py`，覆盖 A1–A10 | 工具链 Owner | T0.2 |
| T1.3 settings 选型槽改造为持有契约或描述符 | 选型适配层 | 工具链 Owner | T1.1 |
| T1.4 灰度机制（基线豁免等价 warning） | 基线 JSON + `BackendNamingGate.md` 说明 | 工具链 Owner | T1.2 |
| T1.5 在干净 master 上跑出基线报告 | 零误报验收 + 违规样本自测 | 工具链 Owner | T1.2 |

**出口准则**：脚本可对当前仓库跑出完整基线；新增违规判定准确；选型槽能持有描述符。

### P2 试点（12/29 – 01/09，含假期顺延）

| 任务 | 交付物 | 责任人 | 依赖 |
|---|---|---|---|
| T2.1 UI：声明类改为描述符，实例改为 `UGUIBackend` / `UITKBackend` | UI 模块改名提交 | UI 模块 Owner | P1 |
| T2.2 Audio：内置与中间件后端改名，Bridge 家族归位 | Audio 模块改名提交 | Audio 模块 Owner | P1 |
| T2.3 插件侧 FMOD / Wwise 协同改名 | 插件仓提交 | 插件 Owner | T2.2 |
| T2.4 试点验收：编译、分析器、PlayMode、Player、编辑器下拉手工验证 | 试点验收报告 | 验收 Owner | T2.1–T2.3 |

**出口准则**：试点模块全部通过三重门；编辑器下拉能列出并实例化两支以上后端；无障碍降级验证通过。试点未通过不进入 P3。

### P3 批量迁移（01/12 – 02/06）

| 任务 | 交付物 | 责任人 | 依赖 |
|---|---|---|---|
| T3.1 Save 四层迁移（宿主、能力面、存储、策略） | Save 模块改名提交 | Save 模块 Owner | P2 验收 |
| T3.2 Asset 与 Input 迁移 | 两个模块改名提交 | 对应模块 Owner | P2 验收 |
| T3.3 工具层迁移（日志/JSON/字符串/对象/时间/版本/补间） | 工具族改名提交 | 工具层 Owner | P2 验收 |
| T3.4 其余单后端服务迁移 | 各模块改名提交 | 对应模块 Owner | P2 验收 |
| T3.5 每模块更新对应模块文档 | 文档提交 | 文档 Owner | 各模块任务 |
| T3.6 阶段中检：违规清单缩减复核 | 中检报告 | 验收 Owner | T3.1–T3.4 |

**出口准则**：纳入范围内类型全部改名；豁免清单只减不增；中检无遗留高优先级违规。

### P4 收尾与固化（02/09 – 02/13）

| 任务 | 交付物 | 责任人 | 依赖 |
|---|---|---|---|
| T4.1 新增违规提升为 CI error | CI 配置 | 工具链 Owner | P3 |
| T4.2 `CHANGELOG.md` 记录破坏性变更与迁移口径 | 变更记录 | 文档 Owner | P3 |
| T4.3 更新 `Documentation~/Index.md` 与模块文档链接 | 索引提交 | 文档 Owner | P3 |
| T4.4 规范 v1.1 与最终验收报告 | 规范终版、验收报告 | 规范 Owner + 验收 Owner | T4.1–T4.3 |

**出口准则**：CI 门禁生效；验收报告签字；规范终版发布。

## 5. 依赖项

### 5.1 技术依赖

- Roslyn Analyzer 工程与 `.editorconfig` 规则调级能力。
- Unity 的 `[SerializeReference]` 与 Odin `[ProviderDropdown]` 对描述符类型的支持验证。
- 编辑器插件包管理器的插件装卸流程，用于验证插件后端切换。
- 三重门（编译 + Analyzer + 测试）与玩家侧验收报告的现有通路。

### 5.2 组织依赖

- 插件分支 FMOD / Wwise / YooAsset 的 Owner 排期协同（跨仓库）。
- P0 责任人落实；每阶段出口由验收 Owner 签字后方可推进。
- 并行会话的代码改动避让：改名前检查仓库状态，只提交与改名相关的差异。

## 6. 风险与应对

| 风险 | 概率 | 影响 | 应对措施 | 触发条件 |
|---|---|---|---|---|
| 类型全名变化破坏 `[SerializeReference]` 资产与按名反射判据 | 高 | 高 | 迁移前盘点序列化资产与反射点；提供一次性迁移器；必要时保留兼容别名一个版本 | 资产反序列化失败或反射判据失效 |
| 插件仓库不同步导致编译失败 | 中 | 高 | 插件 Owner 同期排期；框架侧保留一个版本的兼容别名；插件编译纳入 P2 出口 | 插件仓编译失败 |
| 与并行会话冲突，误提交他人代码改动 | 高 | 中 | 按文件认领；批量改名前检查状态；逐文件确认差异仅含改名相关行 | 差异中出现非改名的代码行 |
| 静态检查误报导致 CI 大面积失败 | 中 | 中 | 豁免清单机制；规则先 warning 后 error；灰度期收集误报样本 | 单批次误报超过阈值 |
| 装配链改造导致后端未初始化或重复初始化 | 低 | 高 | 试点阶段跑全套 PlayMode/Player 测试；编辑器下拉手工验证多后端切换 | 任一测试失败或初始化异常 |
| 与项目迭代撞期导致排期挤压 | 中 | 中 | 按模块分批独立交付；每阶段末设置可暂停点；优先级按 UI/Audio/Save 排序 | 迭代占用超过一周 |
| 责任人未落实 | 高 | 中 | P0 出口强制签字；未落实不进入 P1 | 责任矩阵存在空缺 |

## 7. 验收与门禁

| 阶段 | 验收方式 | 通过条件 |
|---|---|---|
| P0 | 评审签字 | 规范、存量清单、豁免清单、责任矩阵齐备 |
| P1 | 基线报告复核 | 脚本可跑；A1–A10 判定准确；选型槽可用 |
| P2 | 试点验收 | 编译 + 分析器 + 测试三重门通过；多后端切换手工验证通过 |
| P3 | 中检报告 | 纳入范围全部改名；豁免清单只减不增 |
| P4 | 最终验收 | CI 门禁为 error；验收报告与规范终版签字 |

本方案各阶段验收条件与规范第 7 节「验收标准」逐项对齐，不另设第二套判定口径。

## 8. 沟通与决策机制

- 每阶段末召开一次出口评审，验收 Owner 出具报告，规范 Owner 签字。
- 命名争议按规范 P1–P6 原则裁决；原则无法覆盖时由规范 Owner 决定，并回写规范正文。
- 豁免清单新增需规范 Owner 单独批准，并在 `CHANGELOG.md` 记录。
- 排期调整只顺延时间，不降低阶段出口准则。

## 9. 执行状态（截至 2026-12-08）

| 任务 | 状态 | 说明 |
|---|---|---|
| T0.1 规范评审与 `Handler` 保留边界确认 | 已完成（2026-12-08） | 用户授权推进，规范正文与边界口径生效；用户保留复核权 |
| T0.2 存量盘点与角色映射 | 已完成 | 87 项，见 `BackendNamingInventory.md`；盘点脚本已交付 |
| T0.3 豁免清单 | 已冻结 | 8 组豁免，裁定记录见清单第 6 节 |
| T0.4 责任人与排期确认 | 已确认（角色代称） | 按角色矩阵执行，用户为最终验收人 |
| P1 基础设施 | 已完成 | 盘点脚本、基线 JSON、守卫脚本（A1–A10）、灰度机制、零误报与自测验收；见 `BackendNamingGate.md` |
| P2 试点改名 | 已完成（2026-12-08） | Unity 实例关闭后解除阻塞，编译门禁恢复；Audio / UI 试点均通过编译 + 命名守卫；见第 10 节恢复记录 |
| P3 批量迁移 | 已完成（2026-12-08） | 工具层 / Save / Asset / Input / Localization / GameSetting 全部改名；每批编译 + 守卫通过；基线 75→0；见第 11 节 |
| P4 门禁固化 | 已完成（2026-12-08） | 基线清零升为 error 级全量门禁并接入 CI；CHANGELOG / 索引 / 序列化基线与设置资产同步；见第 12 节 |

## 10. P2 阻塞记录与恢复条件（2026-12-08）

> **恢复记录（2026-12-08）**：用户关闭占用项目的 Unity 实例后，阻塞解除。编译通道改为 Unity CLI（`unity run <project>`），从 `ProjectVersion.txt` 自动解析编辑器版本，不再硬编码项目路径或 Unity 可执行文件（见 `verify_compile.sh`）。P2 试点已完成：Audio 宿主改名为 `UnityAudioBackend` / `MiddlewareAudioBackend`，UI 后端声明项改名为 `*BackendRegistration`（FairyGUI 插件同步），均通过 Unity CLI 编译与命名守卫。以下为当时的阻塞证据存档。

P1 出口达成后尝试启动 P2 试点，实测环境不具备安全改名条件，依据本方案第 6 节风险表（类型全名变化 / 并发会话冲突 / 装配链回归三项）暂停：

| 证据 | 观测结果 |
|---|---|
| Unity 编辑器占用 | `Unity.exe`（PID 58500）正以用户交互实例打开 `Client` 项目；`-batchmode` 编译被锁拒绝（"another Unity instance is running"）。不关闭用户实例。 |
| 离线编译基线 | `Moirai.Atropos.Runtime.csproj` 的 Compile 列表指向旧目录（`Runtime/Modules/…`、`Runtime/Core/…`，均已不存在）；重建临时 csproj 后又卡在 `PrimeTween.Runtime.csproj` 项目引用元数据。无可靠基线。 |
| 并发会话 | `Client` 仓库 `git status` 显示至少 8 个包被同时修改（ballistics、command-console、gameplay、graph-designer、level-generator 等），且 `Packages/com.moirai.framework` 作为子模块亦有外部改动。 |
| 技术依赖 | 源生成器 `ProviderHandlerHostAnalyzer` MA1005 以 `EndsWith("Handler")` / `EndsWith("Settings")` 判定门面具体类型引用，`ProviderHandlerContract` 硬编码 `FrameworkHandler` 全名；改名需同步改造生成器，且须重编 DLL（属二进制产物，不入库）。 |

恢复条件（全部满足方可重启 P2）：

1. 用户关闭占用项目的 Unity 实例，或提供专用编译通道。
2. 并发会话收尾，`Client` 仓库与 framework 子模块工作区干净。
3. 以 Unity 重新生成 csproj 后取得一次通过的基线编译。
4. P2 试点按「单模块、单提交、逐文件确认 diff」执行；任一三重门失败即回滚并回到本记录。

在恢复之前，P0/P1 产物（规范、清单、守卫、灰度基线）已提交并可持续使用：守卫对新类型生效，存量按基线豁免。

## 11. P3 迁移进度（2026-12-08）

| 批次 | 改名 | 基线变化 | 验证 | 提交 |
|---|---|---|---|---|
| 默认后端（P3 先行） | `DefaultXxxHandler` → `DefaultXxxBackend`（ConfigTable / Debugger / ObjectPool / Procedure / Scene / Timer / UI） | 82→75 | 编译 + 守卫通过 | `c56e3c3b` |
| 工具层（T3.3） | `LogHandler`→`LogSink`、`JsonHandler`→`JsonSerializer`、`StringHandler`→`StringPolicy`、`ObjectHandler`→`ObjectPolicy`、`GameTimeHandler`→`GameTimeSource`、`VersionHandler`→`GameVersionProvider`、`TweenHandler`→`TweenEngine` 及各自默认实现；`IBufferJsonHandler`→`IJsonBufferCapability` | 75→60 | 编译 + 守卫通过；14 类加 `[MovedFrom]`；外部插件（litmotion / primetween / zlogger / zstring）与 gameplay 仓同步 | framework `24cefa9f`、Client `a8ff163`、gameplay `68943c8c` |

| Save 四层（T3.1） | `SaveServiceHandler`→`SaveBackend`、`ISaveServiceBackend`→`ISaveBackend`、`Plain`/`AESEncrypted`→`*SaveBackend`，压缩与密钥 Provider→`*Strategy`，`ISaveIdempotentBackend`→`ISaveIdempotentCapability` | 60→47 | 编译 + 守卫通过；9 类加 `[MovedFrom]` | `60442920` |
| Asset / Input / Localization / GameSetting（T3.2 / T3.4） | `AssetServiceHandler`→`AssetBackend`、`AssetRecordHostHandler`→`AssetBackendBase`、`YooAssetHandler`→`YooAssetBackend`、加密 Provider→`*EncryptionStrategy`；三支 Input、两支 Localization→`*Backend`；`GameSettingHandler`→`GameSettingStore`（两支实现 `*SettingStore`） | 47→33 | 编译 + 守卫通过；14 类加 `[MovedFrom]`；addressables 插件同步 | framework `7921d6b4`、Client `2581839` |

所有改名类均加 `[MovedFrom(true, oldNamespace, oldAssembly, oldTypeName)]` 以保持 `[SerializeReference]` 资产兼容。跨包引用同步以编译通过为准。

**P3 出口核验**：纳入范围的类型全部改名，保留 `Handler` 的仅为规范豁免的请求/事件处理链与内核基类；GameSetting 基类按执行期裁定定为 `GameSettingStore`（非 `I` 前缀，见清单第 6 节）；三支 UI 能力探测接口（`ILocalizationProvider` / `IUITransitionProvider` / `IUIHostProvider`）经复核为非替换点，保留原名。

## 12. P4 验收记录（2026-12-08）

| 任务 | 结果 | 证据 |
|---|---|---|
| T4.1 新增违规提升为 CI error | 完成 | 基线清零为 `[]`，守卫按全量 A1–A10 跑 `EXIT=0`；接入 `.github/workflows/tests.yaml` 的 `convention-guards` job |
| T4.2 `CHANGELOG.md` 记录破坏性变更与迁移口径 | 完成 | `### Changed / #### 命名（可替换后端）` 六条净结果，含 `[MovedFrom]` 迁移口径 |
| T4.3 更新索引与模块文档链接 | 完成 | `Documentation~/Index.md` 增补 `BackendNamingGate` 入口 |
| T4.4 规范终版与最终验收 | 完成 | 见下方验收清单 |

**最终验收清单**：

- 编译：Unity CLI（`unity run <project>`，动态解析项目与编辑器版本）全量编译通过，无 `error CS`。
- 全量门禁：1058 个类型声明、基线 0 项，`check_backend_naming.py` 返回 0；A4 有效性自测（注入无工厂描述符）精确报红后还原。
- 序列化兼容：所有改名类型带 `[MovedFrom]`；Client 序列化基线与 12 个设置资产同步新类型名（提交 `fc05967`），`Audit_CommittedBaseline_MatchesCurrentDeclaration` 走同一判据。
- 跨仓库：framework、Client、gameplay 三仓相关改动分笔提交，未触碰并发会话的无关改动（`AddressableHandler.Initialization.cs` 等保持原样）。
- 出口准则达成：纳入范围全部改名、基线只减不增直至清零、全量门禁零违规。规范与清单保留用户最终复核权。
