using System;
using System.IO;
using System.Collections.Generic;
using Moirai.Atropos.PackageManager;
using NUnit.Framework;

namespace Tools.PackageManager
{
    /// <summary>
    /// 部分克隆、按目录的稀疏检出与树读取的用例集，跑在临时 <c>file://</c> 夹具上。
    /// </summary>
    /// <remarks>
    /// 本地夹具不支持过滤协商（git 报 "filtering not recognized by server" 并回全量 blob），
    /// 因此"未勾选既不物化"按磁盘判，"部分克隆已请求"按配置判；真远端的少下载只能端到端验。
    /// </remarks>
    internal sealed class PluginPackageSourceTests
    {
        private const string Branch = "plugin";
        private static readonly string[] PluginIds = { "blackboard", "skill-tree", "ledger" };

        // 宿主目录带 ~ 的那一个：Unity 对这种目录视而不见，包管理器却要照常认得
        private const string HiddenPluginId = "pipeline";
        private const string HiddenPluginFolder = "pipeline~";

        private string _root;
        private string _sourceRepo;
        private string _workspace;

        [SetUp]
        public void SetUp()
        {
            GitFixtureEnvironment.AssertGitSubprocessAvailable();
            _root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "moirai-pm-t6-" + DateTime.UtcNow.Ticks);
            _sourceRepo = Path.Combine(_root, "src");
            _workspace = Path.Combine(_root, "work");
            BuildSourceRepo();
        }

        [TearDown]
        public void TearDown()
        {
            ForceDelete(_root);
        }

        [Test]
        public void EnsureCloneAndBranchAttach_CreateWorkspaceValidateInputsAndQuote()
        {
            var source = new PluginPackageSource(_workspace, RepoUrl(), Branch, null);
            Assert.IsTrue(source.EnsureClone(out string failureReason), failureReason);
            Assert.IsTrue(source.IsGitWorkspace);
            Assert.IsFalse(Directory.Exists(Path.Combine(_workspace, "blackboard")), "没摆正分支前不该物化任何插件目录");
            Assert.IsFalse(File.Exists(Path.Combine(_workspace, "package.json")), "分支根的散文件也不该落盘");

            GitRunResult config = GitProcessUtility.Run(null, _workspace,
                "config --get remote.origin.partialclonefilter", 30000);
            Assert.AreEqual("blob:none", config.StandardOutput.Trim());

            // 已存在的非 git 目录：只报错，不就地 init、不删用户文件
            string nonGit = Path.Combine(_root, "notgit");
            Directory.CreateDirectory(nonGit);
            File.WriteAllText(Path.Combine(nonGit, "keepme.txt"), "user data");
            var nonGitSource = new PluginPackageSource(nonGit, RepoUrl(), Branch, null);
            Assert.IsFalse(nonGitSource.EnsureClone(out string nonGitReason));
            StringAssert.Contains("不是 git 工作树", nonGitReason);
            Assert.IsFalse(Directory.Exists(Path.Combine(nonGit, ".git")), "绝不就地 init");
            Assert.IsTrue(File.Exists(Path.Combine(nonGit, "keepme.txt")), "绝不删用户目录里的东西");

            // 非法源地址在进 git 之前就拒
            string malformedWorkspace = Path.Combine(_root, "malformed");
            var malformed = new PluginPackageSource(malformedWorkspace, "-u:ext::sh -c whoami", Branch, null);
            Assert.IsFalse(malformed.EnsureClone(out string malformedReason));
            StringAssert.Contains("源地址形状", malformedReason);
            Assert.IsFalse(Directory.Exists(malformedWorkspace), "形状不过就不该开始建检出");

            // git 不在 PATH 上：报告失败原因
            GitRunResult noGit = GitProcessUtility.Run("moirai-git-not-on-path", _sourceRepo, "--version", 5000);
            Assert.IsFalse(noGit.Ok);
            Assert.AreEqual(GitProcessUtility.NOT_RUN_EXIT_CODE, noGit.ExitCode);
            Assert.IsNotEmpty(noGit.FailureReason());

            // Quote 与批量解析是纯函数
            Assert.AreEqual("\"\"", GitProcessUtility.Quote(string.Empty));
            Assert.AreEqual("\"a b\"", GitProcessUtility.Quote("a b"));
            Assert.AreEqual("\"a\\\\\"", GitProcessUtility.Quote("a\\"), "收尾反斜杠会吃掉结束引号，必须翻倍");
            Assert.AreEqual("\"a\\\"b\"", GitProcessUtility.Quote("a\"b"));

            string present = new string('a', 40);
            string absent = new string('b', 40);
            string later = new string('c', 40);
            string output = present + " blob 5\nhello\n" + absent + " missing\n" + later + " blob 3\nabc\n";
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            Assert.IsTrue(PluginPackageSource.TryParseBatchOutput(output, texts, out string parseReason), parseReason);
            Assert.AreEqual("hello", texts[present]);
            Assert.AreEqual("abc", texts[later]);
            Assert.IsFalse(texts.ContainsKey(absent), "缺的对象不该在结果里占位");

            // 摆正分支：建符号引用、交出分支头提交；空勾选集物化不出任何东西
            Assert.IsTrue(source.EnsureBranchAttached(out string attachReason), attachReason);
            Assert.IsTrue(source.TryHeadCommit(out string commit, out string headReason), headReason);
            Assert.AreEqual(40, commit.Length, commit);
            StringAssert.Contains("refs/heads/" + Branch, ReadSymbolicRef());

            Assert.IsFalse(File.Exists(Path.Combine(_workspace, "package.json")), "根 package.json 不该被检出");
            Assert.IsFalse(File.Exists(Path.Combine(_workspace, "README.md")), "开发用的说明不该被检出");
            Assert.IsFalse(Directory.Exists(Path.Combine(_workspace, "blackboard")), "未勾选的插件目录不该被检出");

            // 远端不存在的分支要报原因
            var ghost = new PluginPackageSource(_workspace, RepoUrl(), "ghost", null);
            Assert.IsFalse(ghost.EnsureBranchAttached(out string ghostReason));
            StringAssert.Contains("ghost", ghostReason);

            // 不合约定的分支名在进 git 前就拒（Attach 与 Fetch 两条入口）
            foreach (string branch in new[] { "bad branch", "-looked-like-option", "../escape", "trailing." })
            {
                var malformedBranch = new PluginPackageSource(_workspace, RepoUrl(), branch, null);
                Assert.IsFalse(malformedBranch.EnsureBranchAttached(out string badAttachReason), branch);
                StringAssert.Contains("不合约定", badAttachReason);
                Assert.IsFalse(malformedBranch.Fetch(out string badFetchReason), branch);
                StringAssert.Contains("不合约定", badFetchReason);
            }
        }

        [Test]
        public void EnsureBranchAttached_DetachedHeadDirtyWorktreeAndUnpushedCommit_ResetToRemote()
        {
            PluginPackageSource source = CloneAndAttach();
            Assert.IsTrue(source.TryHeadCommit(out string commit, out _));
            GitProcessUtility.Run(null, _workspace, "checkout --detach " + commit, 60000);
            Assert.AreEqual("", ReadSymbolicRef(), "夹具自己要先真是分离头指针");

            Assert.IsTrue(source.EnsureBranchAttached(out string attachReason), attachReason);
            StringAssert.Contains("refs/heads/" + Branch, ReadSymbolicRef());

            Assert.IsTrue(source.ApplySparsePaths(new[] { "blackboard" }, out string sparseReason), sparseReason);
            string authored = Path.Combine(_workspace, "blackboard", "AuthorWork.cs");
            File.WriteAllText(authored, "// 本地提交的内容\n");
            RunInWorkspace("add -A");
            RunInWorkspace("-c user.email=author@test -c user.name=author commit -qm \"author local commit\"");
            Assert.AreEqual(1, CountAheadOfOrigin(), "夹具自己要先真有一条未推送提交");

            string code = Path.Combine(_workspace, "blackboard", "Code.cs");
            File.WriteAllText(code, "// 手改的内容\n");

            Assert.IsTrue(source.EnsureBranchAttached(out string resetReason), resetReason);
            Assert.AreEqual(0, CountAheadOfOrigin(), "落点以远端为准：本地提交要被重置掉");
            Assert.IsFalse(File.Exists(authored), "本地提交带来的文件要随重置撤下");
            Assert.AreEqual("// blackboard", File.ReadAllText(code).Trim(), "工作树的手改要被远端内容覆盖");
        }

        [Test]
        public void ListAndReadBlobsFromTree_ReturnTextWithoutMaterializing()
        {
            PluginPackageSource source = CloneAndAttach();
            Assert.IsTrue(source.TryListBlobs("HEAD", out List<PluginPackageSource.TreeBlob> blobs,
                out string listReason), listReason);

            List<string> paths = PathsOf(blobs);
            CollectionAssert.Contains(paths, "blackboard/blackboard.plugin.json");
            CollectionAssert.Contains(paths, "skill-tree/skill-tree.plugin.json");
            CollectionAssert.Contains(paths, "package.json");
            Assert.IsFalse(Directory.Exists(Path.Combine(_workspace, "skill-tree")), "列树靠 tree 就够，勾选外的目录不因此落盘");

            string oid = ObjectIdOf(blobs, "blackboard/blackboard" + PluginManifest.MANIFEST_SUFFIX);
            Assert.AreEqual(40, oid.Length, oid);
            var expected = GitProcessUtility.Run(null, _workspace,
                "rev-parse HEAD:blackboard/blackboard" + PluginManifest.MANIFEST_SUFFIX, 30000);
            Assert.IsTrue(expected.Ok, expected.FailureReason());
            Assert.AreEqual(expected.StandardOutput.Trim(), oid);

            var objectIds = new List<string>();
            for (int i = 0; i < PluginIds.Length; i++)
            {
                objectIds.Add(ObjectIdOf(blobs, PluginIds[i] + "/" + PluginIds[i] + PluginManifest.MANIFEST_SUFFIX));
            }

            Assert.IsTrue(source.TryReadBlobs(objectIds, out Dictionary<string, string> texts,
                out string readReason), readReason);
            Assert.AreEqual(PluginIds.Length, texts.Count);
            for (int i = 0; i < objectIds.Count; i++) StringAssert.Contains(PluginIds[i], texts[objectIds[i]]);

            Assert.IsTrue(source.TryReadBlob("skill-tree/skill-tree.plugin.json", out string text, out string readBlobReason), readBlobReason);
            StringAssert.Contains("skill-tree", text);
            Assert.IsFalse(Directory.Exists(Path.Combine(_workspace, "skill-tree")), "取文不等于物化");

            Assert.IsTrue(source.TryReadBlobs(new string[0], out Dictionary<string, string> empty, out _));
            Assert.IsEmpty(empty);

            Assert.IsFalse(source.TryReadBlobs(new[] { "000000000000000000000000000000000000000g" },
                out Dictionary<string, string> rejected, out string unsafeReason));
            Assert.IsNull(rejected);
            StringAssert.Contains("对象号", unsafeReason);

            var allIds = new List<string>();
            for (int i = 0; i < blobs.Count; i++) allIds.Add(blobs[i].ObjectId);
            Assert.IsTrue(source.TryEnsureBlobsPresent("HEAD", allIds, out string presentReason), presentReason);
            Assert.IsFalse(source.TryEnsureBlobsPresent("HEAD", new[] { "not-an-object-id" }, out string invalidReason));
            StringAssert.Contains("对象号", invalidReason);

            Assert.IsTrue(source.TryTreeHash("blackboard/blackboard.plugin.json", "HEAD", out string hash, out string hashReason), hashReason);
            Assert.AreEqual(40, hash.Length, hash);
            Assert.IsFalse(source.TryTreeHash("nope/nope.plugin.json", "HEAD", out string missingHash, out string missingReason));
            Assert.IsNull(missingHash);
            StringAssert.Contains("nope/nope.plugin.json", missingReason);
        }

        [Test]
        public void ApplySparsePaths_MaterializesSelectedFoldersOnly_AndMigratesConeWorkspace()
        {
            PluginPackageSource source = CloneAndAttach();

            Assert.IsTrue(source.ApplySparsePaths(new[] { "blackboard", "ledger" }, out string failureReason), failureReason);
            Assert.IsTrue(Directory.Exists(Path.Combine(_workspace, "blackboard")));
            Assert.IsTrue(Directory.Exists(Path.Combine(_workspace, "ledger")));
            Assert.IsFalse(Directory.Exists(Path.Combine(_workspace, "skill-tree")));
            Assert.IsFalse(File.Exists(Path.Combine(_workspace, "package.json")), "分支根的散文件不在勾选集里");
            Assert.IsFalse(File.Exists(Path.Combine(_workspace, "README.md")), "开发用的说明不随勾选落盘");

            Assert.IsTrue(source.ApplySparsePaths(new string[0], out string emptyReason), emptyReason);
            Assert.IsFalse(Directory.Exists(Path.Combine(_workspace, "blackboard")));
            Assert.IsFalse(File.Exists(Path.Combine(_workspace, "package.json")), "空勾选集不得变成全选");

            // 旧检出是 cone 模式：建检出时按现有勾选就地换成按目录模式，并把根文件撤下
            RunInWorkspace("sparse-checkout set --cone blackboard");
            Assert.IsTrue(File.Exists(Path.Combine(_workspace, "package.json")), "夹具自己要先真是 cone 的样子");

            Assert.IsTrue(source.EnsureClone(out string migrateReason), migrateReason);
            Assert.IsFalse(File.Exists(Path.Combine(_workspace, "package.json")), "换成按目录后根文件撤下");
            Assert.IsTrue(Directory.Exists(Path.Combine(_workspace, "blackboard")), "原来勾选的插件目录保留");
        }

        [Test]
        public void ApplySparsePaths_TildeFolder_IsMaterializedVerbatim_AndUnsafeShapesRejected()
        {
            PluginPackageSource source = CloneAndAttach();

            Assert.IsTrue(source.ApplySparsePaths(new[] { HiddenPluginFolder }, out string tildeReason), tildeReason);
            Assert.IsTrue(File.Exists(Path.Combine(_workspace, HiddenPluginFolder,
                HiddenPluginId + PluginManifest.MANIFEST_SUFFIX)), "带 ~ 的宿主目录要照常物化");
            Assert.IsFalse(Directory.Exists(Path.Combine(_workspace, HiddenPluginId)), "不得把 ~ 剥掉后另建一个目录");
            Assert.IsFalse(Directory.Exists(Path.Combine(_workspace, "blackboard")), "勾选外的目录不该被检出");

            foreach (string id in new[] { "../escape", "UPPER", "with space" })
            {
                Assert.IsFalse(source.ApplySparsePaths(new[] { id }, out string idReason), id);
                StringAssert.Contains("字符集", idReason);
            }

            foreach (string folder in new[] { "pipeline~~", "~pipeline", "pipeline~/sub", "pipeline~/", "pipeline~ " })
            {
                Assert.IsFalse(source.ApplySparsePaths(new[] { folder }, out string shapeReason), folder);
                StringAssert.Contains("字符集", shapeReason);
            }

            foreach (string treePath in new[] { "../outside", "-f", "/abs/path", "a//b", "" })
            {
                Assert.IsFalse(source.TryReadBlob(treePath, out string text, out string pathReason), treePath);
                Assert.IsNull(text);
                StringAssert.Contains("树路径", pathReason);
            }
        }

        [Test]
        public void TryListManifestHistory_AndMaterializeAtOldRevision_ReadPerRevisionContent()
        {
            CommitManifest("blackboard", "0.1.0");
            File.WriteAllText(Path.Combine(_sourceRepo, "blackboard", "OnlyInOld.cs"), "// old\n");
            RunInSource("add -A");
            RunInSource("commit -qm only-in-old");
            string old = HeadOfSource();

            CommitManifest("blackboard", "0.2.0");
            File.Delete(Path.Combine(_sourceRepo, "blackboard", "OnlyInOld.cs"));
            RunInSource("add -A");
            RunInSource("commit -qm drop-only-in-old");
            string mid = HeadOfSource();
            CommitManifest("blackboard", "0.1.0");
            string newest = HeadOfSource();

            CommitManifest(HiddenPluginId, "1.0.0", HiddenPluginFolder);
            string hiddenOld = HeadOfSource();
            CommitManifest(HiddenPluginId, "1.1.0", HiddenPluginFolder);

            PluginPackageSource source = CloneAndAttach();
            string treePath = "blackboard/blackboard" + PluginManifest.MANIFEST_SUFFIX;

            Assert.IsTrue(source.TryListManifestHistory(treePath, out var history, out string historyReason), historyReason);
            Assert.AreEqual(2, history.Count, "同一版本只留一条");
            Assert.AreEqual("0.1.0", history[0].Version);
            Assert.IsTrue(history[0].IsHead);
            Assert.AreEqual(newest, history[0].Revision, "0.1.0 要取最新那次，不是最早那次");
            Assert.AreEqual("0.2.0", history[1].Version);
            Assert.IsFalse(history[1].IsHead);

            Assert.IsTrue(source.TryReadBlobAt(treePath, old, out string oldText, out string oldReason), oldReason);
            StringAssert.Contains("\"0.1.0\"", oldText);
            Assert.IsTrue(source.TryReadBlobAt(treePath, mid, out string midText, out string midReason), midReason);
            StringAssert.Contains("\"0.2.0\"", midText);
            Assert.IsTrue(source.TryReadBlob(treePath, out string headText, out string headReason), headReason);
            StringAssert.Contains("\"0.1.0\"", headText);

            string tildePath = HiddenPluginFolder + "/" + HiddenPluginId + PluginManifest.MANIFEST_SUFFIX;
            Assert.IsTrue(source.TryListManifestHistory(tildePath, out var hiddenHistory, out string tildeReason), tildeReason);
            Assert.AreEqual(2, hiddenHistory.Count, "夹具那次提交的清单没有 version，不算一个版本");
            Assert.AreEqual("1.1.0", hiddenHistory[0].Version);
            Assert.IsTrue(hiddenHistory[0].IsHead);
            Assert.AreEqual("1.0.0", hiddenHistory[1].Version);

            foreach (string unsafePath in new[]
                     {
                         "../escape/blackboard.plugin.json", "-option/blackboard.plugin.json",
                         "board/blackboard.plugin.json", "blackboard~~/blackboard.plugin.json",
                         "blackboard/blackboard.plugin.json/", ""
                     })
            {
                Assert.IsFalse(source.TryListManifestHistory(unsafePath, out var rejected, out string pathReason), unsafePath);
                Assert.IsNull(rejected);
                StringAssert.Contains("不符合约定", pathReason);
            }

            Assert.IsTrue(source.ApplySparsePaths(new[] { "blackboard" }, out string sparseReason), sparseReason);
            Assert.IsTrue(source.TryMaterializeAt(old, new[] { "blackboard" }, out string materializeReason), materializeReason);
            StringAssert.Contains("\"0.1.0\"", File.ReadAllText(Path.Combine(_workspace, "blackboard", "blackboard" + PluginManifest.MANIFEST_SUFFIX)));
            Assert.IsTrue(File.Exists(Path.Combine(_workspace, "blackboard", "OnlyInOld.cs")), "那次修订里有的文件要回来");

            Assert.IsTrue(source.ApplySparsePaths(new[] { HiddenPluginFolder }, out string hiddenSparseReason), hiddenSparseReason);
            Assert.IsTrue(source.TryMaterializeAt(hiddenOld, new[] { HiddenPluginFolder }, out string hiddenMaterializeReason), hiddenMaterializeReason);
            StringAssert.Contains("\"1.0.0\"", File.ReadAllText(Path.Combine(_workspace, HiddenPluginFolder,
                HiddenPluginId + PluginManifest.MANIFEST_SUFFIX)));
        }

        /// <summary>
        /// 目录改名前后是两种写法：改名前那次提交下是 <c>&lt;id&gt;/</c>，分支头是 <c>&lt;id&gt;~/</c>。
        /// 首选目录在那次提交里不在时要回落到另一种写法，"可更新"判定才不会因为改名读不通。
        /// </summary>
        [Test]
        public void TryPluginTreeHash_FolderRenamedToTilde_ResolvesBothSidesOfTheRename()
        {
            const string id = "blackboard";
            string beforeRename = HeadOfSource();
            RunInSource("mv " + id + " " + id + "~");
            File.WriteAllText(Path.Combine(_sourceRepo, id + "~", "Renamed.cs"), "// renamed\n");
            RunInSource("add -A");
            RunInSource("commit -qm rename");
            string head = HeadOfSource();

            PluginPackageSource source = CloneAndAttach();

            string tildeFolder = id + PluginManifest.HIDDEN_FOLDER_SUFFIX;
            Assert.IsTrue(source.TryPluginTreeHash(id, tildeFolder, head, out string headHash, out string headReason), headReason);
            Assert.AreEqual(40, headHash.Length);

            // 改名前那次提交里没有 <id>~：要按 <id> 问到，且与分支头不是同一棵树
            Assert.IsTrue(source.TryPluginTreeHash(id, tildeFolder, beforeRename, out string oldHash, out string oldReason), oldReason);
            Assert.AreNotEqual(headHash, oldHash);
            GitRunResult direct = GitProcessUtility.Run(null, _workspace, "rev-parse --verify " + beforeRename + ":" + id, 30000);
            Assert.IsTrue(direct.Ok, direct.FailureReason());
            Assert.AreEqual(direct.StandardOutput.Trim(), oldHash);

            // 反方向同理：分支头首选目录给成改名前的写法，也要回落到 <id>~
            Assert.IsTrue(source.TryPluginTreeHash(id, id, head, out string fallbackHash, out string fallbackReason), fallbackReason);
            Assert.AreEqual(headHash, fallbackHash);

            Assert.IsFalse(source.TryPluginTreeHash("../escape", null, "HEAD", out string badHash, out string badReason));
            Assert.IsNull(badHash);
            StringAssert.Contains("不符合字符集", badReason);
        }

        private PluginPackageSource NewSource()
        {
            return new PluginPackageSource(_workspace, RepoUrl(), Branch, null);
        }

        private PluginPackageSource CloneAndAttach()
        {
            PluginPackageSource source = NewSource();
            Assert.IsTrue(source.EnsureClone(out string cloneReason), cloneReason);
            Assert.IsTrue(source.EnsureBranchAttached(out string attachReason), attachReason);
            return source;
        }

        private static List<string> PathsOf(List<PluginPackageSource.TreeBlob> blobs)
        {
            var paths = new List<string>(blobs.Count);
            for (int i = 0; i < blobs.Count; i++) paths.Add(blobs[i].Path);
            return paths;
        }

        private static string ObjectIdOf(List<PluginPackageSource.TreeBlob> blobs, string path)
        {
            for (int i = 0; i < blobs.Count; i++)
            {
                if (string.Equals(blobs[i].Path, path, StringComparison.Ordinal)) return blobs[i].ObjectId;
            }

            Assert.Fail("夹具里缺 " + path);
            return null;
        }

        private string RepoUrl()
        {
            return "file:///" + _sourceRepo.Replace('\\', '/');
        }

        private string ReadSymbolicRef()
        {
            GitRunResult result = GitProcessUtility.Run(null, _workspace, "symbolic-ref -q HEAD", 30000);
            return result.Ok ? result.StandardOutput.Trim() : string.Empty;
        }

        private void RunInWorkspace(string arguments)
        {
            GitRunResult result = GitProcessUtility.Run(null, _workspace, arguments, 60000);
            Assert.IsTrue(result.Ok, $"{arguments} 失败：{result.FailureReason()}");
        }

        private int CountAheadOfOrigin()
        {
            GitRunResult result = GitProcessUtility.Run(null, _workspace,
                "rev-list --count refs/remotes/origin/" + Branch + "..HEAD", 60000);
            Assert.IsTrue(result.Ok, result.FailureReason());
            int count;
            Assert.IsTrue(int.TryParse(result.StandardOutput.Trim(), out count), result.StandardOutput);
            return count;
        }

        private void BuildSourceRepo()
        {
            Directory.CreateDirectory(_sourceRepo);
            foreach (string id in PluginIds)
            {
                string folder = Path.Combine(_sourceRepo, id);
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, id + PluginManifest.MANIFEST_SUFFIX), "{\"id\":\"" + id + "\"}");
                File.WriteAllText(Path.Combine(folder, "Code.cs"), "// " + id + "\n");
            }

            string hiddenFolder = Path.Combine(_sourceRepo, HiddenPluginFolder);
            Directory.CreateDirectory(hiddenFolder);
            File.WriteAllText(Path.Combine(hiddenFolder, HiddenPluginId + PluginManifest.MANIFEST_SUFFIX),
                "{\"id\":\"" + HiddenPluginId + "\"}");
            File.WriteAllText(Path.Combine(hiddenFolder, "Code.cs"), "// " + HiddenPluginId + "\n");

            File.WriteAllText(Path.Combine(_sourceRepo, "package.json"),
                "{\"name\":\"com.moirai.framework.plugin\",\"version\":\"1.0.0\"}");
            File.WriteAllText(Path.Combine(_sourceRepo, "README.md"), "# 分支说明\n");
            File.WriteAllText(Path.Combine(_sourceRepo, "package.json.meta"), "fileFormatVersion: 2\n");

            RunInSource("init -q -b " + Branch + " .");
            RunInSource("config user.email pm@test.local");
            RunInSource("config user.name pm");
            RunInSource("add -A");
            RunInSource("commit -qm fixture");
        }

        /// <summary>
        /// 把某插件的清单写成可解析的样子并提交一次：版本历史用例靠它造多次改动。
        /// </summary>
        /// <remarks>顺带往 <c>Code.cs</c> 追加一行——同一版本连提两次时，光写清单会"没有改动"提交失败。<paramref name="folder"/> 留空即与 id 同名；带 <c>~</c> 的宿主目录要显式给。</remarks>
        private void CommitManifest(string id, string version, string folder = null)
        {
            string pluginFolder = Path.Combine(_sourceRepo, folder ?? id);
            Directory.CreateDirectory(pluginFolder);
            File.WriteAllText(Path.Combine(pluginFolder, id + PluginManifest.MANIFEST_SUFFIX),
                "{\"id\":\"" + id + "\",\"name\":\"" + id + "\",\"version\":\"" + version + "\"," +
                "\"minUnityVersion\":\"2022.3.0\",\"minFrameworkVersion\":\"1.0.0\"}");
            File.AppendAllText(Path.Combine(pluginFolder, "Code.cs"), "// " + version + "\n");

            RunInSource("add -A");
            RunInSource("commit -qm \"" + id + " " + version + "\"");
        }

        private string HeadOfSource()
        {
            GitRunResult result = GitProcessUtility.Run(null, _sourceRepo, "rev-parse HEAD", 30000);
            Assert.IsTrue(result.Ok, result.FailureReason());
            return result.StandardOutput.Trim();
        }

        private void RunInSource(string arguments)
        {
            GitRunResult result = GitProcessUtility.Run(null, _sourceRepo, arguments, 60000);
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
