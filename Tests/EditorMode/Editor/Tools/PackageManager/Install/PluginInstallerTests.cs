using System;
using System.Collections.Generic;
using System.IO;
using Moirai.Atropos.PackageManager;
using NUnit.Framework;

namespace Tools.PackageManager
{
    /// <summary>
    /// 编排层的用例集：引擎版本号取段，扫分支在远端缺席与清单坏掉时的行为，以及同名外来目录按清目录勾选的两种取舍。
    /// </summary>
    internal sealed class PluginInstallerTests
    {
        private const string PLUGIN_ID = "blackboard";
        private const string PLUGIN_FOLDER = "com.moirai.framework.plugin";
        private const string FOREIGN_FILE = "hand-written.txt";

        private const string GOOD_MANIFEST =
            "{\"id\":\"blackboard\",\"name\":\"Blackboard\",\"function\":\"Data\",\"description\":\"d\"," +
            "\"author\":\"a\",\"version\":\"0.1.0\",\"minUnityVersion\":\"2022.3.0\",\"minFrameworkVersion\":\"1.0.0\"," +
            "\"tags\":[],\"dependencies\":[],\"upmDependencies\":[]}";
        [Test]
        [TestCase("2022.3.62f3", true)]
        [TestCase("6000.3.26f1", true)]
        [TestCase("2021.3.0", true)]
        [TestCase("6000.1", false)]
        [TestCase("2022.3.a1f1", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void TryParseEngineVersion_EngineShapes(string text, bool expectOk)
        {
            Assert.AreEqual(expectOk, PluginInstaller.TryParseEngineVersion(text, out _), text ?? "<null>");
        }

        [Test]
        public void TryParseEngineVersion_TrailingReleaseSuffix_KeepsFirstThreeSegments()
        {
            Assert.IsTrue(PluginInstaller.TryParseEngineVersion("6000.3.26f1", out PluginVersion version));
            Assert.AreEqual(6000, version.Major);
            Assert.AreEqual(3, version.Minor);
            Assert.AreEqual(26, version.Patch);
        }

        [Test]
        public void TryParseEngineVersion_FourSegmentsWithBuildNumber_KeepsFirstThree()
        {
            Assert.IsTrue(PluginInstaller.TryParseEngineVersion("2022.3.62.1234", out PluginVersion version));
            Assert.AreEqual("2022.3.62", version.ToString());
        }

        [Test]
        public void TryBrowse_RemoteUnreachable_BuildsCatalogFromLocalBranch()
        {
            string root = Path.Combine(Path.GetTempPath(), "pm-installer-" + Guid.NewGuid().ToString("N"));
            string sourceRepo = Path.Combine(root, "src");
            string workspace = Path.Combine(root, "Library", PLUGIN_FOLDER);

            try
            {
                BuildSourceRepo(sourceRepo, GOOD_MANIFEST);
                PluginInstaller installer = NewInstaller(sourceRepo, workspace);

                var online = new PluginInstallReport();
                Assert.IsTrue(installer.TryBrowse(online, out _, out string head), online.FailureReason);
                Assert.IsNotEmpty(head);
                Assert.IsTrue(installer.LastFetchReachedRemote, "夹具自己要先真是能到远端的样子");

                ForceDelete(sourceRepo);

                var offline = new PluginInstallReport();
                Assert.IsTrue(installer.TryBrowse(offline, out PluginCatalogResult catalog, out _), offline.FailureReason);
                Assert.IsFalse(installer.LastFetchReachedRemote, "没到远端却记成到了，窗口就会写假的上次刷新时刻");
                Assert.AreEqual(1, catalog.Manifests.Count, string.Join(" | ", catalog.Errors));
                Assert.AreEqual(PLUGIN_ID, catalog.Manifests[0].id);
                StringAssert.Contains("离线", string.Join(" | ", offline.Notes));
            }
            finally
            {
                ForceDelete(root);
            }
        }

        [Test]
        public void Install_LandsPluginUnderPackagesAndUninstallRemovesIt()
        {
            string root = Path.Combine(Path.GetTempPath(), "pm-installer-" + Guid.NewGuid().ToString("N"));
            string sourceRepo = Path.Combine(root, "src");
            string workspace = Path.Combine(root, "Library", PLUGIN_FOLDER);
            string installRoot = Path.Combine(root, "Packages");

            try
            {
                BuildSourceRepo(sourceRepo, GOOD_MANIFEST);
                Directory.CreateDirectory(installRoot);
                File.WriteAllText(Path.Combine(installRoot, "manifest.json"), "{\"dependencies\":{}}");

                PluginInstaller installer = NewInstaller(sourceRepo, workspace);

                var progress = new List<KeyValuePair<float, string>>();
                installer.Progress = (value, stage) => progress.Add(new KeyValuePair<float, string>(value, stage));

                var install = installer.Install(PLUGIN_ID, false);
                Assert.IsTrue(install.Ok, install.FailureReason);
                Assert.IsNotEmpty(progress, "安装应逐阶段上报进度，否则窗口只能干等");
                Assert.AreEqual(1f, progress[progress.Count - 1].Key, 1e-6f, "末次进度必须是 1，进度条才收得掉");
                Assert.IsTrue(progress.TrueForAll(item => item.Key >= 0f && item.Key <= 1f), "进度值必须落在 0..1");

                string installed = Path.Combine(installRoot, PLUGIN_FOLDER + "." + PLUGIN_ID);
                Assert.IsTrue(Directory.Exists(installed), "安装目录应落在 Packages 下");
                Assert.IsTrue(File.Exists(Path.Combine(installed, PLUGIN_ID + PluginManifest.MANIFEST_SUFFIX)));
                Assert.IsTrue(File.Exists(Path.Combine(installed, "package.json")), "嵌入包必须有 Unity 认的 package.json");
                StringAssert.Contains("\"name\": \"" + PLUGIN_FOLDER + "." + PLUGIN_ID + "\"",
                    File.ReadAllText(Path.Combine(installed, "package.json")));

                var uninstall = installer.Uninstall(PLUGIN_ID, false);
                Assert.IsTrue(uninstall.Ok, uninstall.FailureReason);
                Assert.IsFalse(Directory.Exists(installed), "卸载应删掉 Packages 下的安装目录");
            }
            finally
            {
                ForceDelete(root);
            }
        }

        [Test]
        public void Install_ForeignTargetFolderWithoutClean_KeepsItAndRejects()
        {
            string root = Path.Combine(Path.GetTempPath(), "pm-installer-" + Guid.NewGuid().ToString("N"));
            string sourceRepo = Path.Combine(root, "src");
            string workspace = Path.Combine(root, "Library", PLUGIN_FOLDER);
            string installRoot = Path.Combine(root, "Packages");
            string installed = Path.Combine(installRoot, PLUGIN_FOLDER + "." + PLUGIN_ID);

            try
            {
                BuildSourceRepo(sourceRepo, GOOD_MANIFEST);
                PreparePackages(installRoot);
                WriteForeignFolder(installed);

                PluginInstallReport report = NewInstaller(sourceRepo, workspace).Install(PLUGIN_ID, false);

                Assert.IsFalse(report.Ok, "没勾清目录，不该顶掉不是自己装的同名目录");
                StringAssert.Contains("不在账本里", report.FailureReason);
                Assert.IsTrue(File.Exists(Path.Combine(installed, FOREIGN_FILE)), "整批中止不该碰过盘");
                Assert.IsFalse(File.Exists(Path.Combine(installed, "package.json")), "判拒的不该落进半个包");
            }
            finally
            {
                ForceDelete(root);
            }
        }

        [Test]
        public void Install_ForeignTargetFolderWithClean_OverwritesIt()
        {
            string root = Path.Combine(Path.GetTempPath(), "pm-installer-" + Guid.NewGuid().ToString("N"));
            string sourceRepo = Path.Combine(root, "src");
            string workspace = Path.Combine(root, "Library", PLUGIN_FOLDER);
            string installRoot = Path.Combine(root, "Packages");
            string installed = Path.Combine(installRoot, PLUGIN_FOLDER + "." + PLUGIN_ID);

            try
            {
                BuildSourceRepo(sourceRepo, GOOD_MANIFEST);
                PreparePackages(installRoot);
                WriteForeignFolder(installed);

                PluginInstallReport report = NewInstaller(sourceRepo, workspace).Install(PLUGIN_ID, false, true);

                Assert.IsTrue(report.Ok, report.FailureReason);
                StringAssert.Contains("已清掉 " + PLUGIN_ID, string.Join(" | ", report.Notes), "先删同名目录要留得下读数");
                Assert.IsFalse(File.Exists(Path.Combine(installed, FOREIGN_FILE)), "勾了清目录就要整份删掉再物化");
                Assert.IsTrue(File.Exists(Path.Combine(installed, PLUGIN_ID + PluginManifest.MANIFEST_SUFFIX)));
                Assert.IsTrue(File.Exists(Path.Combine(installed, "package.json")));
            }
            finally
            {
                ForceDelete(root);
            }
        }

        /// <summary>
        /// 宿主目录带 <c>~</c> 时照样装得上，落点仍是 <c>Packages/&lt;检出目录名&gt;.&lt;id&gt;/</c>：Unity 只把不带 <c>~</c> 的目录当嵌入包。
        /// </summary>
        [Test]
        public void Install_ManifestUnderTildeFolder_LandsUnderIdWithoutTilde()
        {
            string root = Path.Combine(Path.GetTempPath(), "pm-installer-" + Guid.NewGuid().ToString("N"));
            string sourceRepo = Path.Combine(root, "src");
            string workspace = Path.Combine(root, "Library", PLUGIN_FOLDER);
            string installRoot = Path.Combine(root, "Packages");
            string installed = Path.Combine(installRoot, PLUGIN_FOLDER + "." + PLUGIN_ID);

            try
            {
                BuildSourceRepo(sourceRepo, GOOD_MANIFEST, tildeFolder: true);
                PreparePackages(installRoot);

                PluginInstaller installer = NewInstaller(sourceRepo, workspace, out PackageManagerStateRegistry registry);
                PluginInstallReport install = installer.Install(PLUGIN_ID, false);

                Assert.IsTrue(install.Ok, install.FailureReason);
                Assert.IsTrue(Directory.Exists(installed), "安装目录按 id 落，不带 ~");
                Assert.IsFalse(Directory.Exists(installed + "~"), "落点带 ~ 就不是嵌入包了，Unity 不会编译它");
                Assert.IsTrue(File.Exists(Path.Combine(installed, PLUGIN_ID + PluginManifest.MANIFEST_SUFFIX)));
                Assert.IsTrue(File.Exists(Path.Combine(installed, "package.json")));

                // 装完账本记的就是分支头：两边同一棵树，不该再报可更新
                Assert.IsTrue(installer.TryCollectUpdatable(registry.Load(), out List<string> updatable,
                    out string updatableReason), updatableReason);
                Assert.IsEmpty(updatable);

                PluginInstallReport uninstall = installer.Uninstall(PLUGIN_ID, false);
                Assert.IsTrue(uninstall.Ok, uninstall.FailureReason);
                Assert.IsFalse(Directory.Exists(installed), "卸载按 id 回收，不因宿主目录带 ~ 而漏掉");
            }
            finally
            {
                ForceDelete(root);
            }
        }

        /// <summary>
        /// 改名前装的包：安装时那次提交下目录还是 <c>&lt;id&gt;/</c>，分支头已经是 <c>&lt;id&gt;~/</c>——
        /// 两边各按自己那次提交里的目录名取哈希，才判得出"可更新"，更新也才取得到新目录的内容。
        /// </summary>
        [Test]
        public void Update_AfterFolderRenamedToTildeOnBranch_ReportsUpdatableAndReinstallFollows()
        {
            string root = Path.Combine(Path.GetTempPath(), "pm-installer-" + Guid.NewGuid().ToString("N"));
            string sourceRepo = Path.Combine(root, "src");
            string workspace = Path.Combine(root, "Library", PLUGIN_FOLDER);
            string installRoot = Path.Combine(root, "Packages");
            string installed = Path.Combine(installRoot, PLUGIN_FOLDER + "." + PLUGIN_ID);

            try
            {
                BuildSourceRepo(sourceRepo, GOOD_MANIFEST);
                PreparePackages(installRoot);

                PluginInstallReport first = NewInstaller(sourceRepo, workspace).Install(PLUGIN_ID, false);
                Assert.IsTrue(first.Ok, first.FailureReason);

                // 分支上把宿主目录改名成 <id>~，顺带带一个新文件
                RunGit(sourceRepo, "mv " + PLUGIN_ID + " " + PLUGIN_ID + "~");
                File.WriteAllText(Path.Combine(sourceRepo, PLUGIN_ID + "~", "Renamed.cs"), "// renamed\n");
                RunGit(sourceRepo, "add -A");
                RunGit(sourceRepo, "commit -qm rename");

                PluginInstaller installer = NewInstaller(sourceRepo, workspace, out PackageManagerStateRegistry registry);

                // 可更新判定只比本地对象、不联网：窗口是先扫分支（fetch）再判，用例照这个时序走
                var browse = new PluginInstallReport();
                Assert.IsTrue(installer.TryBrowse(browse, out PluginCatalogResult catalog, out _), browse.FailureReason);
                Assert.AreEqual("blackboard~", catalog.Manifests[0].SourceFolder, "分支头改名后按新写法认出它");

                Assert.IsTrue(installer.TryCollectUpdatable(registry.Load(), catalog, out List<string> updatable,
                    out string updatableReason), updatableReason);
                CollectionAssert.Contains(updatable, PLUGIN_ID, "改名那次提交带了新文件，分支头的树变了，必须报可更新");

                // 不给目录的入口也要判得出：改名前装的包，安装时那次提交下还是 <id>/
                Assert.IsTrue(installer.TryCollectUpdatable(registry.Load(), out List<string> withoutCatalog,
                    out string plainReason), plainReason);
                CollectionAssert.Contains(withoutCatalog, PLUGIN_ID);

                PluginInstallReport update = installer.Install(PLUGIN_ID, true, true);
                Assert.IsTrue(update.Ok, update.FailureReason);
                Assert.IsTrue(File.Exists(Path.Combine(installed, "Renamed.cs")), "更新要从改名后的目录取内容");
                Assert.IsFalse(Directory.Exists(installed + "~"), "落点照旧按 id，不带 ~");
            }
            finally
            {
                ForceDelete(root);
            }
        }

        /// <summary>
        /// 纯改名不改内容：安装时那次提交下的 <c>&lt;id&gt;/</c> 与分支头的 <c>&lt;id&gt;~/</c> 是同一棵树，不该报可更新。
        /// </summary>
        [Test]
        public void TryCollectUpdatable_PureFolderRenameToTilde_DoesNotReportUpdate()
        {
            string root = Path.Combine(Path.GetTempPath(), "pm-installer-" + Guid.NewGuid().ToString("N"));
            string sourceRepo = Path.Combine(root, "src");
            string workspace = Path.Combine(root, "Library", PLUGIN_FOLDER);
            string installRoot = Path.Combine(root, "Packages");

            try
            {
                BuildSourceRepo(sourceRepo, GOOD_MANIFEST);
                PreparePackages(installRoot);
                PluginInstallReport first = NewInstaller(sourceRepo, workspace).Install(PLUGIN_ID, false);
                Assert.IsTrue(first.Ok, first.FailureReason);

                RunGit(sourceRepo, "mv " + PLUGIN_ID + " " + PLUGIN_ID + "~");
                RunGit(sourceRepo, "commit -qm pure-rename");

                PluginInstaller installer = NewInstaller(sourceRepo, workspace, out PackageManagerStateRegistry registry);
                var browse = new PluginInstallReport();
                Assert.IsTrue(installer.TryBrowse(browse, out PluginCatalogResult catalog, out _), browse.FailureReason);
                Assert.AreEqual(1, catalog.Manifests.Count, string.Join(" | ", catalog.Errors));

                Assert.IsTrue(installer.TryCollectUpdatable(registry.Load(), catalog, out List<string> updatable,
                    out string failureReason), failureReason);
                Assert.IsEmpty(updatable, "目录名变了但内容没变，两边取到的是同一棵树");
            }
            finally
            {
                ForceDelete(root);
            }
        }

        [Test]
        public void TryBrowse_BrokenManifest_ReportsPerFileAndKeepsBrowseWorking()
        {
            string root = Path.Combine(Path.GetTempPath(), "pm-installer-" + Guid.NewGuid().ToString("N"));
            string sourceRepo = Path.Combine(root, "src");
            string workspace = Path.Combine(root, "Library", PLUGIN_FOLDER);

            try
            {
                BuildSourceRepo(sourceRepo, GOOD_MANIFEST);
                string brokenFolder = Path.Combine(sourceRepo, "broken");
                Directory.CreateDirectory(brokenFolder);
                File.WriteAllText(Path.Combine(brokenFolder, "broken" + PluginManifest.MANIFEST_SUFFIX), "{坏 JSON");
                RunGit(sourceRepo, "add -A");
                RunGit(sourceRepo, "commit -qm broken");

                PluginInstaller installer = NewInstaller(sourceRepo, workspace);
                var report = new PluginInstallReport();
                Assert.IsTrue(installer.TryBrowse(report, out PluginCatalogResult catalog, out _), report.FailureReason);

                Assert.AreEqual(1, catalog.Manifests.Count, "坏一份不许带走好那份");
                Assert.AreEqual(1, catalog.Errors.Count);
                StringAssert.Contains("broken/broken" + PluginManifest.MANIFEST_SUFFIX, catalog.Errors[0]);
            }
            finally
            {
                ForceDelete(root);
            }
        }

        private static PluginInstaller NewInstaller(string sourceRepo, string workspace)
        {
            return NewInstaller(sourceRepo, workspace, out _);
        }

        /// <summary>
        /// 建一个绑着临时账本的编排器；账本一并交出，用例要拿它读安装后的已装记录。
        /// </summary>
        private static PluginInstaller NewInstaller(string sourceRepo, string workspace, out PackageManagerStateRegistry registry)
        {
            var settings = new PackageManagerSettingsData
            {
                repoUrl = "file:///" + sourceRepo.Replace('\\', '/'),
                branch = "plugin",
                gitPath = null
            };

            string localRoot = Path.GetDirectoryName(workspace);
            registry = new PackageManagerStateRegistry(
                Path.Combine(localRoot, "state.json"), Path.Combine(localRoot, "state.cache.json"), () => settings);

            string installRoot = Path.Combine(Directory.GetParent(workspace).Parent.FullName, "Packages");
            return new PluginInstaller(settings, workspace, installRoot, Path.Combine(installRoot, "manifest.json"),
                registry, typeof(PluginInstaller));
        }

        /// <summary>
        /// 搭一个空的 Packages 落点：Unity 认包要有目录，工程 manifest 得在场。
        /// </summary>
        private static void PreparePackages(string installRoot)
        {
            Directory.CreateDirectory(installRoot);
            File.WriteAllText(Path.Combine(installRoot, "manifest.json"), "{\"dependencies\":{}}");
        }

        /// <summary>
        /// 放一个不是本工具装的同名目录：里面只有一个账本外的文件。
        /// </summary>
        private static void WriteForeignFolder(string folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, FOREIGN_FILE), "不是本工具装的");
        }

        /// <summary>
        /// 搭一个只含一个插件的源仓库；<paramref name="tildeFolder"/> 为真时插件住在 <c>&lt;id&gt;~/</c> 下。
        /// </summary>
        private static void BuildSourceRepo(string sourceRepo, string manifestJson, bool tildeFolder = false)
        {
            string folder = Path.Combine(sourceRepo, tildeFolder ? PLUGIN_ID + "~" : PLUGIN_ID);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(sourceRepo, "package.json"),
                "{\"name\":\"" + PLUGIN_FOLDER + "\",\"version\":\"1.0.0\"}");
            File.WriteAllText(Path.Combine(folder, PLUGIN_ID + PluginManifest.MANIFEST_SUFFIX), manifestJson);
            File.WriteAllText(Path.Combine(folder, "Moirai.Plugin.Blackboard.asmdef"),
                "{\"name\":\"Moirai.Plugin.Blackboard\",\"references\":[]}");

            RunGit(sourceRepo, "init -q -b plugin .");
            RunGit(sourceRepo, "config user.email pm@test.local");
            RunGit(sourceRepo, "config user.name pm");
            RunGit(sourceRepo, "add -A");
            RunGit(sourceRepo, "commit -qm fixture");
        }

        private static void RunGit(string workingDirectory, string arguments)
        {
            GitRunResult result = GitProcessUtility.Run(null, workingDirectory, arguments, 60000);
            Assert.IsTrue(result.Ok, $"{arguments} 失败：{result.FailureReason()}");
        }

        private static void ForceDelete(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;

            foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(path, true);
        }
    }
}
