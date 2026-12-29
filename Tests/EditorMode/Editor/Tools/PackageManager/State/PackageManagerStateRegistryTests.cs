using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Moirai.Atropos.PackageManager;

namespace Tools.PackageManager
{
    /// <summary>
    /// 已装状态与 UPM 依赖归属账本的用例集。
    /// </summary>
    internal sealed class PackageManagerStateRegistryTests
    {
        private const string MANIFEST_WITH_USER_ENTRY = @"{
  ""dependencies"": {
    ""com.unity.cinemachine"": ""3.1.7"",
    ""com.cysharp.unitask"": ""2.5.11""
  }
}";

        private const string MANIFEST_CLEAN = @"{
  ""dependencies"": {
    ""com.unity.cinemachine"": ""3.1.7""
  }
}";

        private const string DEFAULT_REPO_URL = "https://example.test/moirai.git";

        private string _statePath;
        private string _cachePath;
        private PackageManagerStateRegistry _registry;

        [SetUp]
        public void SetUp()
        {
            _statePath = Path.Combine(Path.GetTempPath(), $"pm-state-{Guid.NewGuid():N}.json");
            _cachePath = Path.Combine(Path.GetTempPath(), $"pm-cache-{Guid.NewGuid():N}.json");
            _registry = new PackageManagerStateRegistry(_statePath, _cachePath, DefaultSettings);

            Assert.IsFalse(File.Exists(_statePath), "夹具起点必须没有状态文件");
            Assert.IsFalse(File.Exists(_cachePath), "夹具起点必须没有缓存文件");
            Assert.IsNull(_registry.FindInstalled(_registry.Load(), "blackboard"));
        }

        private static PackageManagerSettingsData DefaultSettings()
        {
            return new PackageManagerSettingsData
            {
                repoUrl = DEFAULT_REPO_URL,
                branch = "plugin",
                gitPath = "git"
            };
        }

        [TearDown]
        public void TearDown()
        {
            DeleteWithCorruptCopies(_statePath);
            DeleteWithCorruptCopies(_cachePath);
        }

        private static void DeleteWithCorruptCopies(string path)
        {
            if (File.Exists(path)) File.Delete(path);
            foreach (string leftover in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + ".corrupt-*"))
            {
                File.Delete(leftover);
            }
        }

        private PackageManagerStateData NewState() => _registry.Load();

        private static PluginUpmDependency Upm(string id, string version)
        {
            return new PluginUpmDependency { id = id, version = version };
        }

        [Test]
        public void Load_MissingFile_ReturnsDefaultBranch_AndLedgersStayIndependent()
        {
            PackageManagerStateData state = NewState();
            Assert.IsNotNull(state.settings);
            Assert.AreEqual("plugin", state.settings.branch);
            Assert.AreEqual("git", state.settings.gitPath);
            Assert.AreEqual(DEFAULT_REPO_URL, state.settings.repoUrl);

            string otherPath = Path.Combine(Path.GetTempPath(), $"pm-state-{Guid.NewGuid():N}.json");
            string otherCachePath = Path.Combine(Path.GetTempPath(), $"pm-cache-{Guid.NewGuid():N}.json");

            try
            {
                var other = new PackageManagerStateRegistry(otherPath, otherCachePath, DefaultSettings);

                PackageManagerStateData mine = _registry.Load();
                _registry.UpsertInstalled(mine, new InstalledPluginData { id = "blackboard", version = "0.1.0" });
                _registry.Save(mine);

                Assert.IsNotNull(_registry.FindInstalled(_registry.Load(), "blackboard"));
                Assert.IsNull(other.FindInstalled(other.Load(), "blackboard"), "另一份账本不得读到这份的已装记录");
            }
            finally
            {
                DeleteWithCorruptCopies(otherPath);
                DeleteWithCorruptCopies(otherCachePath);
            }
        }

        [Test]
        public void CachedCatalog_StampFetchAndSourcePath_SurviveSaveAndLoad()
        {
            PackageManagerStateData state = NewState();
            PackageManagerCacheData cache = _registry.LoadCache();
            Assert.IsTrue(string.IsNullOrEmpty(cache.lastFetchAt));

            var catalog = new PluginCatalogResult();
            catalog.AddManifest(Manifest("zlogger", "ZLOGGER_INSTALLED"));
            PluginManifest hidden = Manifest("pipeline");
            hidden.m_SourceTreePath = "pipeline~/pipeline.plugin.json";
            catalog.AddManifest(hidden);
            _registry.CacheCatalog(cache, state.settings, catalog, "abc1234");
            _registry.StampFetch(cache);
            _registry.SaveCache(cache);

            PackageManagerCacheData reloadedCache = _registry.LoadCache();
            PackageManagerStateData reloadedState = _registry.Load();

            Assert.IsTrue(DateTime.TryParse(reloadedCache.lastFetchAt, out _), reloadedCache.lastFetchAt);
            Assert.IsTrue(_registry.TryGetCachedCatalog(reloadedCache, reloadedState.settings,
                out List<PluginManifest> manifests, out string headCommit));
            Assert.AreEqual(2, manifests.Count);
            Assert.AreEqual("zlogger", manifests[0].id);
            Assert.AreEqual("ZLOGGER_INSTALLED", manifests[0].tags[0]);
            Assert.AreEqual("pipeline~/pipeline.plugin.json", manifests[1].m_SourceTreePath);
            Assert.AreEqual("pipeline~", manifests[1].SourceFolder, "缓存面铺出的清单也要认得自己的宿主目录");
            Assert.AreEqual("abc1234", headCommit);

            // 无缓存 / 分支变了都判 false
            string freshStatePath = Path.Combine(Path.GetTempPath(), $"pm-state-{Guid.NewGuid():N}.json");
            string freshCachePath = Path.Combine(Path.GetTempPath(), $"pm-cache-{Guid.NewGuid():N}.json");
            try
            {
                var fresh = new PackageManagerStateRegistry(freshStatePath, freshCachePath, DefaultSettings);
                Assert.IsFalse(fresh.TryGetCachedCatalog(fresh.LoadCache(), fresh.Load().settings, out _, out _),
                    "空缓存判 false");
            }
            finally
            {
                DeleteWithCorruptCopies(freshStatePath);
                DeleteWithCorruptCopies(freshCachePath);
            }

            reloadedState.settings.branch = "another-branch";
            Assert.IsFalse(_registry.TryGetCachedCatalog(reloadedCache, reloadedState.settings, out _, out _),
                "分支不同判 false");
        }

        /// <summary>
        /// 检出与刷新缓存统一落 <c>Library/MoiraiCache/</c>，缓存名取检出目录名而不是账本文件名。
        /// </summary>
        [Test]
        public void LocalCacheLayout_UsesWorkspaceFolderNameUnderMoiraiCache()
        {
            string projectRoot = Directory.GetCurrentDirectory();

            Assert.AreEqual(Path.Combine(projectRoot, "Library", "MoiraiCache", "com.moirai.framework.plugin"),
                PackageManagerStateRegistry.ResolveDefaultWorkspacePath("com.moirai.framework.plugin"));
            Assert.AreEqual(Path.Combine(projectRoot, "Library", "MoiraiCache", "com.moirai.gameplay.plugin.cache.json"),
                PackageManagerStateRegistry.ResolveDefaultCachePath("com.moirai.gameplay.plugin"));
        }

        [Test]
        public void RecordUpmOwner_WritesOwnedEntryAndKeepsUserEntry()
        {
            PackageManagerStateData state = NewState();

            UpmEntryOutcome outcome = _registry.RecordUpmOwner(state, MANIFEST_CLEAN,
                Upm("com.cysharp.zstring", "2.6.0"), "blackboard", out string newText);

            Assert.AreEqual(UpmEntryOutcome.Added, outcome);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(newText, "com.cysharp.zstring", out string version));
            Assert.AreEqual("2.6.0", version);
            Assert.IsFalse(state.upmOwnership[0].preexisting);
            CollectionAssert.AreEqual(new[] { "blackboard" }, state.upmOwnership[0].owners);
            Assert.AreEqual("blackboard", _registry.FindOwnership(state, "com.cysharp.zstring").owners[0]);
            Assert.IsNull(_registry.FindOwnership(state, "com.nope"));

            UpmEntryOutcome kept = _registry.RecordUpmOwner(state, MANIFEST_WITH_USER_ENTRY,
                Upm("com.cysharp.unitask", "9.9.9"), "blackboard", out string keptText);

            Assert.AreEqual(UpmEntryOutcome.KeptUserEntry, kept);
            Assert.AreEqual(MANIFEST_WITH_USER_ENTRY, keptText, "用户写的行一个字都不许动");
            Assert.IsTrue(state.upmOwnership[1].preexisting);
            Assert.AreEqual("2.5.11", state.upmOwnership[1].originalValue);
        }

        [Test]
        public void RecordUpmOwner_SecondOwnerRetainsAndHigherRequirementRewrites()
        {
            PackageManagerStateData state = NewState();
            _registry.RecordUpmOwner(state, MANIFEST_CLEAN, Upm("com.cysharp.zstring", "2.6.0"),
                "blackboard", out string afterFirst);

            UpmEntryOutcome second = _registry.RecordUpmOwner(state, afterFirst,
                Upm("com.cysharp.zstring", "2.6.0"), "skill-tree", out string afterSecond);
            Assert.AreEqual(UpmEntryOutcome.Retained, second);
            Assert.AreEqual(afterFirst, afterSecond, "同一依赖的第二个使用者不该再写一遍盘");
            CollectionAssert.AreEqual(new[] { "blackboard", "skill-tree" }, state.upmOwnership[0].owners);

            _registry.RecordUpmOwner(state, afterSecond, Upm("com.cysharp.zstring", "2.6.0"), "blackboard", out string afterDup);
            Assert.AreEqual(2, state.upmOwnership[0].owners.Count, "重复登记同一使用者不得再加一项");
            CollectionAssert.AreEqual(new[] { "blackboard", "skill-tree" }, state.upmOwnership[0].owners);

            UpmEntryOutcome lower = _registry.RecordUpmOwner(state, afterDup, Upm("com.cysharp.zstring", "2.5.0"),
                "skill-tree", out string afterLower);
            Assert.AreEqual(UpmEntryOutcome.Retained, lower);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(afterLower, "com.cysharp.zstring", out string lowerVersion));
            Assert.AreEqual("2.6.0", lowerVersion, "低要求不得把已写的高版本降下去");

            PackageManagerStateData upgradeState = NewState();
            _registry.RecordUpmOwner(upgradeState, MANIFEST_CLEAN, Upm("com.cysharp.zstring", "2.5.0"),
                "blackboard", out string before);
            UpmEntryOutcome higher = _registry.RecordUpmOwner(upgradeState, before, Upm("com.cysharp.zstring", "2.6.0"),
                "skill-tree", out string upgraded);
            Assert.AreEqual(UpmEntryOutcome.Updated, higher);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(upgraded, "com.cysharp.zstring", out string upgradedVersion));
            Assert.AreEqual("2.6.0", upgradedVersion, "同键只留版本最高的那条要求");
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(upgraded, "com.unity.cinemachine", out _), "邻居条目不能丢");
        }

        [Test]
        public void ReleaseUpmOwner_RetainsOtherOwnersAndPreexisting_SkipsUnrelated()
        {
            PackageManagerStateData state = NewState();
            UpmEntryOutcome unknown = _registry.ReleaseUpmOwner(state, MANIFEST_CLEAN,
                "com.nope", "blackboard", out string unknownText);
            Assert.AreEqual(UpmEntryOutcome.NotFound, unknown);
            Assert.AreEqual(MANIFEST_CLEAN, unknownText);

            _registry.RecordUpmOwner(state, MANIFEST_CLEAN, Upm("com.cysharp.zstring", "2.6.0"),
                "blackboard", out string first);
            _registry.RecordUpmOwner(state, first, Upm("com.cysharp.zstring", "2.6.0"),
                "skill-tree", out string both);

            UpmEntryOutcome unrelated = _registry.ReleaseUpmOwner(state, both,
                "com.cysharp.zstring", "other", out string unrelatedText);
            Assert.AreEqual(UpmEntryOutcome.NotFound, unrelated);
            Assert.AreEqual(both, unrelatedText, "无关卸载不该改工程 manifest 的文本");
            Assert.AreEqual(1, state.upmOwnership.Count, "别人的归属记录不该被抹掉");

            UpmEntryOutcome retained = _registry.ReleaseUpmOwner(state, both,
                "com.cysharp.zstring", "blackboard", out string retainedText);
            Assert.AreEqual(UpmEntryOutcome.Retained, retained);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(retainedText, "com.cysharp.zstring", out _), "还有使用者时不能删");

            UpmEntryOutcome removed = _registry.ReleaseUpmOwner(state, retainedText,
                "com.cysharp.zstring", "skill-tree", out string removedText);
            Assert.AreEqual(UpmEntryOutcome.Removed, removed);
            Assert.IsFalse(ProjectManifestUtility.TryGetDependency(removedText, "com.cysharp.zstring", out _));
            Assert.IsEmpty(state.upmOwnership);

            PackageManagerStateData userState = NewState();
            _registry.RecordUpmOwner(userState, MANIFEST_WITH_USER_ENTRY, Upm("com.cysharp.unitask", "2.5.11"),
                "blackboard", out string userText);
            UpmEntryOutcome kept = _registry.ReleaseUpmOwner(userState, userText,
                "com.cysharp.unitask", "blackboard", out string userAfter);
            Assert.AreEqual(UpmEntryOutcome.KeptUserEntry, kept);
            Assert.IsTrue(ProjectManifestUtility.TryGetDependency(userAfter, "com.cysharp.unitask", out string userVersion));
            Assert.AreEqual("2.5.11", userVersion, "用户手写的条目卸载后必须还在，且值不变");

            PackageManagerStateData emptyState = NewState();
            UpmEntryOutcome emptyOutcome = _registry.RecordUpmOwner(emptyState, string.Empty,
                Upm("com.cysharp.zstring", "2.6.0"), "blackboard", out string emptyText);
            Assert.AreEqual(UpmEntryOutcome.NotFound, emptyOutcome);
            Assert.AreEqual(string.Empty, emptyText);
            Assert.IsEmpty(emptyState.upmOwnership);
        }

        [Test]
        public void SaveThenLoad_RoundTripsOwnershipAndPreexistingFlag()
        {
            PackageManagerStateData state = NewState();
            _registry.UpsertInstalled(state, new InstalledPluginData { id = "blackboard", version = "0.1.0" });
            _registry.UpsertInstalled(state, new InstalledPluginData { id = "blackboard", version = "0.2.0" });
            Assert.AreEqual(1, state.installed.Count, "重复安装不得长重复项");
            Assert.AreEqual("0.2.0", _registry.FindInstalled(state, "blackboard").version);
            Assert.IsFalse(_registry.RemoveInstalled(state, "nope"));
            Assert.IsTrue(_registry.RemoveInstalled(state, "blackboard"));
            Assert.IsNull(_registry.FindInstalled(state, "blackboard"));

            _registry.RecordUpmOwner(state, MANIFEST_WITH_USER_ENTRY, Upm("com.cysharp.unitask", "2.5.11"),
                "blackboard", out string text);
            _registry.RecordUpmOwner(state, text, Upm("com.cysharp.zstring", "2.6.0"),
                "blackboard", out text);
            _registry.UpsertInstalled(state, new InstalledPluginData
            {
                id = "blackboard", version = "0.1.0", commit = "abc123", function = "Data",
                tags = new[] { "MOIRAI_BLACKBOARD" }
            });

            _registry.Save(state);

            PackageManagerStateData reloaded = _registry.Load();
            Assert.AreEqual(1, reloaded.installed.Count);
            Assert.AreEqual("abc123", reloaded.installed[0].commit);
            CollectionAssert.AreEqual(new[] { "MOIRAI_BLACKBOARD" }, reloaded.installed[0].tags);
            Assert.AreEqual(2, reloaded.upmOwnership.Count);

            UpmOwnershipData userEntry = null;
            UpmOwnershipData owned = null;
            foreach (UpmOwnershipData item in reloaded.upmOwnership)
            {
                if (item.packageId == "com.cysharp.unitask") userEntry = item;
                if (item.packageId == "com.cysharp.zstring") owned = item;
            }

            Assert.IsNotNull(userEntry);
            Assert.IsTrue(userEntry.preexisting, "preexisting 标记必须过得了往返");
            Assert.AreEqual("2.5.11", userEntry.originalValue);
            Assert.IsNotNull(owned);
            Assert.IsFalse(owned.preexisting);
            CollectionAssert.AreEqual(new[] { "blackboard" }, owned.owners);
        }

        [Test]
        public void TryLoad_CorruptFile_PreservesCopyAndReturnsDefault()
        {
            File.WriteAllText(_statePath, "{ this is not json");

            Assert.IsFalse(_registry.TryLoad(out PackageManagerStateData state, out string failure));
            Assert.IsNotNull(state);
            Assert.AreEqual(0, state.installed.Count);
            Assert.IsNotEmpty(failure);
            Assert.AreEqual(1, Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(_statePath) + ".corrupt-*").Length,
                "损坏原文必须留副本，不许就地覆写");
        }

        private static PluginManifest Manifest(string id, params string[] tags)
        {
            return new PluginManifest
            {
                id = id,
                name = id,
                version = "0.1.0",
                minUnityVersion = "2022.3.0",
                minFrameworkVersion = "1.1.0",
                tags = tags
            };
        }
    }
}
