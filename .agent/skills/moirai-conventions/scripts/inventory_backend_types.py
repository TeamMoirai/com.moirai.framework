#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""可替换后端类型存量盘点（推进方案 P0 / T0.2）。

盘什么：`Runtime/**` 下顶层 `public`/`internal` 类型声明中，名字带后端相关后缀的类型。
产出什么：类型名、路径、可见性、种类、基类/接口线索、建议目标角色。

判据口径：只认顶层类型声明，嵌套类型不单独入集；后缀命中即列为候选，
不做行为判定——「是否真的是可替换点」由人工复核。建议角色是启发式映射，
不得直接作为改名依据；复核结论写入 `Documentation~/BackendNamingInventory.md`。

本脚本不修改任何源码，只读扫描。

退出码：
  0  盘点完成
  2  量不出来（目录取不到或源码读不动）——绝不等于「无存量」

用法：
    python .agent/skills/moirai-conventions/scripts/inventory_backend_types.py
    python .agent/skills/moirai-conventions/scripts/inventory_backend_types.py --root <包根> --format json
    python .agent/skills/moirai-conventions/scripts/inventory_backend_types.py --output <文件>
"""

import argparse
import json
import os
import re
import sys

EXIT_OK = 0
EXIT_CANNOT_MEASURE = 2

# 顶层类型声明：捕获 (可见性, 修饰符, 种类, 类型名, 尾部基类/接口线索)
TYPE_DECL_RE = re.compile(
    r"^[ \t]*(public|internal)\s+"
    r"((?:sealed|abstract|static|partial|readonly)\s+)*"
    r"(class|interface|struct|enum)\s+(\w+)\b([^\n{;]*)",
    re.MULTILINE,
)

# 命中即列为候选；未命中的类型不进清单（无替换点的辅助类由人工排除）
ROLE_SUFFIXES = (
    "Descriptor", "Backend", "Handler", "Provider", "Bridge",
    "Strategy", "Capability", "Engine",
)

EXCLUDED_DIRS = ("obj", "bin", ".git")

# 工具层后缀到功能名的映射建议（规范场景映射表）
UTILITY_SUGGESTIONS = {
    "LogHandler": "ILogSink",
    "DefaultLogHandler": "DefaultLogSink",
    "JsonHandler": "IJsonSerializer",
    "DefaultJsonHandler": "DefaultJsonSerializer",
    "IBufferJsonHandler": "IJsonBufferCapability（能力面）",
    "StringHandler": "IStringPolicy",
    "DefaultStringHandler": "DefaultStringPolicy",
    "ObjectHandler": "IObjectPolicy",
    "UnityObjectHandler": "UnityObjectPolicy",
    "GameTimeHandler": "IGameTimeSource",
    "DefaultGameTimeHandler": "DefaultGameTimeSource",
    "VersionHandler": "IGameVersionProvider",
    "DefaultVersionHandler": "DefaultGameVersionProvider",
    "TweenHandler": "ITweenEngine",
    "DefaultTweenHandler": "DefaultTweenEngine",
    "GameSettingHandler": "IGameSettingStore（基类，复核后定名）",
}

# 基类与回调接口：保留 Handler 后缀或不属于可替换点
BASES_AND_CALLBACKS = {
    "HandlerBase", "FrameworkHandler", "IUpdateHandler", "IFixedUpdateHandler",
    "ILateUpdateHandler", "IReactivePropertyHandler", "IUIListReorderHandler",
}


def iter_source_files(root):
    """遍历 Runtime 下全部 .cs 文件，返回 (相对路径, 绝对路径)；目录不存在返回 None。"""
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


def suggest_role(name, tail):
    """启发式建议角色；返回 (建议角色, 是否需人工复核)。"""
    if name in BASES_AND_CALLBACKS:
        return "保留 Handler（基类或回调契约）", True
    if name in UTILITY_SUGGESTIONS:
        return UTILITY_SUGGESTIONS[name], True
    # 枚举能力位与数据描述符不是「后端声明」，仅命中后缀不代表替换点
    if name.endswith("Capability"):
        if name.startswith("E"):
            return "能力位枚举（已合规，非接口）", True
        return "IXxxCapability（可选能力）", False
    if name.endswith("Descriptor"):
        if "Backend" not in name:
            return "非后端描述符（排除）", True
        return "XxxBackendDescriptor（声明）", False
    if name.endswith("Bridge"):
        return "IXxxBridge（SDK 适配）", False
    if name.endswith("Strategy"):
        return "XxxStrategy（内部算法）", False
    if name.endswith("Engine"):
        return "ITimerEngine 家族（按功能定名，复核）", True
    if name.endswith("Backend"):
        if name.startswith("I"):
            if "Idempotent" in name or "Capability" in name:
                return "IXxxCapability（能力标记，复核）", True
            return "IXxxBackend（主契约）", False
        return "TechXxxBackend（具体实现）", False
    if "BackendHandler" in name:
        return "XxxBackendDescriptor（纯声明，历史名）", True
    if name.endswith("Provider"):
        if "Compression" in name or "Key" in name:
            return "XxxStrategy（内部算法）", True
        return "待复核（可能非替换点）", True
    if name.endswith("Handler"):
        if name == "IBufferJsonHandler":
            return "IJsonCapability（能力面，复核）", True
        if name.startswith("Default"):
            return "DefaultXxxBackend（默认实现）", True
        if name.endswith("ServiceHandler"):
            return "IXxxBackend（宿主形态，需复核）", True
        return "TechXxxBackend（具体实现，需复核）", True
    return "待复核", True


def collect(root):
    """扫描并返回候选清单；无法测量返回 None。"""
    files = iter_source_files(root)
    if files is None:
        return None
    merged = {}
    for relative, absolute in files:
        try:
            with open(absolute, "r", encoding="utf-8-sig") as handle:
                text = handle.read()
        except (OSError, UnicodeDecodeError):
            return None
        for match in TYPE_DECL_RE.finditer(text):
            visibility, _modifiers, kind, name, tail = match.groups()
            if not any(name.endswith(suffix) for suffix in ROLE_SUFFIXES):
                continue
            role, needs_review = suggest_role(name, tail)
            if name in merged:
                merged[name]["extra_files"] += 1
                continue
            merged[name] = {
                "name": name,
                "file": relative,
                "visibility": visibility,
                "kind": kind,
                "base": " ".join(tail.split()),
                "suggestion": role,
                "review": "是" if needs_review else "否",
                "extra_files": 0,
            }
    entries = []
    for entry in merged.values():
        extra = entry.pop("extra_files")
        if extra:
            entry["file"] += "（另 {} 个 partial 文件）".format(extra)
        entries.append(entry)
    return sorted(entries, key=lambda item: (item["file"], item["name"]))


def render_markdown(entries):
    """渲染为 Markdown 表格。"""
    lines = [
        "| 类型 | 文件 | 可见性 | 种类 | 基类/接口线索 | 建议角色 | 需复核 |",
        "|---|---|---|---|---|---|---|",
    ]
    for item in entries:
        lines.append(
            "| `{name}` | `{file}` | {visibility} | {kind} | {base} | {suggestion} | {review} |".format(**item)
        )
    lines.append("")
    lines.append("合计：{} 项（需人工复核 {} 项）。".format(
        len(entries), sum(1 for item in entries if item["review"] == "是")))
    return "\n".join(lines)


def main():
    parser = argparse.ArgumentParser(description="盘点 Runtime 下可替换后端相关类型")
    parser.add_argument("--root", default=os.getcwd(), help="包根目录，默认当前工作目录")
    parser.add_argument("--format", choices=("markdown", "json"), default="markdown")
    parser.add_argument("--output", default=None, help="输出文件；不传则写 stdout")
    args = parser.parse_args()

    entries = collect(os.path.abspath(args.root))
    if entries is None:
        print("无法测量：Runtime 目录取不到或源码读不动", file=sys.stderr)
        return EXIT_CANNOT_MEASURE

    content = (json.dumps(entries, ensure_ascii=False, indent=2)
               if args.format == "json" else render_markdown(entries))
    if args.output:
        with open(args.output, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(content + "\n")
        print("已写入 {}（{} 项）".format(args.output, len(entries)))
    else:
        print(content)
    return EXIT_OK


if __name__ == "__main__":
    sys.exit(main())
