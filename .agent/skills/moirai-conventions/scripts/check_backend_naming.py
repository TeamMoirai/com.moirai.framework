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

# A12 存量债务：以 Handle 结尾但不是 struct 的类型（Phase 4 迁移后清空）。
# 新类型命中即判红；存量只警告。
HANDLE_NON_STRUCT_DEBT = {"AssetSceneHandle"}

# A13 存量债务：无 E 前缀的 public enum（Phase 5 迁移后清空）。
ENUM_PREFIX_DEBT = {
    "ConditionType", "VisibilityType", "Option", "InformationType", "ColoringMode",
    "TaskStatus", "DebuggerActiveWindowType", "InputDeviceType", "ProcedureTransitionKind",
    "SaveError", "TimerPhase", "BindingMode", "UIInputDirection",
}

# A14 存量债务：internal/private 静态非 const 字段缺 s_ 前缀（Phase 5 迁移后清空）。
STATIC_PREFIX_DEBT = {
    "maxDepth", "t_Buffer", "EnablePollSampling", "LowMemorySubscribed", "Instance",
    "_ducked", "_beforeDuck", "DeviceNames", "DefaultLanguage", "EmptyProcedures",
    "Shared", "HasAttribute", "Key", "Version", "Backend", "IsMigrationAware", "Default",
}

# A16 存量债务：文件名与主类型名不一致（Phase 5 迁移后清空）。
FILE_NAME_DEBT = {
    "Runtime/Foundation/Extensions/TypeExtensions.cs",
    "Runtime/Services/Asset/Attributes/PackageDropdownAttribute.cs",
    "Runtime/Services/Asset/Backend/YooAsset/YooAssetServices.cs",
    "Runtime/Services/Asset/Backend/YooAsset/AlipayFileSystem/AlipayFileSystem.cs",
    "Runtime/Services/Asset/Backend/YooAsset/KuaiShouFileSystem/KuaiShouFileSystem.cs",
    "Runtime/Services/Asset/Backend/YooAsset/OppoFileSystem/OppoFileSystem.cs",
    "Runtime/Services/Asset/Backend/YooAsset/TaptapFileSystem/TaptapFileSystem.cs",
    "Runtime/Services/Asset/Backend/YooAsset/TiktokFileSystem/TiktokFileSystem.cs",
    "Runtime/Services/Asset/Backend/YooAsset/VivoFileSystem/VivoFileSystem.cs",
    "Runtime/Services/Asset/Backend/YooAsset/WechatFileSystem/WechatFileSystem.cs",
    "Runtime/Services/Asset/Backend/YooAsset/GooglePlayFileSystem/GooglePlayFileSystem.cs",
    "Runtime/Services/Asset/Models/AssetReferenceT.cs",
    "Runtime/Services/Localization/LocalizationServiceDebuggerWindow.cs",
}

# A15：生成器发射的成员名不得含 Handler（Phase 1 迁移后清空）。
GENERATOR_SOURCE_REL = "SourceGenerators/Source~/ProviderHandlerHost/ProviderHandlerHostGenerator.cs"
GENERATOR_HANDLER_TOKENS = (
    "RequireHandler", "WarmHandler", "Internal_PeekHandler", "Internal_UseHandler",
    "InvalidateHandler", "CreateDefaultHandler", "GetHandlerFromSettings", "s_Handler",
    "AssignHandler", "ResolveHandler",
)

# A12/A13/A14 豁免：嵌套在 Attribute 内的枚举、单例 Instance、线程静态 t_ 前缀
ENUM_PREFIX_EXEMPT_CONTAINERS = {"ConditionAttribute", "InformationAttribute", "ColorExtensions"}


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


ENUM_DECL_RE = re.compile(
    r"^([ \t]*)(public|internal|private|protected)?\s*"
    r"(?:(?:sealed|abstract|static|partial|readonly)\s+)*"
    r"enum\s+(\w+)\b",
)
CLASS_DECL_RE = re.compile(
    r"^([ \t]*)(?:(?:public|internal|private|protected)\s+)?"
    r"(?:(?:sealed|abstract|static|partial|readonly|ref|unsafe)\s+)*"
    r"(?:class|struct|interface|record)\s+(\w+)\b",
)
SETTINGS_SLOT_RE = re.compile(
    r"\[SerializeReference\][^\n]*?\b(?:private|internal|protected)\s+[\w<>\[\],.?]+\s+(m_\w+)\s*(?:=|;)",
)
STATIC_FIELD_RE = re.compile(
    r"^(public|internal|private|protected)\s+((?:static\s+|readonly\s+|volatile\s+|new\s+)*)"
    r"([\w<>\[\],.?]+)\s+(\w+)\s*(=(?!>)|;)"
)


def _nested_enum_enclosing_class(text, line_index):
    """按缩进/花括号粗略判断枚举所在的外层 class 名；顶层返回空串。"""
    lines = text.splitlines()
    enclosing = []
    depth = 0
    for i, line in enumerate(lines):
        if i == line_index:
            return enclosing[-1] if enclosing else ""
        stripped = line.strip()
        if stripped.startswith("//") or stripped.startswith("*") or stripped.startswith("///"):
            continue
        cls = CLASS_DECL_RE.match(line)
        if cls and "{" in line:
            enclosing.append((depth, cls.group(2)))
        depth += line.count("{") - line.count("}")
        while enclosing and depth <= enclosing[-1][0]:
            enclosing.pop()
    return ""


def check_extra(root, types, settings_texts):
    """A11–A16 命名守卫；返回 (violations, warnings)。存量债务按 warnings 列示、不判红。"""
    violations = []
    warnings = []

    # A11：settings 的 [SerializeReference] 字段名不得以 Handler 结尾
    for relative, text in settings_texts:
        for match in SETTINGS_SLOT_RE.finditer(text):
            field_name = match.group(1)
            if field_name.endswith("Handler") or field_name.endswith("Handlers"):
                violations.append(("A11", field_name, relative,
                                   "配置槽字段仍以 Handler 结尾，应为 m_<Xxx>Backend"))

    # A12：Handle 结尾类型必须是 struct（嵌套同名槽位类 MemoryPoolRegistry.MemoryPoolHandle 记存量债务）
    for item in types:
        name, kind = item["name"], item["kind"]
        if name.endswith("Handle") and kind != "struct":
            if name in HANDLE_NON_STRUCT_DEBT or item["file"].endswith("MemoryPoolRegistry.cs"):
                warnings.append(("A12", name, item["file"], "存量非 struct 句柄（待 Phase 4 迁移）"))
            else:
                violations.append(("A12", name, item["file"], "以 Handle 结尾的类型必须是 struct"))

    # A13：public enum 以 E 开头
    sources = iter_sources(root) or []
    for relative, absolute in sources:
        try:
            with open(absolute, "r", encoding="utf-8-sig") as handle:
                text = handle.read()
        except (OSError, UnicodeDecodeError):
            continue
        lines = text.splitlines()
        for i, line in enumerate(lines):
            match = ENUM_DECL_RE.match(line)
            if not match:
                continue
            visibility = match.group(2) or "internal"
            name = match.group(3)
            if visibility != "public" or name.startswith("E"):
                continue
            enclosing = _nested_enum_enclosing_class(text, i)
            if enclosing in ENUM_PREFIX_EXEMPT_CONTAINERS:
                continue
            if name in ENUM_PREFIX_DEBT:
                warnings.append(("A13", name, relative, "存量无 E 前缀 public enum（待 Phase 5 迁移）"))
            else:
                violations.append(("A13", name, relative, "public enum 应以 E 开头"))

    # A14：internal/private 静态非 const 字段以 s_ 开头
    for relative, absolute in sources:
        try:
            with open(absolute, "r", encoding="utf-8-sig") as handle:
                text = handle.read()
        except (OSError, UnicodeDecodeError):
            continue
        for line in text.splitlines():
            stripped = line.strip()
            if stripped.startswith("//") or stripped.startswith("*"):
                continue
            if "const " in line or "=>" in stripped or "{ get" in stripped:
                continue
            match = STATIC_FIELD_RE.match(stripped)
            if not match:
                continue
            visibility, mods, _typ, name = match.group(1), match.group(2), match.group(3), match.group(4)
            if visibility not in ("private", "internal", "protected"):
                continue
            if "static" not in mods:
                continue
            if name.startswith("s_") or re.fullmatch(r"[A-Z0-9_]+", name):
                continue
            if name in STATIC_PREFIX_DEBT:
                warnings.append(("A14", name, relative, "存量静态字段缺 s_ 前缀（待 Phase 5 迁移）"))
            else:
                violations.append(("A14", name, relative, "internal/private 静态字段应以 s_ 开头"))

    # A15：生成器发射成员名不得含 Handler
    gen_path = os.path.join(root, GENERATOR_SOURCE_REL)
    if os.path.isfile(gen_path):
        try:
            with open(gen_path, "r", encoding="utf-8-sig") as handle:
                gen_text = handle.read()
        except (OSError, UnicodeDecodeError):
            gen_text = ""
        for token in GENERATOR_HANDLER_TOKENS:
            if token in gen_text:
                violations.append(("A15", token, GENERATOR_SOURCE_REL,
                                   "源生成器仍发射 Handler 词成员名，应改为 Backend 词"))

    # A16：文件名与主类型名一致（单类型文件；partial 拆分文件除外）
    for relative, absolute in sources:
        stem = os.path.splitext(os.path.basename(relative))[0]
        try:
            with open(absolute, "r", encoding="utf-8-sig") as handle:
                text = handle.read()
        except (OSError, UnicodeDecodeError):
            continue
        names = re.findall(r"\b(?:class|struct|interface|enum|record)\s+(\w+)", text)
        distinct = sorted(set(names))
        if len(distinct) != 1:
            continue
        type_name = distinct[0]
        if type_name == stem or stem.startswith(type_name + "."):
            continue
        if relative in FILE_NAME_DEBT:
            warnings.append(("A16", type_name, relative, "存量文件名与类型名不一致（待 Phase 5 迁移）"))
        else:
            violations.append(("A16", type_name, relative,
                               "文件名 {} 与主类型名 {} 不一致".format(stem, type_name)))

    return violations, warnings


def main():
    parser = argparse.ArgumentParser(description="检查可替换后端命名规范 A1–A16")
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
    extra_violations, warnings = check_extra(root, types, settings_texts)
    violations.extend(extra_violations)

    print("可替换后端命名守卫：扫描 {} 个类型声明，基线 {} 项，存量债务警告 {} 项".format(
        len(types), len(baseline), len(warnings)))
    if warnings:
        for rule, name, file, reason in warnings:
            print("  [warn {}] {} @ {} — {}".format(rule, name, file, reason))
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
