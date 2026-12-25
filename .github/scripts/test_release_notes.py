#!/usr/bin/env python3
"""Unit tests for release_notes.py (stdlib unittest, run with python3 -m unittest)."""

import unittest

import release_notes as rn


SAMPLE = """# Changelog

Header policy text.

## [Unreleased]

> 本版摘要：稳定性改进。

### Fixed

- 修复甲。

## [2.0.1] - 2026-12-18

### Added

- 旧版本条目乙。
"""


class ReleaseNotesTests(unittest.TestCase):
    def test_parse_semver_validates_strict_format(self):
        self.assertEqual(rn.parse_semver("v2.1.0-beta.2")[:3], (2, 1, 0))
        self.assertEqual(rn.parse_semver_str("v3.0.0"), "3.0.0")
        for bad in ("2.0", "2.01.0", "2.0.1.3", "latest", ""):
            with self.assertRaises(ValueError, msg=bad):
                rn.parse_semver(bad)

    def test_compare_semver_orders_prerelease_and_release(self):
        self.assertLess(rn.compare_semver("2.0.0-alpha.1", "2.0.0-alpha.2"), 0)
        self.assertLess(rn.compare_semver("2.0.0-beta", "2.0.0"), 0)
        self.assertGreater(rn.compare_semver("2.0.1", "2.0.1-rc.1"), 0)
        self.assertEqual(rn.compare_semver("v2.0.1", "2.0.1"), 0)

    def test_reset_changelog_drops_history_and_leaves_blank_unreleased(self):
        once = rn.reset_changelog(SAMPLE)
        self.assertTrue(once.startswith("# Changelog"))
        self.assertIn("Header policy text.", once)
        self.assertIn("## [Unreleased]", once)
        # 已发布历史与本次发行内容都不留在文件里。
        self.assertNotIn("2.1.0", once)
        self.assertNotIn("2.0.1", once)
        self.assertNotIn("旧版本条目乙。", once)
        self.assertNotIn("修复甲。", once)

        # 重置后的模板填上新条目仍可再次切出并再次重置。
        filled = once.replace("## [Unreleased]\n", "## [Unreleased]\n\n- 新条目丙。\n", 1)
        twice = rn.reset_changelog(filled)
        self.assertIn("## [Unreleased]", twice)
        self.assertNotIn("新条目丙。", twice)
        self.assertNotIn("2.1.0", twice)

    def test_split_unreleased_rejects_missing_or_empty(self):
        with self.assertRaises(ValueError):
            rn.split_unreleased("# Changelog\n")
        with self.assertRaises(ValueError):
            rn.split_unreleased("## [Unreleased]\n\n## [2.0.1]\n- x\n")

    def test_release_policy_requires_strict_increment_and_major_on_breaking(self):
        rn.validate_release_policy("2.1.0", "2.0.1", "- 普通功能")
        with self.assertRaises(ValueError):
            rn.validate_release_policy("2.0.1", "2.0.1", "- 普通功能")
        with self.assertRaises(ValueError):
            rn.validate_release_policy("2.0.0", "2.0.1", "- 旧版本")
        with self.assertRaises(ValueError):
            rn.validate_release_policy("2.1.0", "2.0.1", "- ⚠ 移除旧 API")
        rn.validate_release_policy("3.0.0", "2.0.1", "- ⚠ 移除旧 API")

    def test_notes_render_and_verify_roundtrip(self):
        _, body, _ = rn.split_unreleased(SAMPLE)
        version, notes, summary = rn.render_release_notes(
            "2.1.0", "2.0.1", body, "TeamMoirai/com.moirai.framework"
        )
        self.assertEqual(version, "2.1.0")
        self.assertEqual(summary, "> 本版摘要：稳定性改进。")
        self.assertIn("compare/2.0.1...2.1.0", notes)
        self.assertTrue(rn.notes_match(notes, notes.replace("\n", "\r\n") + "\n"))
        self.assertFalse(rn.notes_match(notes, notes.replace("修复甲", "被篡改")))


if __name__ == "__main__":
    unittest.main()
