using System;
using System.Collections.Generic;
using System.IO;
using Moirai.Atropos.Save;
using UnityEditor.PackageManager;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 存档回归语料的共享件：数据形状、样本取值与语料定位。
    /// </summary>
    /// <remarks>
    /// 语料是"过去版本写出的真实文件"，入库后只读：回归用例只加载，重建走 <see cref="SaveCorpusGeneratorTests"/>（显式执行）。 <br />
    /// 线格式有意变更时另起一个语料版本目录，旧目录原样保留——旧档读不回是回归，不是迁移。
    /// </remarks>
    internal static class SaveCorpusData
    {
        /// <summary>语料版本目录名（v1 采集于 m0 基线，早于异步关停与迁移历史改版）。</summary>
        internal const string VERSION = "v1";

        /// <summary>加密样本的派生口令（仅语料用，非任何项目的密钥）。</summary>
        internal const string PASSPHRASE = "moirai-save-corpus";

        /// <summary>旧格式迁移历史（三段式，迁移器以类型全名入史）；回归只断言原样读回。</summary>
        internal static readonly string[] LegacyHistory =
        {
            "0->1|Moirai.GameLogic.SaveServiceTester+TesterMigrator|2026-10-01T00:00:00Z",
            "1->3|Moirai.GameLogic.SaveServiceTester+TesterMigrator|2026-10-02T03:04:05Z",
        };

        internal static string CorpusDirectory
        {
            get
            {
                PackageInfo package = PackageInfo.FindForAssembly(typeof(SaveCorpusData).Assembly);
                return Path.Combine(package.resolvedPath, "Tests/Fixtures~/Save", VERSION);
            }
        }

        internal static string CorpusPath(string fileName) => Path.Combine(CorpusDirectory, fileName);

        internal static Profile CreateProfile()
        {
            return new Profile
            {
                Level = 42,
                Coins = 1234567890123L,
                Health = 87.5f,
                IsVip = true,
                PlayerName = "Moirai 存档 语料 🎮",
                BadgeIds = new[] { 1, 1, 2, 3, 5, 8 },
                Tags = new List<string> { "alpha", "", "测试" },
                Difficulty = Difficulty.Hard,
                Nested = new Options { IsMuted = false, Volume = 0.25f, Language = "zh-Hans" },
            };
        }

        internal static Options CreateOptions()
        {
            return new Options { IsMuted = true, Volume = 0.75f, Language = "en-US" };
        }

        internal static SaveMetadata CreateMetadata()
        {
            return new SaveMetadata
            {
                GameVersion = "0.9.0",
                SaveVersion = 3,
                MigrationHistory = new List<string>(LegacyHistory),
                PlayTimeTicks = 1234567890123L,
                SceneName = "CorpusScene",
                Custom = new Dictionary<string, string> { ["difficulty"] = "hard", ["slot"] = "2" },
            };
        }

        internal static void AssertProfileEquals(Profile expected, Profile actual)
        {
            Assert.That(actual, Is.Not.Null);
            Assert.That(actual.Level, Is.EqualTo(expected.Level));
            Assert.That(actual.Coins, Is.EqualTo(expected.Coins));
            Assert.That(actual.Health, Is.EqualTo(expected.Health));
            Assert.That(actual.IsVip, Is.EqualTo(expected.IsVip));
            Assert.That(actual.PlayerName, Is.EqualTo(expected.PlayerName));
            Assert.That(actual.BadgeIds, Is.EqualTo(expected.BadgeIds));
            Assert.That(actual.Tags, Is.EqualTo(expected.Tags));
            Assert.That(actual.Difficulty, Is.EqualTo(expected.Difficulty));
            Assert.That(actual.Nested, Is.Not.Null);
            Assert.That(actual.Nested.IsMuted, Is.EqualTo(expected.Nested.IsMuted));
            Assert.That(actual.Nested.Volume, Is.EqualTo(expected.Nested.Volume));
            Assert.That(actual.Nested.Language, Is.EqualTo(expected.Nested.Language));
        }

        [Serializable]
        internal sealed class Profile
        {
            public int Level;
            public long Coins;
            public float Health;
            public bool IsVip;
            public string PlayerName;
            public int[] BadgeIds;
            public List<string> Tags;
            public Difficulty Difficulty;
            public Options Nested;
        }

        [Serializable]
        internal sealed class Options
        {
            public bool IsMuted;
            public float Volume;
            public string Language;
        }

        internal enum Difficulty : byte
        {
            Easy,
            Normal,
            Hard,
        }
    }
}
