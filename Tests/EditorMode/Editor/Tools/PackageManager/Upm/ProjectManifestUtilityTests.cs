using NUnit.Framework;
using Moirai.Atropos.PackageManager;

namespace Tools.PackageManager
{
    /// <summary>
    /// 工程 manifest 依赖块行级增删的用例集。
    /// </summary>
    internal sealed class ProjectManifestUtilityTests
    {
        private const string WithEntry = @"{
  ""dependencies"": {
    ""com.unity.cinemachine"": ""3.1.7"",
    ""com.cysharp.unitask"": ""2.5.11""
  }
}";

        private const string EmptyBlock = @"{
  ""dependencies"": {
  }
}";

        [Test]
        public void SetDependency_AbsentKey_InsertsBeforeClosingBraceWithoutTrailingComma()
        {
            string text = ProjectManifestUtility.SetDependency(WithEntry, "com.tuyoogame.yooasset", "3.0.6",
                takeOverExisting: false, out UpmEntryOutcome outcome);
            Assert.AreEqual(UpmEntryOutcome.Added, outcome);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(text, "com.tuyoogame.yooasset", out string version));
            Assert.AreEqual("3.0.6", version);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(text, "com.unity.cinemachine", out _), "原有条目不能被弄丢");
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(text, "com.cysharp.unitask", out _), "原有条目不能被弄丢");

            string empty = ProjectManifestUtility.SetDependency(EmptyBlock, "com.a.b", "1.0.0",
                takeOverExisting: false, out _);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(empty, "com.a.b", out _));
            StringAssert.DoesNotContain(",\n  }", empty, "空块插入后不得留尾随逗号");
            Assert.IsFalse(ProjectManifestUtility.TryGetDependency(WithEntry, "com.nope", out _));
        }

        [Test]
        public void SetDependency_TakeOverAndUserOwned_UpdatesInPlaceKeepsUserEntryAndIsIdempotent()
        {
            string text = ProjectManifestUtility.SetDependency(WithEntry, "com.cysharp.unitask", "2.6.0",
                takeOverExisting: true, out UpmEntryOutcome outcome);
            Assert.AreEqual(UpmEntryOutcome.Updated, outcome);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(text, "com.cysharp.unitask", out string version));
            Assert.AreEqual("2.6.0", version);
            StringAssert.Contains("com.unity.cinemachine", text);

            string once = ProjectManifestUtility.SetDependency(WithEntry, "com.a.b", "1.0.0",
                takeOverExisting: false, out _);
            string twice = ProjectManifestUtility.SetDependency(once, "com.a.b", "1.0.0",
                takeOverExisting: true, out UpmEntryOutcome againOutcome);
            Assert.AreEqual(UpmEntryOutcome.Updated, againOutcome);
            Assert.AreEqual(once, twice, "同版本重写两遍必须同文");

            string kept = ProjectManifestUtility.SetDependency(WithEntry, "com.cysharp.unitask", "9.9.9",
                takeOverExisting: false, out UpmEntryOutcome keptOutcome);
            Assert.AreEqual(UpmEntryOutcome.KeptUserEntry, keptOutcome);
            Assert.AreEqual(WithEntry, kept, "用户手写的行一个字都不许动");
        }

        [Test]
        public void RemoveDependency_LastEntryStripsDanglingComma_AbsentReportsNotFound()
        {
            string text = ProjectManifestUtility.RemoveDependency(WithEntry, "com.cysharp.unitask",
                out UpmEntryOutcome outcome);
            Assert.AreEqual(UpmEntryOutcome.Removed, outcome);
            Assert.IsFalse(ProjectManifestUtility.TryGetDependency(text, "com.cysharp.unitask", out _));
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(text, "com.unity.cinemachine", out _), "邻居条目要留下");
            StringAssert.DoesNotContain(",\n  }", text, "删掉最后一行后邻居的尾随逗号必须剥掉");

            string untouched = ProjectManifestUtility.RemoveDependency(WithEntry, "com.nope", out UpmEntryOutcome absent);
            Assert.AreEqual(UpmEntryOutcome.NotFound, absent);
            Assert.AreEqual(WithEntry, untouched);
        }

        [Test]
        public void SetDependency_PreservesOutsideContentAndCrlfLineEndings()
        {
            const string withExtraLines = @"{
  // 这行是手写的说明，工具不该碰
  ""scopedRegistries"": [
    { ""name"": ""Open UPM"", ""url"": ""https://x"", ""scopes"": [""com.moirai""] }
  ],
  ""testScriptsExclude"": [ ""a/b"" ],
  ""dependencies"": {
    ""com.a.b"": ""1.0.0""
  },
  ""testAutoRunning"": true
}";
            string text = ProjectManifestUtility.SetDependency(withExtraLines, "com.c.d", "2.0.0",
                takeOverExisting: false, out _);

            StringAssert.Contains("// 这行是手写的说明", text);
            StringAssert.Contains("scopedRegistries", text);
            StringAssert.Contains("com.moirai", text);
            StringAssert.Contains("testScriptsExclude", text);
            StringAssert.Contains("testAutoRunning", text);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(text, "com.c.d", out _), "块内插入要成立");

            string crlf = WithEntry.Replace("\n", "\r\n");
            string crlfText = ProjectManifestUtility.SetDependency(crlf, "com.a.b", "1.0.0",
                takeOverExisting: false, out _);
            StringAssert.Contains("com.a.b", crlfText);
            StringAssert.Contains("com.cysharp.unitask", crlfText, "原有条目不能因为换行处理被弄丢");

            int lineFeeds = 0;
            int pairs = 0;
            for (int i = 0; i < crlfText.Length; i++)
            {
                if (crlfText[i] != '\n') continue;
                lineFeeds++;
                if (i > 0 && crlfText[i - 1] == '\r') pairs++;
            }

            Assert.AreEqual(lineFeeds, pairs, "整篇必须保持 CRLF，插进去的那行不许掺裸 LF");
        }
    }
}
