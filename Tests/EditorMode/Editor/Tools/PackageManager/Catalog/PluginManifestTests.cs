using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.PackageManager;

namespace Tools.PackageManager
{
    /// <summary>
    /// 插件清单校验判据与解析通道的用例集。
    /// </summary>
    internal sealed class PluginManifestTests
    {
        private const string GoodJson = @"{
            ""id"": ""blackboard"", ""name"": ""Blackboard"", ""function"": ""Data"",
            ""description"": ""d"", ""author"": ""a"", ""version"": ""0.1.0"",
            ""minUnityVersion"": ""2022.3.0"", ""minFrameworkVersion"": ""1.1.0"", ""tags"": [""MOIRAI_BLACKBOARD""],
            ""dependencies"": [{""id"":""system-extensions"",""version"":""1.0.1"",""versionOperator"":"">=""}],
            ""upmDependencies"": [{""id"":""com.cysharp.unitask"",""version"":""2.5.11""}]}";

        private const string GoodPath = "blackboard/blackboard.plugin.json";

        private static PluginManifest Build(string id = "blackboard", string version = "0.1.0",
            string minUnityVersion = "2022.3.0", PluginDependency[] dependencies = null,
            PluginUpmDependency[] upmDependencies = null, string minFrameworkVersion = "1.1.0",
            string maxUnityVersion = null, string maxFrameworkVersion = null)
        {
            return new PluginManifest
            {
                id = id,
                name = "Blackboard",
                function = "Data",
                version = version,
                minUnityVersion = minUnityVersion,
                minFrameworkVersion = minFrameworkVersion,
                maxUnityVersion = maxUnityVersion,
                maxFrameworkVersion = maxFrameworkVersion,
                dependencies = dependencies,
                upmDependencies = upmDependencies
            };
        }

        private static bool ValidateOnly(PluginManifest candidate, out List<string> errors)
        {
            errors = new List<string>();
            return PluginManifest.Validate(candidate, "blackboard/blackboard.plugin.json", errors);
        }

        private static PluginProvider GoodProvider() => new PluginProvider
        {
            providerBase = "Moirai.Atropos.Asset.AssetBackend",
            providerType = "Moirai.Atropos.Asset.YooAssetBackend",
            title = "YooAsset",
            requiresUpm = "com.tuyoogame.yooasset"
        };

        [Test]
        public void Validate_GoodCandidateAndProviderFields_SucceedOrRejectMalformed()
        {
            Assert.IsTrue(ValidateOnly(Build(), out List<string> errors), string.Join(" | ", errors));
            Assert.IsEmpty(errors);

            PluginManifest withProvider = Build();
            withProvider.providers = new[] { GoodProvider() };
            Assert.IsTrue(ValidateOnly(withProvider, out List<string> providerErrors), string.Join(" | ", providerErrors));
            Assert.IsEmpty(providerErrors);

            PluginManifest withoutRequiresUpm = Build();
            withoutRequiresUpm.providers = new[] { new PluginProvider { providerBase = "A.B", providerType = "C.D" } };
            Assert.IsTrue(ValidateOnly(withoutRequiresUpm, out List<string> absentErrors), string.Join(" | ", absentErrors));
            withoutRequiresUpm.providers[0].requiresUpm = "";
            Assert.IsTrue(ValidateOnly(withoutRequiresUpm, out List<string> emptyErrors), string.Join(" | ", emptyErrors));

            var badBase = Build();
            badBase.providers = new[] { new PluginProvider { providerBase = "with/slash", providerType = "A.B" } };
            Assert.IsFalse(ValidateOnly(badBase, out List<string> baseErrors));
            Assert.That(string.Join(" | ", baseErrors), Does.Contain("providers[0].providerBase"));

            var missingType = Build();
            missingType.providers = new[] { new PluginProvider { providerBase = "A.B", providerType = "" } };
            Assert.IsFalse(ValidateOnly(missingType, out List<string> typeErrors));
            Assert.That(string.Join(" | ", typeErrors), Does.Contain("providers[0].providerType"));

            var badUpm = Build();
            badUpm.providers = new[]
            {
                new PluginProvider { providerBase = "A.B", providerType = "C.D", requiresUpm = "Com.Cysharp.Unitask" }
            };
            Assert.IsFalse(ValidateOnly(badUpm, out List<string> upmErrors));
            Assert.That(string.Join(" | ", upmErrors), Does.Contain("providers[0].requiresUpm"));

            var duplicate = Build();
            duplicate.providers = new[] { GoodProvider(), GoodProvider() };
            Assert.IsFalse(ValidateOnly(duplicate, out List<string> duplicateErrors));
            string joined = string.Join(" | ", duplicateErrors);
            Assert.That(joined, Does.Contain("providers[1].providerType"));
            Assert.That(joined, Does.Contain("重复"));
        }

        /// <summary>
        /// 上限是可选字段：不写=无上限，写了就必须三段可读，否则整条清单判非；上限不得低于地板。
        /// </summary>
        [Test]
        public void Validate_Ceilings_BlankAllowedMalformedRejectedAndRangeChecked()
        {
            Assert.IsTrue(ValidateOnly(Build(maxUnityVersion: ""), out List<string> empty), string.Join(" | ", empty));

            foreach (string ceiling in new[] { "6.2", "beyond" })
            {
                Assert.IsFalse(ValidateOnly(Build(maxUnityVersion: ceiling), out List<string> errors));
                StringAssert.Contains("maxUnityVersion", string.Join(" | ", errors));
            }

            Assert.IsFalse(ValidateOnly(Build(minUnityVersion: "2022.3.0", maxUnityVersion: "2021.0.0"),
                out List<string> rangeErrors));
            StringAssert.Contains("区间为空", string.Join(" | ", rangeErrors));

            Assert.IsFalse(ValidateOnly(Build(minFrameworkVersion: "1.1.0", maxFrameworkVersion: "1.1.0"),
                out List<string> frameworkErrors));
            StringAssert.Contains("maxFrameworkVersion", string.Join(" | ", frameworkErrors));
        }

        /// <summary>
        /// 区间判定的边界：等于上限即已停止提供；上限之下照常放行；地板等于时满足，地板读不懂仍按不满足处理。
        /// </summary>
        [Test]
        public void SatisfiesVersion_FloorAndHalfOpenCeilingBoundaries()
        {
            PluginManifest capped = Build(maxUnityVersion: "6000.3.0");
            Assert.IsTrue(capped.SatisfiesUnityVersion(new PluginVersion(6000, 2, 99)), "上限之下该放行");
            Assert.IsFalse(capped.SatisfiesUnityVersion(new PluginVersion(6000, 3, 0)), "等于上限即不再提供");
            Assert.IsTrue(Build().SatisfiesUnityVersion(new PluginVersion(9999, 0, 0)), "没写上限就是无上限");

            PluginManifest frameworkCapped = Build(maxFrameworkVersion: "1.2.0");
            Assert.IsTrue(frameworkCapped.SatisfiesFrameworkVersion(new PluginVersion(1, 1, 9)));
            Assert.IsFalse(frameworkCapped.SatisfiesFrameworkVersion(new PluginVersion(1, 2, 0)));

            Assert.IsFalse(Build(minUnityVersion: "two-thousand").SatisfiesUnityVersion(new PluginVersion(2022, 3, 0)));
            Assert.IsTrue(Build().SatisfiesUnityVersion(new PluginVersion(2022, 3, 0)), "等于地板应满足");
            Assert.IsFalse(Build().SatisfiesUnityVersion(new PluginVersion(2021, 3, 0)));
            Assert.IsTrue(Build().SatisfiesFrameworkVersion(new PluginVersion(1, 1, 0)), "等于地板应满足");
            Assert.IsFalse(Build().SatisfiesFrameworkVersion(new PluginVersion(1, 0, 0)));

            PluginManifest.VersionViolation kind = capped.TryGetUnityVersionViolation(new PluginVersion(6000, 3, 26),
                out PluginManifest.VersionViolation outKind, out string message);
            Assert.AreEqual(PluginManifest.VersionViolation.CeilingExceeded, kind);
            Assert.AreEqual(PluginManifest.VersionViolation.CeilingExceeded, outKind);
            StringAssert.Contains("不再支持", message);
            StringAssert.Contains("6000.3.0", message);
            StringAssert.Contains("6000.3.26", message);
        }

        /// <summary>
        /// 上限必须真经解析通道绑上字段：JsonUtility 不认的名字会静默留 null，
        /// 那时整条上限判据永远判"无限制"，功能看着在却一次也不生效。
        /// </summary>
        [Test]
        public void TryParse_ManifestWithCeilings_BindsBothUpperBounds()
        {
            const string json = @"{
                ""id"": ""unity-logging"", ""name"": ""Unity Logging 日志后端"", ""function"": ""日志"",
                ""description"": ""d"", ""author"": ""a"", ""version"": ""1.0.0"",
                ""minUnityVersion"": ""2022.3.12"", ""maxUnityVersion"": ""6000.3.0"",
                ""minFrameworkVersion"": ""1.0.2"", ""maxFrameworkVersion"": ""2.0.0"",
                ""tags"": [], ""dependencies"": [], ""upmDependencies"": []}";

            Assert.IsTrue(PluginManifest.TryParse("unity-logging/unity-logging.plugin.json", json,
                out PluginManifest manifest, out List<string> errors), string.Join(" | ", errors));
            Assert.IsEmpty(errors);
            Assert.AreEqual("6000.3.0", manifest.maxUnityVersion);
            Assert.AreEqual("2.0.0", manifest.maxFrameworkVersion);

            PluginVersion.TryParse("6000.3.26", out PluginVersion editorOn6_3);
            Assert.IsFalse(manifest.SatisfiesUnityVersion(editorOn6_3), "6.3 的编辑器应被判超出上限");
            PluginVersion.TryParse("2022.3.12", out PluginVersion editorAtFloor);
            Assert.IsTrue(manifest.SatisfiesUnityVersion(editorAtFloor), "地板那一档仍该放行");
        }

        [Test]
        public void TryParse_InjectedSourceTreePath_IsRejectedAndFallsBackToId()
        {
            const string json = @"{
                ""id"": ""blackboard"", ""name"": ""Blackboard"", ""function"": ""Data"",
                ""description"": ""d"", ""author"": ""a"", ""version"": ""0.1.0"",
                ""minUnityVersion"": ""2022.3.0"", ""minFrameworkVersion"": ""1.1.0"",
                ""m_SourceTreePath"": ""../elsewhere/blackboard.plugin.json""}";

            Assert.IsTrue(PluginManifest.TryParse(GoodPath, json, out PluginManifest manifest, out List<string> errors),
                string.Join(" | ", errors));
            Assert.IsNull(manifest.m_SourceTreePath, "清单 JSON 注入的来源路径必须被丢弃");
            Assert.AreEqual(GoodPath, manifest.SourcePath, "来源路径缺席时按 id 拼出");
            Assert.AreEqual("blackboard", manifest.SourceFolder);
        }

        [Test]
        public void VersionHistoryCacheKey_ChangesWhenHostFolderRenames()
        {
            var bare = new PluginManifest { id = "pipeline" };
            var hidden = new PluginManifest { id = "pipeline", m_SourceTreePath = "pipeline~/pipeline.plugin.json" };

            Assert.AreNotEqual(bare.VersionHistoryCacheKey, hidden.VersionHistoryCacheKey,
                "宿主目录改名后版本历史缓存键必须变化");
            Assert.AreEqual(bare.VersionHistoryCacheKey, new PluginManifest { id = "pipeline" }.VersionHistoryCacheKey);
        }

        [Test]
        public void IsValidIdAndSourceFolderName_CharsetAndSingleTrailingTilde()
        {
            Assert.IsTrue(PluginManifest.Validate(Build(), "blackboard~/blackboard.plugin.json", new List<string>()),
                "宿主目录允许带一个尾 ~");
            Assert.IsFalse(ValidateOnly(Build(id: "board"), out List<string> errors));
            Assert.That(string.Join(" | ", errors), Does.Contain("blackboard/blackboard.plugin.json"));

            Assert.IsTrue(PluginManifest.IsValidId("a.b-c_1"));
            foreach (string candidate in new[] { "Bad Id", "UPPER", "../escape", "with/slash", ".hidden", "", null })
            {
                Assert.IsFalse(PluginManifest.IsValidId(candidate), candidate ?? "<null>");
            }

            foreach (string folder in new[] { "pipeline", "pipeline~", "a.b-c_1~" })
            {
                Assert.IsTrue(PluginManifest.IsValidSourceFolderName(folder), folder);
            }

            foreach (string folder in new[]
                     {
                         "pipeline~~", "~pipeline", "~", "pipeline~/sub", "pipeline~/", "pipeline~ ",
                         "UPPER", "../escape", ".hidden", "", null
                     })
            {
                Assert.IsFalse(PluginManifest.IsValidSourceFolderName(folder), folder ?? "<null>");
            }
        }

        [Test]
        public void IsHomeFolderAndSourceFolder_FollowSourceTreePath()
        {
            Assert.IsTrue(PluginManifest.IsHomeFolder("pipeline", "pipeline"));
            Assert.IsTrue(PluginManifest.IsHomeFolder("pipeline~", "pipeline"));
            Assert.IsFalse(PluginManifest.IsHomeFolder("pipeline~~", "pipeline"), "只认恰好一个 ~");
            Assert.IsFalse(PluginManifest.IsHomeFolder("board", "blackboard"), "后缀匹配撞上前缀包含不算");
            Assert.IsFalse(PluginManifest.IsHomeFolder("pipeline~x", "pipeline"));
            Assert.IsFalse(PluginManifest.IsHomeFolder(null, "pipeline"));
            Assert.IsFalse(PluginManifest.IsHomeFolder("pipeline", null));

            var hidden = new PluginManifest { id = "pipeline", m_SourceTreePath = "pipeline~/pipeline.plugin.json" };
            Assert.AreEqual("pipeline~", hidden.SourceFolder);
            Assert.AreEqual("pipeline~/pipeline.plugin.json", hidden.SourcePath);

            var bare = new PluginManifest { id = "ledger" };
            Assert.AreEqual("ledger", bare.SourceFolder, "没有来源路径就按 id");
            Assert.AreEqual("ledger/ledger.plugin.json", bare.SourcePath, "来源路径缺席时拼出的是不带 ~ 的那一种");

            var tampered = new PluginManifest { id = "zstring", m_SourceTreePath = "../elsewhere/zstring.plugin.json" };
            Assert.AreEqual("zstring", tampered.SourceFolder, "父目录不是合法宿主时不采纳，免得把别处的目录名交给 git");
        }

        [Test]
        public void Validate_FieldShapes_ReportEachBadVersionOperatorSlotAndFloor()
        {
            foreach (string badVersion in new[] { "1.0", "1.0.0-beta", "", null })
            {
                Assert.IsFalse(ValidateOnly(Build(version: badVersion), out List<string> versionErrors), badVersion ?? "<null>");
                Assert.That(string.Join(" | ", versionErrors), Does.Contain("version"));
            }

            foreach (string badOperator in new[] { "~", "=>", "", null })
            {
                var dependencies = new[]
                {
                    new PluginDependency { id = "system-extensions", version = "1.0.0", versionOperator = badOperator }
                };
                Assert.IsFalse(ValidateOnly(Build(dependencies: dependencies), out List<string> operatorErrors),
                    badOperator ?? "<null>");
                Assert.That(string.Join(" | ", operatorErrors), Does.Contain("versionOperator"));
            }

            Assert.IsFalse(ValidateOnly(Build(dependencies: new PluginDependency[1]), out List<string> slotErrors));
            Assert.That(string.Join(" | ", slotErrors), Does.Contain("dependencies[0]"));

            foreach (string floor in new[] { null, "", "1.1", "1.1.0-beta" })
            {
                Assert.IsFalse(ValidateOnly(Build(minFrameworkVersion: floor), out List<string> floorErrors), floor ?? "<null>");
                Assert.That(string.Join(" | ", floorErrors), Does.Contain("minFrameworkVersion"));
            }
        }

        [Test]
        public void Matches_OperatorsJudgeInstalledAgainstRequirement()
        {
            var greaterOrEqual = new PluginDependency
            {
                id = "system-extensions", version = "1.0.1", versionOperator = ">="
            };
            PluginVersion.TryParse("1.0.1", out PluginVersion installed);
            Assert.IsTrue(greaterOrEqual.Matches(installed));
            PluginVersion.TryParse("1.0.0", out PluginVersion lower);
            Assert.IsFalse(greaterOrEqual.Matches(lower));
            PluginVersion.TryParse("9.9.9", out PluginVersion higher);
            Assert.IsTrue(greaterOrEqual.Matches(higher));

            var cases = new[]
            {
                ("=", "1.0.1", "1.0.1", true), ("=", "1.0.1", "1.0.2", false),
                (">", "1.0.1", "1.0.2", true), (">", "1.0.1", "1.0.1", false),
                ("<", "1.0.1", "1.0.0", true), ("<=", "1.0.1", "1.0.1", true)
            };
            foreach (var item in cases)
            {
                var dependency = new PluginDependency { id = "x", version = item.Item2, versionOperator = item.Item1 };
                PluginVersion.TryParse(item.Item3, out PluginVersion candidate);
                Assert.AreEqual(item.Item4, dependency.Matches(candidate), $"{item.Item1} {item.Item2} vs {item.Item3}");
            }

            var unusable = new PluginDependency { id = "x", version = "1.0", versionOperator = ">=" };
            Assert.IsFalse(unusable.Matches(installed), "要求版本本身非法时不得当成满足");
        }

        [Test]
        public void TryParse_GoodMalformedUnknownFieldsRequiresUpmEmptyAndLabels()
        {
            Assert.IsTrue(PluginManifest.TryParse(GoodPath, GoodJson, out PluginManifest manifest, out List<string> errors),
                string.Join(" | ", errors));
            Assert.AreEqual("blackboard", manifest.id);
            Assert.AreEqual("Data", manifest.function);
            Assert.AreEqual(1, manifest.dependencies.Length);
            Assert.AreEqual("com.cysharp.unitask", manifest.upmDependencies[0].id);

            const string minimal = @"{""id"":""solo"",""version"":""0.1.0"",""minUnityVersion"":""2022.3.0"",""minFrameworkVersion"":""1.1.0""}";
            Assert.IsTrue(PluginManifest.TryParse("solo/solo.plugin.json", minimal,
                out PluginManifest solo, out List<string> soloErrors), string.Join(" | ", soloErrors));
            Assert.AreEqual(0, solo.dependencies?.Length ?? 0, "缺依赖字段的清单必须判为合法");

            Assert.IsFalse(PluginManifest.TryParse(GoodPath, "{ this is not json", out _, out List<string> malformedErrors));
            Assert.IsNotEmpty(malformedErrors);
            Assert.IsFalse(PluginManifest.TryParse(GoodPath, @"{""id"":""BAD""}", out PluginManifest invalid, out _));
            Assert.IsNull(invalid, "校验失败时不得交出半成品对象");

            // 多写的字段（含一个拼错的地板字段名）必须原样被忽略
            string withExtras = GoodJson.Substring(0, GoodJson.Length - 1)
                                + @", ""vendor"": ""someone"", ""experimental"": { ""nested"": true },"
                                + @" ""minFrameworkVerion"": ""9.9.9""}";
            Assert.IsTrue(PluginManifest.TryParse(GoodPath, withExtras, out PluginManifest extra,
                out List<string> extraErrors), string.Join(" | ", extraErrors));
            Assert.AreEqual(manifest.version, extra.version);
            Assert.AreEqual(manifest.minFrameworkVersion, extra.minFrameworkVersion, "未知字段不得改变已认字段的取值");
            Assert.AreEqual(manifest.dependencies.Length, extra.dependencies.Length);
            Assert.AreEqual(errors.Count, extraErrors.Count);

            const string absentRequiresUpmJson = @"{
                ""id"": ""yooasset"", ""name"": ""YooAsset"", ""function"": ""资源"", ""description"": ""d"",
                ""author"": ""a"", ""version"": ""0.1.0"", ""minUnityVersion"": ""2022.3.0"",
                ""minFrameworkVersion"": ""1.0.2"",
                ""providers"": [{""providerBase"":""Moirai.Atropos.Asset.AssetBackend"",
                                 ""providerType"":""Moirai.Atropos.Asset.YooAssetBackend"",
                                 ""title"":""YooAsset"",""requiresUpm"":""""}]}";
            Assert.IsTrue(PluginManifest.TryParse("yooasset/yooasset.plugin.json", absentRequiresUpmJson,
                out PluginManifest providerManifest, out List<string> providerErrors), string.Join(" | ", providerErrors));
            Assert.AreEqual(1, providerManifest.providers.Length);
            Assert.AreEqual("Moirai.Atropos.Asset.YooAssetBackend", providerManifest.providers[0].providerType);
            Assert.That(providerManifest.providers[0].requiresUpm, Is.Null.Or.Empty);

            Assert.IsTrue(PluginManifest.IsValidLabel("日志"));
            Assert.IsTrue(PluginManifest.IsValidLabel("Tools"));
            Assert.IsFalse(PluginManifest.IsValidLabel("工具/子面"));
            Assert.IsFalse(PluginManifest.IsValidLabel("bad\\name"));
            Assert.IsFalse(PluginManifest.IsValidLabel("带\n换行"));
            Assert.IsFalse(PluginManifest.IsValidLabel(""));
            Assert.IsFalse(PluginManifest.IsValidLabel(new string('a', PluginManifest.MAX_LABEL_LENGTH + 1)));

            string labelJson = "{\"id\":\"blackboard\",\"name\":\"Blackboard\",\"function\":\"工具/子面\"," +
                          "\"version\":\"1.0.0\",\"minUnityVersion\":\"2022.3.0\",\"minFrameworkVersion\":\"1.0.0\"}";
            Assert.IsFalse(PluginManifest.TryParse("blackboard/blackboard.plugin.json", labelJson,
                out _, out List<string> labelErrors));
            StringAssert.Contains("function", string.Join(" | ", labelErrors));
        }

    }
}
