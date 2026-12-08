#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""按冻结的角色映射批量改名（推进方案 P2/P3）。

安全设计：
- 默认 dry-run，只打印将改动的文件与次数；--apply 才写盘。
- 只改 framework 包内的 .cs / .md 文件，绝不触碰 Client 其他包。
- 全标识符边界替换（RE_BOUNDARY），不做子串替换。
- 每批改名后必须跑 verify_compile.sh + check_backend_naming.py。

用法：
    python apply_backend_rename.py --map <mapping.json>            # dry-run
    python apply_backend_rename.py --map <mapping.json> --apply    # 写盘
"""

import argparse
import io
import json
import os
import re

EXCLUDED_DIRS = (
    "obj", "bin", ".git", "Library", "Temp", "Build",
    # 历史记录与第三方工具缓存：改名会篡改历史，不参与批量替换
    ".superpowers", ".qoder", ".zcode", "docs",
)
EXCLUDED_FILES = (
    "CHANGELOG.md",              # 变更历史按净结果人工维护
    "BackendNamingInventory.md",  # 历史盘点文档已清理，防止外部副本被批量改写
)
TEXT_EXTENSIONS = (".cs", ".md")


def iter_text_files(root):
    """遍历包内文本文件；跳过构建产物与二进制目录。"""
    found = []
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in EXCLUDED_DIRS]
        for filename in filenames:
            if filename in EXCLUDED_FILES:
                continue
            if filename.endswith(TEXT_EXTENSIONS):
                absolute = os.path.join(dirpath, filename)
                found.append(absolute)
    return sorted(found)


def identifier_pattern(old):
    """全标识符边界：旧名前后不能是字母/数字/下划线。"""
    return re.compile(r"(?<![A-Za-z0-9_])" + re.escape(old) + r"(?![A-Za-z0-9_])")


def load_mapping(path):
    """读取映射文件：{"OldName": "NewName", ...}。"""
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        data = json.load(handle)
    if not isinstance(data, dict) or not data:
        raise ValueError("映射文件必须是非空 JSON 对象")
    for old, new in data.items():
        if not re.fullmatch(r"[A-Za-z_]\w*", old) or not re.fullmatch(r"[A-Za-z_]\w*", new):
            raise ValueError("非法标识符映射: {} -> {}".format(old, new))
    return data


def preview(root, mapping):
    """返回 [(路径, 相对路径, 新文本, 替换统计)]。"""
    compiled = {old: identifier_pattern(old) for old in mapping}
    results = []
    for absolute in iter_text_files(root):
        try:
            with io.open(absolute, "r", encoding="utf-8-sig", newline="") as handle:
                text = handle.read()
        except (OSError, UnicodeDecodeError):
            continue
        new_text = text
        counts = {}
        for old, pattern in compiled.items():
            new_text, count = pattern.subn(mapping[old], new_text)
            if count:
                counts[old] = count
        if counts:
            results.append((absolute, os.path.relpath(absolute, root).replace("\\", "/"), new_text, counts))
    return results


def main():
    parser = argparse.ArgumentParser(description="按映射批量改名（默认 dry-run）")
    parser.add_argument("--map", required=True, help="映射 JSON 路径")
    parser.add_argument("--root", default=os.getcwd(), help="包根目录")
    parser.add_argument("--apply", action="store_true", help="实际写盘；默认只预览")
    args = parser.parse_args()

    root = os.path.abspath(args.root)
    mapping = load_mapping(os.path.abspath(args.map))
    results = preview(root, mapping)

    total_files = len(results)
    total_replacements = sum(sum(item[3].values()) for item in results)
    print("映射 {} 项；命中 {} 个文件，{} 处替换".format(len(mapping), total_files, total_replacements))
    for _absolute, relative, _new_text, counts in results:
        detail = ", ".join("{}×{}".format(name, count) for name, count in sorted(counts.items()))
        print("  {} : {}".format(relative, detail))

    if not args.apply:
        print("\n[dry-run] 未写盘。确认后加 --apply 执行。")
        return 0

    for absolute, _relative, new_text, _counts in results:
        with io.open(absolute, "w", encoding="utf-8", newline="") as handle:
            handle.write(new_text)
    print("\n[apply] 已写入 {} 个文件。请立即跑编译验证与命名守卫。".format(total_files))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
