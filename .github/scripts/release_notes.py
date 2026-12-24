#!/usr/bin/env python3
"""Release notes / CHANGELOG helper for build-release.yaml (pure functions + thin CLI)."""

import argparse
import datetime
import io
import re
import subprocess
import sys

SEMVER_RE = re.compile(
    r"^v?(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-([0-9A-Za-z]+(?:\.[0-9A-Za-z]+)*))?$"
)
UNRELEASED_RE = re.compile(r"(?m)^## \[Unreleased\][ \t]*$")
NEXT_H2_RE = re.compile(r"(?m)^## ")
BREAKING_MARK = "⚠"


def parse_semver(value):
    if not value or not isinstance(value, str):
        raise ValueError("version tag must be a non-empty SemVer string")
    m = SEMVER_RE.match(value.strip())
    if not m:
        raise ValueError(f"invalid SemVer version: {value!r} (expected X.Y.Z or vX.Y.Z[-pre])")
    major, minor, patch = (int(m.group(i)) for i in (1, 2, 3))
    pre = tuple(m.group(4).split(".")) if m.group(4) else None
    return major, minor, patch, pre


def compare_semver(a, b):
    va, vb = parse_semver(a), parse_semver(b)
    if va[:3] != vb[:3]:
        return 1 if va[:3] > vb[:3] else -1
    pa, pb = va[3], vb[3]
    if pa is None and pb is None:
        return 0
    if pa is None:
        return 1
    if pb is None:
        return -1
    for ia, ib in zip(pa, pb):
        if ia == ib:
            continue
        da, db = ia.isdigit(), ib.isdigit()
        if da and db:
            return 1 if int(ia) > int(ib) else -1
        if da != db:
            return -1 if da else 1
        return 1 if ia > ib else -1
    if len(pa) == len(pb):
        return 0
    return 1 if len(pa) > len(pb) else -1


def _norm(text):
    return text.replace("\r\n", "\n").replace("\r", "\n")


def split_unreleased(changelog_text):
    text = _norm(changelog_text)
    m = UNRELEASED_RE.search(text)
    if not m:
        raise ValueError("CHANGELOG.md 中找不到 `## [Unreleased]` 标题。")
    next_m = NEXT_H2_RE.search(text, m.end())
    body_end = next_m.start() if next_m else len(text)
    body = text[m.end():body_end].strip("\n").strip()
    if not body:
        raise ValueError("[Unreleased] 段是空的，这一版没有可发行的内容。")
    prefix = text[:m.start()].rstrip("\n")
    rest = text[body_end:].strip("\n") if next_m else ""
    return prefix, body, rest


def advance_changelog(changelog_text, version, date_iso=None):
    parse_semver(version)
    date_iso = date_iso or datetime.date.today().isoformat()
    prefix, body, rest = split_unreleased(changelog_text)
    version_clean = parse_semver_str(version)
    blocks = []
    if prefix:
        blocks.append(prefix)
    blocks.append("## [Unreleased]")
    blocks.append(f"## [{version_clean}] - {date_iso}\n\n{body}")
    if rest:
        blocks.append(rest)
    return "\n\n".join(blocks) + "\n"


def parse_semver_str(value):
    parse_semver(value)
    s = value.strip()
    return s[1:] if s.startswith("v") else s


def extract_summary_detail(body):
    m = re.search(r"(?m)^### ", body)
    if m:
        return body[:m.start()].strip(), body[m.start():].strip()
    return body.strip(), ""


def render_release_notes(tag, prev_tag, body, github_repo):
    version = parse_semver_str(tag)
    body = body.strip()
    if not body:
        raise ValueError("release notes body is empty")
    summary, detail = extract_summary_detail(body)
    out = []
    if prev_tag:
        out.append(
            f"> 相对 `{prev_tag}` 的净结果；逐条对比见 [{prev_tag}...{tag}]"
            f"(https://github.com/{github_repo}/compare/{prev_tag}...{tag})。\n>\n"
        )
    out.append(f"> 标记 {BREAKING_MARK} 的是破坏性变更。")
    if summary:
        out.append(summary)
    if detail:
        out.append("<details>\n  <summary>点击展开详细更新日志</summary>\n\n" + detail + "\n\n</details>")
    return version, "\n\n".join(out) + "\n", summary


def validate_release_policy(tag, latest, notes_body, allow_equal_latest=False):
    major = parse_semver(tag)[0]
    if latest:
        parse_semver(latest)
        cmp = compare_semver(tag, latest)
        if cmp < 0 or (cmp == 0 and not allow_equal_latest):
            op = ">" if not allow_equal_latest else ">="
            raise ValueError(f"版本 {tag} 必须 {op} 最新正式版本 {latest}（禁止打回退或重名正式版本）。")
        if BREAKING_MARK in notes_body and major <= parse_semver(latest)[0]:
            raise ValueError(
                f"检测到 {BREAKING_MARK} 破坏性变更，主版本号必须递增（当前输入 {tag}，最新正式版 {latest}）。"
            )


def local_tag_exists(tag):
    p = subprocess.run(
        ["git", "rev-parse", "-q", "--verify", f"refs/tags/{tag}"],
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        check=False,
    )
    return p.returncode == 0


def notes_match(expected, actual):
    return _norm(expected).strip() == _norm(actual).strip()


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_tag = sub.add_parser("validate-tag")
    p_tag.add_argument("--tag", required=True)

    p_render = sub.add_parser("render")
    p_render.add_argument("--tag", required=True)
    p_render.add_argument("--prev-tag", default="")
    p_render.add_argument("--latest", default="")
    p_render.add_argument("--date", default=None)
    p_render.add_argument("--github-repo", required=True)
    p_render.add_argument("--changelog-in", default="CHANGELOG.md")
    p_render.add_argument("--changelog-out", default="CHANGELOG.md")
    p_render.add_argument("--notes-out", required=True)
    p_render.add_argument("--summary-out", default="")
    p_render.add_argument("--allow-equal-latest", action="store_true")
    p_render.add_argument("--allow-existing-tag", action="store_true")

    p_verify = sub.add_parser("verify")
    p_verify.add_argument("--expected", required=True)
    p_verify.add_argument("--actual", required=True)

    args = parser.parse_args(argv)
    try:
        if args.cmd == "validate-tag":
            parse_semver(args.tag)
            print(parse_semver_str(args.tag))
            return 0

        if args.cmd == "render":
            with io.open(args.changelog_in, encoding="utf-8") as f:
                changelog = f.read()
            _, body, _ = split_unreleased(changelog)
            validate_release_policy(
                args.tag, args.latest, body, allow_equal_latest=args.allow_equal_latest
            )
            if not args.allow_existing_tag and local_tag_exists(args.tag):
                raise ValueError(f"git tag {args.tag} 已存在，拒绝重复发版。")
            version, notes, summary = render_release_notes(
                args.tag, args.prev_tag, body, args.github_repo
            )
            updated_changelog = advance_changelog(changelog, version, args.date)
            with io.open(args.notes_out, "w", encoding="utf-8", newline="\n") as f:
                f.write(notes)
            with io.open(args.changelog_out, "w", encoding="utf-8", newline="\n") as f:
                f.write(updated_changelog)
            if args.summary_out:
                with io.open(args.summary_out, "w", encoding="utf-8", newline="\n") as f:
                    f.write(summary + ("\n" if summary else ""))
            return 0

        if args.cmd == "verify":
            with io.open(args.expected, encoding="utf-8") as f:
                expected = f.read()
            with io.open(args.actual, encoding="utf-8") as f:
                actual = f.read()
            if not notes_match(expected, actual):
                raise ValueError("远端 Release body 与生成 notes 不一致。")
            print("Release notes body verified.")
            return 0
    except ValueError as exc:
        print(f"::error::{exc}", file=sys.stderr)
        return 1
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
