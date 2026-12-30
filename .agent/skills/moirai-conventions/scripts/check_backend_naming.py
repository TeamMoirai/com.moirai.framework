#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""可替换后端命名守卫（推进方案 P1 / T1.2，覆盖规范 A1–A10）。

判什么：Runtime 下可替换后端相关类型与 settings 选型槽是否符合
`.agent/skills/moirai-conventions/references/backend-naming.md` 的 A1–A10。

灰度口径：存量类型以 `backend_naming_baseline.json`（87 项，P0 冻结）为基线，
基线内的名字违规不计失败；基线外的新增违规判红。P4 后按推进方案把基线清空，
即可升级为全量门禁。

判据口径：静态文本判定，只报能确认的结构事实；无法判定的项明确列为「未覆盖」，
不伪装成通过。A4 的 Create 非空属运行期契约，本脚本只检声明存在性。

退出码：
  0  判据跑过且无新增违规
  1  有新增违规（逐条点名并给出位置）
  2  量不出来（目录/基线读不到）——绝不等于合格

用法：
    python .agent/skills/moirai-conventions/scripts/check_backend_naming.py
    python .agent/skills/moirai-conventions/scripts/check_backend_naming.py --root <包根>
"""

import argparse
import json
import os
import re
import sys

EXIT_PASS = 0
EXIT_VIOLATION = 1
EXIT_CANNOT_MEASURE = 2

BASELINE_REL = ".agent/skills/moirai-conventions/scripts/backend_naming_baseline.json"

TYPE_DECL_RE = re.compile(
    r"^[ \t]*(public|internal)\s+"
    r"((?:sealed|abstract|static|partial|readonly)\s+)*"
    r"(class|interface|struct|enum)\s+(\w+)\b([^\n{;]*)",
    re.MULTILINE,
)

# A5：主契约不得携带具体技术名
TECH_TOKENS = ("Unity", "Fmod", "Wwise", "YooAsset", "File", "Cloud", "PlayerPrefs")

# A10：保留 Handler 的正当用途（豁免清单）
EXEMPT_HANDLERS = {
    "HandlerBase", "FrameworkHandler", "IUpdateHandler", "IFixedUpdateHandler",
    "ILateUpdateHandler", "IUIListReorderHandler", "ITimerEngine",
}

# A1 豁免：实现窄接口的内部机制类，不是「服务后端」
INTERNAL_SERVICE_IMPLS = {
    "RemoteService", "UINavigationService", "UIDialogService",
    "UILoadingService", "UIToastService",
    # 编辑态无服务世界时的只读直读兜底：仅作为 GameApp.Asset 的哨兵实例，
    # 不经 settings 选型、不注册进容器，不是可替换后端。
    "EditorAssetDirectReadFallback",
}
EXEMPT_SUFFIXES = ("Descriptor", "Settings", "Attribute", "EventArgs", "Bridge")

ROLE_SUFFIXES = (
    "Descriptor", "Backend", "Handler", "Provider", "Bridge",
    "Strategy", "Capability", "Engine",
)

EXCLUDED_DIRS = ("obj", "bin", ".git")


def iter_sources(root):
    """返回 (相对路径, 绝对路径) 列表；Runtime 目录不存在返回 None。"""
    runtime_dir = os.path.join(root, "Runtime")
    if not os.path.isdir(runtime_dir):
        return None
    found = []
    for dirpath, dirnames, filenames in os.walk(runtime_dir):
        dirnames[:] = [d for d in dirnames if d not in EXCLUDED_DIRS]
        for filename in filenames:
            if filename.endswith(".cs"):
                absolute = os.path.join(dirpath, filename)
                found.append((os.path.relpath(absolute, root).replace("\\", "/"), absolute))
    return sorted(found)


def load_baseline(root):
    """读取 P0 冻结基线，返回类型名集合；读不到返回 None。"""
    path = os.path.join(root, BASELINE_REL)
    if not os.path.isfile(path):
        return None
    try:
        with open(path, "r", encoding="utf-8-sig") as handle:
            data = json.load(handle)
    except (OSError, ValueError):
        return None
    return {item["name"] for item in data if isinstance(item, dict) and "name" in item}


def scan(root):
    """扫描全部类型声明，返回 (类型列表, settings 文本列表)；读不来返回 None。"""
    sources = iter_sources(root)
    if sources is None:
        return None
    types = []
    settings_texts = []
    for relative, absolute in sources:
        try:
            with open(absolute, "r", encoding="utf-8-sig") as handle:
                text = handle.read()
        except (OSError, UnicodeDecodeError):
            return None
        if relative.endswith("Settings.cs"):
            settings_texts.append((relative, text))
        for match in TYPE_DECL_RE.finditer(text):
            visibility, _mods, kind, name, tail = match.groups()
            types.append({
                "name": name, "kind": kind, "visibility": visibility,
                "file": relative, "tail": " ".join(tail.split()), "text": text,
            })
    return types, settings_texts


def check(types, settings_texts, baseline):
    """返回违规列表 [(规则, 类型, 文件, 说明)]。

    灰度口径：P0 冻结基线内的类型一律豁免；只判新增。判据只报能确认的结构事实。
    """
    violations = []
    all_names = {item["name"] for item in types}
    contract_re = re.compile(r"\bI[A-Z]\w*Service\b")
    capability_markers = ("ServiceBackend", "Idempotent", "Capability")

    for item in types:
        name, kind, tail, relative = item["name"], item["kind"], item["tail"], item["file"]
        if name in baseline:
            continue

        # A2 / A10：Handler 后缀仅允许请求处理链或豁免基类
        if (name.endswith("Handler") and name not in EXEMPT_HANDLERS
                and not any(name.endswith(suffix) for suffix in EXEMPT_SUFFIXES)):
            violations.append(("A2/A10", name, relative,
                               "新增 Handler 后缀类型未列入豁免且非请求处理链"))

        # A1：服务层新增的后端实现必须以 Backend 结尾（精确匹配契约基类）
        if (kind == "class" and relative.startswith("Runtime/Services/")
                and name not in INTERNAL_SERVICE_IMPLS
                and contract_re.search(tail)
                and not (name.endswith("Backend") or name.endswith(EXEMPT_SUFFIXES))):
            violations.append(("A1", name, relative, "服务后端实现未以 Backend 结尾"))

        # A5 / A6：主契约名技术中立，且不继承可选能力接口
        if kind == "interface" and name.startswith("I") and name.endswith("Backend"):
            if any(marker in name for marker in capability_markers):
                continue  # internal 能力面契约，不是主契约
            for token in TECH_TOKENS:
                if token in name:
                    violations.append(("A5", name, relative,
                                       "主契约名含具体技术词 {}".format(token)))
            inherited = tail.split(":", 1)[1] if ":" in tail else ""
            if "Capability" in inherited:
                violations.append(("A6", name, relative, "主契约继承了可选能力接口"))

        # A8：Bridge 真实现需编译宏门控
        if kind == "class" and name.endswith("BridgeNative") and "#if" not in item["text"]:
            violations.append(("A8", name, relative, "BridgeNative 实现未见编译宏门控"))

    # A3：新增主契约需有同名描述符；能力面契约不参与此判据
    for item in types:
        name = item["name"]
        if name in baseline or item["kind"] != "interface":
            continue
        if not (name.startswith("I") and name.endswith("Backend")):
            continue
        if any(marker in name for marker in capability_markers):
            continue
        module = name[1:-len("Backend")]
        if not any(candidate.startswith(module) and candidate.endswith("Descriptor")
                   for candidate in all_names):
            violations.append(("A3", name, item["file"],
                               "未找到对应的 {}*Descriptor 声明".format(module)))

    # A4：新增描述符需有对应的 Create 工厂声明。
    # 规范六角色允许两种装配形态：① 描述符自带 Create(...）；② 工厂拆到同模块
    # 的 *BackendFactory / *BackendRegistration（如 UI 家族的 UGUIBackendFactory.Create
    # 与 UIBackendRegistration.CreateFactory）。两种都满足「描述符能产出契约实例」。
    factory_names = {
        item["name"] for item in types
        if item["name"].endswith(("BackendFactory", "BackendRegistration"))
        and ("Create(" in item["text"] or "CreateFactory(" in item["text"])
    }
    for item in types:
        name = item["name"]
        if name in baseline or not name.endswith("Descriptor") or "Backend" not in name:
            continue
        if "Create(" in item["text"]:
            continue
        stem = name[:-len("Descriptor")]  # 例如 UGUIBackendDescriptor -> UGUIBackend
        if any(factory.startswith(stem) for factory in factory_names):
            continue
        violations.append(("A4", name, item["file"],
                           "描述符既无 Create(...)，也无同模块 *BackendFactory/*Registration 工厂"))

    # A7：Strategy 类型不得作为 settings 下拉候选
    for relative, text in settings_texts:
        if "[ProviderDropdown]" not in text:
            continue
        for match in re.finditer(r"\b(\w+Strategy)\b", text):
            violations.append(("A7", match.group(1), relative,
                               "Strategy 类型出现在 settings 的下拉候选中"))

    # A9：选型槽字段的【类型】不得是新增具体实现类
    field_re = re.compile(
        r"\[SerializeReference\][^\n]*?\b(?:private|internal|protected)\s+(\w+)\s+(m_\w+|\w+)\s*=")
    for relative, text in settings_texts:
        for match in field_re.finditer(text):
            field_type, field_name = match.group(1), match.group(2)
            if field_type in baseline or field_type.startswith("I"):
                continue
            if field_type.endswith("Handler") or field_type.endswith("Backend"):
                violations.append(("A9", field_type, relative,
                                   "选型槽 {} 持有具体实现类，应持契约或描述符".format(field_name)))

    return violations


def main():
    parser = argparse.ArgumentParser(description="检查可替换后端命名规范 A1–A10")
    parser.add_argument("--root", default=os.getcwd(), help="包根目录")
    args = parser.parse_args()
    root = os.path.abspath(args.root)

    baseline = load_baseline(root)
    scan_result = scan(root)
    if baseline is None or scan_result is None:
        print("无法测量：基线文件或 Runtime 源码不可读", file=sys.stderr)
        return EXIT_CANNOT_MEASURE

    types, settings_texts = scan_result
    violations = check(types, settings_texts, baseline)

    print("可替换后端命名守卫：扫描 {} 个类型声明，基线 {} 项".format(len(types), len(baseline)))
    if not violations:
        print("通过：无新增违规（存量按 P0 基线豁免）")
        return EXIT_PASS

    print("发现 {} 项新增违规：".format(len(violations)))
    for rule, name, file, reason in violations:
        print("  [{}] {} @ {} — {}".format(rule, name, file, reason))
    print("注：A4 的运行期非空契约、A8 的宏生效范围需由编译与运行期验证覆盖。")
    return EXIT_VIOLATION


if __name__ == "__main__":
    sys.exit(main())
