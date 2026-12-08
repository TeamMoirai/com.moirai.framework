# 可替换后端命名守卫

> 规范正文见 `.agent/skills/moirai-conventions/references/backend-naming.md`；推进路径见 `BackendNamingRollout.md`。
> 本文件说明 P1 交付的守卫脚本用法、灰度机制与验收结果。

## 1. 交付物

| 文件 | 作用 |
|---|---|
| `.agent/skills/moirai-conventions/scripts/inventory_backend_types.py` | 存量盘点（P0 / T0.2），产出类型清单 |
| `.agent/skills/moirai-conventions/scripts/backend_naming_baseline.json` | P0 冻结的 87 项存量基线 |
| `.agent/skills/moirai-conventions/scripts/check_backend_naming.py` | 命名守卫（P1 / T1.2），覆盖 A1–A10 |

## 2. 用法

```bash
python .agent/skills/moirai-conventions/scripts/check_backend_naming.py
```

退出码三档：

- `0`：判据跑过且无新增违规
- `1`：有新增违规，逐条点名（规则号 / 类型 / 文件 / 原因）
- `2`：量不出来（基线或源码不可读），**不等于合格**

## 3. 灰度机制

本守卫是 Python 静态脚本，不是 Roslyn 分析器；灰度通过**基线豁免**实现，与 `warning` 等价：

- 基线内的存量类型一律豁免，不计失败（P0 冻结时 87 项，随各批次改名逐步缩减）。
- 基线外的新增类型严格按 A1–A10 判定，命中即判红（等价 `error`）。
- **P4 已清空基线（`[]`），守卫升级为全量门禁**：所有类型按 A1–A10 判定，退出码 `1` 即 CI 失败。

CI 接入：`.github/workflows/tests.yaml` 的 `convention-guards` job 已加入 `Run backend-naming guard` 步骤，与层界/门面接缝守卫同批执行。

MA1005（`ProviderHandlerHostAnalyzer` 对门面内具体 Handler/Settings 引用的告警）是编译期分析器，与 Python 守卫独立；改名时按 `BackendNamingInventory.md` 6.1 节扩展其类型名白名单。

## 4. 判据覆盖与边界

| 规则 | 判定内容 | 覆盖方式 |
|---|---|---|
| A1 | 服务层新增后端实现以 `Backend` 结尾 | 静态：基列表含 `I*Service` 契约的实现类 |
| A2 / A10 | `Handler` 后缀仅用于请求处理链或豁免基类 | 静态：后缀 + 豁免集 |
| A3 | 主契约有对应描述符 | 静态：类型名配对 |
| A4 | 描述符声明 `Create(...)` 工厂 | 静态：文本存在性（运行期非空契约未覆盖） |
| A5 | 主契约名技术中立 | 静态：技术词表扫描 |
| A6 | 主契约不继承可选能力接口 | 静态：基列表扫描 |
| A7 | `Strategy` 不作为下拉候选 | 静态：settings 的 `[ProviderDropdown]` 上下文 |
| A8 | `BridgeNative` 由宏门控 | 静态：`#if` 存在性（宏生效范围未覆盖） |
| A9 | 选型槽持契约或描述符 | 静态：字段**类型**判定 |
| A10 | 豁免类型登记 | 静态：豁免集 |

未覆盖项（A4 运行期非空、A8 宏生效范围、序列化资产兼容、跨程序集与插件仓引用）由编译、测试与人工评审兜底，详见推进方案第 6 节风险表。

## 5. 验收记录（2026-12-08）

- 扫描 1058 个类型声明；灰度期基线 87 项，P4 清空为 0 项。
- **零误报**：全量门禁（空基线）下跑 `EXIT=0`。
- **有效性自测**：注入 `DefaultTimerHandlerProbe` 精确报出 A1；注入无工厂的 `ProbeXxxBackendDescriptor` 精确报出 A4；样本均还原，`git status` 无残留。
- 误报修复记录：初版将字段名误判为字段类型（A9）、internal 能力面契约误判为主契约（A3）、内核基类误判为服务后端（A1）；均按精确判据修正。P4 将 A4 从「描述符自带 `Create(`」放宽为「自带 `Create(` 或同模块 `*BackendFactory`/`*BackendRegistration` 提供工厂」，以匹配 UI 家族的工厂分拆形态（规范六角色模型），避免全量门禁下 5 项 UI 描述符误报。
