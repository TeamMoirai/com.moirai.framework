using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Moirai.Atropos.PackageManager
{
    /// <summary>
    /// 分支作包源的 git 侧：部分克隆、按目录的稀疏检出与只读取文。
    /// </summary>
    /// <remarks>
    /// 读侧一律走 <c>HEAD</c>：fetch 之后要再摆正一次分支才看得见新提交，编排层的顺序按此排。<br />
    /// 落点已在但不是工作树时判红停手，绝不就地 <c>git init</c>，也绝不删用户目录。<br />
    /// 进 git 的目录名先过 <see cref="PluginManifest.IsValidSourceFolderName"/>（合法 id，可带一个尾 <c>~</c>），树路径先过 <see cref="IsSafeTreePath"/>：两处都是注入面；
    /// 目录名一律由调用方按清单的来源给出，本层不由 id 拼。<br />
    /// 稀疏检出的"既不下载"只在真远端可判：本地 <c>file://</c> 夹具会报 "filtering not recognized by server" 并回全量 blob，
    /// 因此这里能判的是勾选外的目录不物化，以及部分克隆过滤器已写进配置。<br />
    /// 稀疏集按目录给模式（非 cone）：分支根的散文件——开发用的说明与 <c>.meta</c>——不物化到工作树，
    /// 需要根 <c>package.json</c> 时走 blob 读取而不是读盘。<br />
    /// 旧检出可能是 cone 模式（cone 会强制物化根文件），建检出时按现有勾选就地换成按目录模式。
    /// </remarks>
    internal sealed class PluginPackageSource
    {
        // 非 cone 模式下空模式表等于"全选"：空勾选集用一个匹配不到任何路径的模式钉住
        private const string NOTHING_PATTERN = "/.moirai-no-selection/";

        private const int CLONE_TIMEOUT_MILLISECONDS = 180000;
        private const int FETCH_TIMEOUT_MILLISECONDS = 180000;
        private const int QUERY_TIMEOUT_MILLISECONDS = 60000;

        // 列清单历史时只看最近这些次改动：一次开下拉对每个版本跑一条 git，更早的版本基本没人装
        private const int HISTORY_SCAN_LIMIT = 50;

        /// <summary>
        /// 一条树路径与它在修订里的对象号。
        /// </summary>
        internal readonly struct TreeBlob
        {
            /// <summary>仓库内的树路径。</summary>
            internal readonly string Path;

            /// <summary>该路径在修订里的 blob 对象号。</summary>
            internal readonly string ObjectId;

            internal TreeBlob(string path, string objectId)
            {
                Path = path;
                ObjectId = objectId;
            }
        }

        private readonly string _workingDirectory;
        private readonly string _repoUrl;
        private readonly string _branch;
        private readonly string _gitPath;

        internal PluginPackageSource(string workingDirectory, string repoUrl, string branch, string gitPath)
        {
            if (string.IsNullOrEmpty(workingDirectory)) throw new ArgumentException("落点目录不能为空", nameof(workingDirectory));
            if (string.IsNullOrEmpty(branch)) throw new ArgumentException("分支名不能为空", nameof(branch));

            _workingDirectory = Path.GetFullPath(workingDirectory);
            _repoUrl = repoUrl ?? string.Empty;
            _branch = branch;
            _gitPath = gitPath;
        }

        /// <summary>
        /// 分支名与源地址的形状守卫：任何拼进 git 的标识都先在这里收住。
        /// </summary>
        private bool TryGuardNames(out string failureReason, bool requireRepoUrl)
        {
            if (!IsSafeBranchName(_branch))
            {
                failureReason = $"分支名 '{_branch}' 不合约定：只许字母数字与 . _ - /，不得以 - . / 开头、不得含 ..";
                return false;
            }

            if (requireRepoUrl && !IsSafeRepoUrl(_repoUrl))
            {
                failureReason = "源地址形状不合约定：不得以 - 开头（会被当选项），不得含引号与控制字符";
                return false;
            }

            failureReason = null;
            return true;
        }

        /// <summary>
        /// 分支名可否原样拼进 git：拒选项形状、空白与上跳段。
        /// </summary>
        private static bool IsSafeBranchName(string branch)
        {
            if (string.IsNullOrEmpty(branch)) return false;
            if (branch[0] == '-' || branch[0] == '.' || branch[0] == '/') return false;
            if (branch[branch.Length - 1] == '/' || branch[branch.Length - 1] == '.') return false;
            if (branch.IndexOf("..", StringComparison.Ordinal) >= 0) return false;

            for (int i = 0; i < branch.Length; i++)
            {
                char c = branch[i];
                bool allowed = (c >= 'a' && c <= 'z')
                               || (c >= 'A' && c <= 'Z')
                               || (c >= '0' && c <= '9')
                               || c == '.' || c == '_' || c == '-' || c == '/';
                if (!allowed) return false;
            }

            return true;
        }

        /// <summary>
        /// 源地址可否安全加引号交给 git。
        /// </summary>
        private static bool IsSafeRepoUrl(string repoUrl)
        {
            if (string.IsNullOrEmpty(repoUrl) || repoUrl[0] == '-') return false;

            for (int i = 0; i < repoUrl.Length; i++)
            {
                char c = repoUrl[i];
                if (c == '"' || char.IsControl(c)) return false;
            }

            return true;
        }

        /// <summary>落点工作树目录。</summary>
        internal string WorkingDirectory => _workingDirectory;

        /// <summary>分支名。</summary>
        internal string Branch => _branch;

        /// <summary>落点目录存在。</summary>
        internal bool WorkspaceExists => Directory.Exists(_workingDirectory);

        /// <summary>落点存在且是 git 工作树。</summary>
        internal bool IsGitWorkspace => WorkspaceExists && Directory.Exists(Path.Combine(_workingDirectory, ".git"));

        /// <summary>
        /// 按需建检出：部分克隆 + 不物化 + 单分支，稀疏集初始钉成空集。
        /// </summary>
        internal bool EnsureClone(out string failureReason)
        {
            if (Directory.Exists(_workingDirectory))
            {
                if (IsGitWorkspace)
                {
                    // 旧检出可能是 cone 模式：它强制物化分支根的散文件，这里按现有勾选就地换成按目录模式
                    return MigrateConeSparseCheckout(out failureReason);
                }

                failureReason = $"落点目录已存在但不是 git 工作树，工具不会就地 init 也不会删除：{_workingDirectory}";
                return false;
            }

            if (string.IsNullOrEmpty(_repoUrl))
            {
                failureReason = "源地址为空，无法建检出";
                return false;
            }

            if (!TryGuardNames(out string nameReason, true))
            {
                failureReason = nameReason;
                return false;
            }

            string parent = Path.GetDirectoryName(_workingDirectory);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

            GitRunResult clone = GitProcessUtility.Run(_gitPath, parent,
                $"clone --filter=blob:none --no-checkout --single-branch --branch {GitProcessUtility.Quote(_branch)} " +
                $"{GitProcessUtility.Quote(_repoUrl)} {GitProcessUtility.Quote(_workingDirectory)}",
                CLONE_TIMEOUT_MILLISECONDS);
            if (!clone.Ok)
            {
                failureReason = $"建检出失败：{clone.FailureReason()}";
                return false;
            }

            GitRunResult init = RunSparse("sparse-checkout init --no-cone", out string initReason);
            if (!init.Ok)
            {
                failureReason = initReason;
                return false;
            }

            // 空稀疏集也得显式钉住：非 cone 模式下空模式表等于全选，根文件会随 checkout 落盘
            return ApplySparsePaths(Array.Empty<string>(), out failureReason);
        }

        /// <summary>
        /// 把旧检出的 cone 稀疏集换成按目录的稀疏集：cone 会强制物化分支根的散文件（说明与 <c>.meta</c>）。
        /// </summary>
        /// <remarks>只沿用 cone 模式里勾选的目录名；撤下根文件若会覆写手改，git 自己会拒绝，不静默丢内容。</remarks>
        private bool MigrateConeSparseCheckout(out string failureReason)
        {
            GitRunResult cone = RunQuery("config --get core.sparseCheckoutCone", out string value, out _);
            if (!cone.Ok || !string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase))
            {
                failureReason = null;
                return true;
            }

            return ApplySparsePaths(SelectedFoldersInConePatterns(), out failureReason);
        }

        /// <summary>
        /// 从 cone 模式的模式表里取勾选的目录名；cone 的 <c>/*</c> 与 <c>!/*/</c> 落不进来。
        /// </summary>
        private List<string> SelectedFoldersInConePatterns()
        {
            var ids = new List<string>();
            string path = Path.Combine(_workingDirectory, ".git", "info", "sparse-checkout");
            if (!File.Exists(path)) return ids;

            List<string> lines = SplitLines(File.ReadAllText(path));
            for (int i = 0; i < lines.Count; i++)
            {
                string pattern = lines[i].Trim();
                if (pattern.Length < 3 || pattern[0] != '/' || pattern[pattern.Length - 1] != '/') continue;

                string folder = pattern.Substring(1, pattern.Length - 2);
                if (PluginManifest.IsValidSourceFolderName(folder)) ids.Add(folder);
            }

            return ids;
        }

        /// <summary>
        /// 摆正分支：把本地分支对齐到 origin 上的分支，并物化当前勾选集内的文件。
        /// </summary>
        internal bool EnsureBranchAttached(out string failureReason)
        {
            if (!IsGitWorkspace)
            {
                failureReason = "落点还不是 git 工作树，先建检出";
                return false;
            }

            if (!TryGuardNames(out failureReason, false)) return false;

            // --no-checkout 的克隆已经建好 refs/heads/<branch> 却留空工作树：HEAD 已诞生不等于分支已摆正，
            // 因此这里一律走一次 checkout——已在目标分支且内容一致时 git 自己会跳过写入。
            GitRunResult remoteRef = RunQuery($"rev-parse --verify --quiet refs/remotes/origin/{_branch}", out _, out _);
            if (!remoteRef.Ok)
            {
                failureReason = $"origin 上没有分支 '{_branch}'";
                return false;
            }

            // 检出只是远端分支的缓存：一律强制摆正到 origin 那份。
            // 本地未推送的提交与未提交改动直接丢弃（-f 连同挡路的未跟踪文件一起覆盖），冲突时就地重置，不询问。
            GitRunResult checkout = RunQuery(
                $"checkout -f -B {GitProcessUtility.Quote(_branch)} {GitProcessUtility.Quote("refs/remotes/origin/" + _branch)}",
                out _, out _);
            if (!checkout.Ok)
            {
                failureReason = $"摆正分支 '{_branch}' 失败：{checkout.FailureReason()}";
                return false;
            }

            failureReason = null;
            return true;
        }

        /// <summary>
        /// 取分支头，只拉 commit 与 tree。
        /// </summary>
        internal bool Fetch(out string failureReason)
        {
            if (!TryGuardNames(out failureReason, false)) return false;

            GitRunResult result = RunQuery($"fetch --filter=blob:none origin {GitProcessUtility.Quote(_branch)}", out _, out _);
            failureReason = result.Ok ? null : $"fetch 失败：{result.FailureReason()}";
            return result.Ok;
        }

        /// <summary>
        /// 取当前 HEAD 的提交号。
        /// </summary>
        internal bool TryHeadCommit(out string commit, out string failureReason)
        {
            GitRunResult result = RunQuery("rev-parse HEAD", out string text, out _);
            commit = text.Trim();
            failureReason = result.Ok ? null : $"读 HEAD 失败：{result.FailureReason()}";
            return result.Ok;
        }

        /// <summary>
        /// 列某修订下的全部文件，一并给出对象号；勾选外的目录也在。
        /// </summary>
        /// <remarks>只读 tree、不取正文：列一遍不会让任何文件落到本地。</remarks>
        internal bool TryListBlobs(string revision, out List<TreeBlob> blobs, out string failureReason)
        {
            blobs = null;
            if (!IsSafeRevision(revision))
            {
                failureReason = $"修订不合约定：'{revision}'";
                return false;
            }

            GitRunResult result = RunQuery($"ls-tree -r {GitProcessUtility.Quote(revision)}", out string text, out _);
            if (!result.Ok)
            {
                failureReason = $"列树失败：{result.FailureReason()}";
                return false;
            }

            var found = new List<TreeBlob>();
            List<string> lines = SplitLines(text);
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                int tab = line.IndexOf('\t');
                if (tab < 0) continue;

                string[] fields = line.Substring(0, tab).Split(' ');
                if (fields.Length < 3 || !string.Equals(fields[1], "blob", StringComparison.Ordinal)) continue;

                string objectId = fields[2];
                if (!IsSafeObjectId(objectId))
                {
                    failureReason = $"树里的对象号不合形状：'{objectId}'";
                    return false;
                }

                found.Add(new TreeBlob(line.Substring(tab + 1), objectId));
            }

            blobs = found;
            failureReason = null;
            return true;
        }

        /// <summary>
        /// 把这一批对象补到本地：先问一次缺哪些，缺的用一条 fetch 一起取回。
        /// </summary>
        /// <remarks>逐份读会让每个缺的对象各触发一次网络往返；这里把缺的对象合成一个请求。</remarks>
        internal bool TryEnsureBlobsPresent(string revision, IReadOnlyList<string> objectIds, out string failureReason)
        {
            if (!TryFindMissingObjects(revision, objectIds, out List<string> missing, out failureReason)) return false;
            if (missing.Count == 0) return true;

            return TryFetchObjects(missing, out failureReason);
        }

        /// <summary>
        /// 批量读对象正文：一条 git 进程读完这一批。
        /// </summary>
        /// <remarks>正文按响应头声明的字节数切分，因此 <see cref="GitProcessUtility.RunWithInput"/> 整段取回而不按行收口。<br />
        /// 本地仍缺的对象会在这里逐个惰性取包，调用方应先走 <see cref="TryEnsureBlobsPresent"/>。</remarks>
        internal bool TryReadBlobs(IReadOnlyList<string> objectIds, out Dictionary<string, string> textByObjectId,
            out string failureReason)
        {
            textByObjectId = null;
            if (objectIds == null || objectIds.Count == 0)
            {
                textByObjectId = new Dictionary<string, string>(StringComparer.Ordinal);
                failureReason = null;
                return true;
            }

            var request = new StringBuilder();
            for (int i = 0; i < objectIds.Count; i++)
            {
                if (!IsSafeObjectId(objectIds[i]))
                {
                    failureReason = $"对象号不合形状：'{objectIds[i]}'";
                    return false;
                }

                request.Append(objectIds[i]).Append('\n');
            }

            GitRunResult result = GitProcessUtility.RunWithInput(_gitPath, _workingDirectory, "cat-file --batch --buffer",
                QUERY_TIMEOUT_MILLISECONDS, request.ToString());
            if (!result.Ok)
            {
                failureReason = $"批量取文失败：{result.FailureReason()}";
                return false;
            }

            var parsed = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!TryParseBatchOutput(result.StandardOutput, parsed, out failureReason)) return false;

            textByObjectId = parsed;
            return true;
        }

        /// <summary>
        /// 从某修订的可达对象里挑出本地还没有的那些。
        /// </summary>
        /// <remarks>只认 <c>--missing=print</c> 的标记行；探测本身不发惰性取包请求，因此不联网。</remarks>
        private bool TryFindMissingObjects(string revision, IReadOnlyList<string> objectIds, out List<string> missing,
            out string failureReason)
        {
            missing = null;
            if (!IsSafeRevision(revision))
            {
                failureReason = $"修订不合约定：'{revision}'";
                return false;
            }

            for (int i = 0; objectIds != null && i < objectIds.Count; i++)
            {
                if (!IsSafeObjectId(objectIds[i]))
                {
                    failureReason = $"对象号不合形状：'{objectIds[i]}'";
                    return false;
                }
            }

            GitRunResult result = RunQuery(
                $"rev-list --objects --missing=print --no-walk {GitProcessUtility.Quote(revision)}",
                out string text, out _);
            if (!result.Ok)
            {
                failureReason = $"探测本地对象失败：{result.FailureReason()}";
                return false;
            }

            var absent = new HashSet<string>(StringComparer.Ordinal);
            List<string> lines = SplitLines(text);
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                if (line.Length < 2 || line[0] != '?') continue;

                int end = line.IndexOf(' ', 1);
                absent.Add(end < 0 ? line.Substring(1) : line.Substring(1, end - 1));
            }

            var found = new List<string>();
            for (int i = 0; objectIds != null && i < objectIds.Count; i++)
            {
                if (absent.Contains(objectIds[i])) found.Add(objectIds[i]);
            }

            missing = found;
            failureReason = null;
            return true;
        }

        /// <summary>
        /// 把一批对象从远端一次取回。
        /// </summary>
        /// <remarks>对象号先过字符集——这里唯一一处把对象号拼进命令行。<br />
        /// 不带过滤器：要取的就是 blob 本体，<c>blob:none</c> 在这里自相矛盾，服务端真按它裁剪就把整单裁空了。</remarks>
        private bool TryFetchObjects(IReadOnlyList<string> objectIds, out string failureReason)
        {
            var quoted = new List<string>(objectIds.Count);
            for (int i = 0; i < objectIds.Count; i++)
            {
                if (!IsSafeObjectId(objectIds[i]))
                {
                    failureReason = $"对象号不合形状：'{objectIds[i]}'";
                    return false;
                }

                quoted.Add(objectIds[i]);
            }

            GitRunResult result = RunQuery(
                "fetch --no-tags origin " + string.Join(" ", quoted), out _, out _);
            failureReason = result.Ok ? null : $"取清单内容失败：{result.FailureReason()}";
            return result.Ok;
        }

        /// <summary>
        /// 按 <c>cat-file --batch</c> 的「头行 + 声明字节数正文」切分整段输出。
        /// </summary>
        /// <remarks>取不到的对象回一行「<c>&lt;oid&gt; missing</c>」并继续下一条：跳过它，其余条目照收，
        /// 缺的那份交给调用方的逐份重读兜底（<see cref="TryReadBlobs"/> 的 remarks）。<br />
        /// internal：解析器用例直调（private→internal 走 InternalsVisibleTo 测试接缝，见 CONTRIBUTING.md）。</remarks>
        internal static bool TryParseBatchOutput(string output, Dictionary<string, string> textByObjectId,
            out string failureReason)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(output ?? string.Empty);
            int position = 0;
            while (position < bytes.Length)
            {
                int lineEnd = Array.IndexOf(bytes, (byte)'\n', position);
                if (lineEnd < 0)
                {
                    failureReason = "批量取文的输出以半行结尾";
                    return false;
                }

                string header = Encoding.ASCII.GetString(bytes, position, lineEnd - position);
                position = lineEnd + 1;

                string[] fields = header.Split(' ');

                // 「<oid> missing」没有正文段，也不占后续字节位；形状不对的伪 missing 行仍按坏头拒绝
                if (fields.Length == 2 && string.Equals(fields[1], "missing", StringComparison.Ordinal))
                {
                    if (IsSafeObjectId(fields[0])) continue;

                    failureReason = $"批量取文的缺失行不合形状：'{header}'";
                    return false;
                }

                if (fields.Length != 3 || !string.Equals(fields[1], "blob", StringComparison.Ordinal)
                    || !int.TryParse(fields[2], out int size) || size < 0 || position + size > bytes.Length)
                {
                    failureReason = $"批量取文的输出头不合形状：'{header}'";
                    return false;
                }

                if (!IsSafeObjectId(fields[0]))
                {
                    failureReason = $"批量取文的对象号不合形状：'{fields[0]}'";
                    return false;
                }

                textByObjectId[fields[0]] = Encoding.UTF8.GetString(bytes, position, size);
                position += size;

                // 正文与下一条头行之间隔一个换行；最后一条可能没有。
                if (position < bytes.Length && bytes[position] == (byte)'\n') position++;
            }

            failureReason = null;
            return true;
        }

        /// <summary>
        /// 对象号可否原样拼进 git：只收 40 或 64 位十六进制。
        /// </summary>
        private static bool IsSafeObjectId(string objectId)
        {
            if (objectId == null || (objectId.Length != 40 && objectId.Length != 64)) return false;

            for (int i = 0; i < objectId.Length; i++)
            {
                char c = objectId[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }

            return true;
        }

        /// <summary>
        /// 读一个树路径在 HEAD 上的文本内容。
        /// </summary>
        internal bool TryReadBlob(string treePath, out string text, out string failureReason)
        {
            return TryReadBlobAt(treePath, "HEAD", out text, out failureReason);
        }

        /// <summary>
        /// 读某修订下一个树路径的文本内容（装历史版本得看那一次写下的清单）。
        /// </summary>
        internal bool TryReadBlobAt(string treePath, string revision, out string text, out string failureReason)
        {
            text = null;
            if (!IsSafeTreePath(treePath) || !IsSafeRevision(revision))
            {
                failureReason = $"树路径或修订不合约定：'{treePath}' @ '{revision}'";
                return false;
            }

            GitRunResult result = RunQuery($"show {GitProcessUtility.Quote(revision + ":" + treePath)}", out string body, out _);
            if (!result.Ok)
            {
                failureReason = $"读 '{treePath}' @ '{revision}' 失败：{result.FailureReason()}";
                return false;
            }

            text = body;
            failureReason = null;
            return true;
        }

        /// <summary>
        /// 取某修订下某路径的 tree 或 blob 哈希，路径不在该修订时判非。
        /// </summary>
        internal bool TryTreeHash(string treePath, string revision, out string hash, out string failureReason)
        {
            hash = null;
            if (!IsSafeTreePath(treePath) || !IsSafeRevision(revision))
            {
                failureReason = $"树路径或修订不合约定：'{treePath}' @ '{revision}'";
                return false;
            }

            GitRunResult result = RunQuery($"rev-parse --verify {GitProcessUtility.Quote(revision + ":" + treePath)}", out string body, out _);
            if (!result.Ok)
            {
                failureReason = $"'{treePath}' 不在 {revision}：{result.FailureReason()}";
                return false;
            }

            hash = body.Trim();
            failureReason = null;
            return true;
        }

        /// <summary>
        /// 取某修订下插件宿主目录的 tree 哈希：先问 <paramref name="preferredFolder"/>，那一次提交里不在时再问另一种合法写法。
        /// </summary>
        /// <remarks>目录改名前后是两种写法：改名前装的包，账本记的那次提交下目录还是 <c>&lt;id&gt;/</c>，分支头已经是 <c>&lt;id&gt;~/</c>——
        /// 两边各按自己那次提交里在场的目录取，才比得出"内容变没变"。两种写法同时在场的提交取 <paramref name="preferredFolder"/> 那一个。</remarks>
        internal bool TryPluginTreeHash(string pluginId, string preferredFolder, string revision, out string hash, out string failureReason)
        {
            hash = null;
            if (!PluginManifest.IsValidId(pluginId))
            {
                failureReason = $"插件标识 '{pluginId}' 不符合字符集 [a-z0-9._-]，不交给 git";
                return false;
            }

            string first = PluginManifest.IsValidSourceFolderName(preferredFolder) && PluginManifest.IsHomeFolder(preferredFolder, pluginId)
                ? preferredFolder
                : pluginId;
            string second = string.Equals(first, pluginId, StringComparison.Ordinal)
                ? pluginId + PluginManifest.HIDDEN_FOLDER_SUFFIX
                : pluginId;

            if (TryTreeHash(first, revision, out hash, out string firstReason)
                || TryTreeHash(second, revision, out hash, out _))
            {
                failureReason = null;
                return true;
            }

            // 两边都不在：报首选那一个的原因，它说的是调用方认知里的目录
            failureReason = firstReason;
            return false;
        }

        /// <summary>
        /// 列某份清单历史上出现过的版本：每版本取最新那次修订，新的在前。
        /// </summary>
        /// <remarks>只看最近 <c>HISTORY_SCAN_LIMIT</c> 次改动，且同版本合并——一次开出版本下拉要对每个候选跑一条 git。<br />
        /// 按清单当前的树路径列（<paramref name="manifestTreePath"/>，取 <see cref="PluginManifest.SourcePath"/>）：目录改名之后的提交才算，改名之前的不追——
        /// 追改名要 <c>--follow</c>，那会逐个取清单正文做相似度，部分克隆下一离线就断。</remarks>
        internal bool TryListManifestHistory(string manifestTreePath, out List<PluginVersionRevision> history, out string failureReason)
        {
            history = null;
            if (!IsSafeManifestTreePath(manifestTreePath))
            {
                failureReason = $"清单树路径 '{manifestTreePath}' 不符合约定：<id>/<id>.plugin.json，宿主目录可带一个尾 ~";
                return false;
            }

            GitRunResult result = RunQuery(
                $"log --format=%H -n {HISTORY_SCAN_LIMIT} -- {GitProcessUtility.Quote(manifestTreePath)}",
                out string text, out _);
            if (!result.Ok)
            {
                failureReason = $"列 '{manifestTreePath}' 的历史失败：{result.FailureReason()}";
                return false;
            }

            List<string> revisions = SplitLines(text);
            var seenVersions = new HashSet<string>(StringComparer.Ordinal);
            var found = new List<PluginVersionRevision>();

            for (int i = 0; i < revisions.Count; i++)
            {
                if (!TryReadBlobAt(manifestTreePath, revisions[i], out string json, out _)) continue;
                if (!PluginManifest.TryParse(manifestTreePath, json, out PluginManifest manifest, out _)) continue;
                if (!seenVersions.Add(manifest.version)) continue;

                found.Add(new PluginVersionRevision(manifest.version, revisions[i], i == 0));
            }

            history = found;
            failureReason = null;
            return true;
        }

        /// <summary>
        /// 清单树路径可否交给 git：形状须是 <c>&lt;宿主目录&gt;/&lt;id&gt;.plugin.json</c>（宿主目录是 id 或 id 加尾 <c>~</c>），且无选项形状、绝对形状与上跳段。
        /// </summary>
        private static bool IsSafeManifestTreePath(string treePath)
        {
            if (!IsSafeTreePath(treePath)) return false;
            if (!PluginCatalog.TrySplitManifestPath(treePath, out string folder, out string id)) return false;

            return PluginManifest.IsValidId(id) && PluginManifest.IsHomeFolder(folder, id);
        }

        /// <summary>
        /// 把这些插件宿主目录按指定修订物化进工作树：装历史版本用。
        /// </summary>
        /// <remarks>走 <c>restore --worktree</c> 而不是 <c>checkout</c>——后者会把内容写进索引，落点工作树的 git status 就脏了。<br />
        /// 目录名是清单的宿主目录（<c>&lt;id&gt;</c> 或 <c>&lt;id&gt;~</c>），由调用方按目录给出；路径一律取自 git 自己列出的清单，再过一遍 <see cref="IsSafeTreePath"/> 才拼进命令行。</remarks>
        internal bool TryMaterializeAt(string revision, IReadOnlyList<string> folders, out string failureReason)
        {
            if (!IsSafeRevision(revision))
            {
                failureReason = $"修订不合约定：'{revision}'";
                return false;
            }

            var paths = new List<string>();
            for (int i = 0; folders != null && i < folders.Count; i++)
            {
                string folder = folders[i];
                if (!PluginManifest.IsValidSourceFolderName(folder))
                {
                    failureReason = $"目录名 '{folder}' 不符合字符集 [a-z0-9._-]（可带一个尾 ~），不交给 git";
                    return false;
                }

                GitRunResult listed = RunQuery(
                    $"ls-tree -r --name-only {GitProcessUtility.Quote(revision)} -- {GitProcessUtility.Quote(folder + "/")}",
                    out string text, out _);
                if (!listed.Ok)
                {
                    failureReason = $"{folder} 在 {revision} 里列不出文件：{listed.FailureReason()}";
                    return false;
                }

                paths.AddRange(SplitLines(text));
            }

            if (paths.Count == 0)
            {
                failureReason = null;
                return true;
            }

            var quoted = new List<string>(paths.Count);
            for (int i = 0; i < paths.Count; i++)
            {
                if (!IsSafeTreePath(paths[i]))
                {
                    failureReason = $"修订里的路径不合约定：'{paths[i]}'";
                    return false;
                }

                quoted.Add(GitProcessUtility.Quote(paths[i]));
            }

            GitRunResult restored = RunSparse(
                $"restore --source={GitProcessUtility.Quote(revision)} --worktree -- " + string.Join(" ", quoted),
                out failureReason);
            return restored.Ok;
        }

        /// <summary>
        /// 把稀疏勾选集换成这批插件宿主目录：只物化这些目录，分支根的散文件（说明与 <c>.meta</c>）一律不进工作树。
        /// </summary>
        /// <remarks>目录名是清单的宿主目录（<c>&lt;id&gt;</c> 或 <c>&lt;id&gt;~</c>），由调用方按目录给出。</remarks>
        internal bool ApplySparsePaths(IReadOnlyList<string> folders, out string failureReason)
        {
            if (folders == null)
            {
                failureReason = "勾选集为空引用";
                return false;
            }

            var quoted = new List<string>();
            for (int i = 0; i < folders.Count; i++)
            {
                string folder = folders[i];
                if (!PluginManifest.IsValidSourceFolderName(folder))
                {
                    failureReason = $"目录名 '{folder}' 不符合字符集 [a-z0-9._-]（可带一个尾 ~），不交给 git";
                    return false;
                }

                // 前导斜杠把模式钉在仓库根：不带它会在任意深度命中同名目录
                quoted.Add(GitProcessUtility.Quote("/" + folder + "/"));
            }

            string arguments = quoted.Count == 0
                ? "sparse-checkout set --no-cone " + GitProcessUtility.Quote(NOTHING_PATTERN)
                : "sparse-checkout set --no-cone " + string.Join(" ", quoted);

            GitRunResult result = RunQuery(arguments, out _, out _);
            failureReason = result.Ok ? null : $"设置勾选集失败：{result.FailureReason()}";
            return result.Ok;
        }

        /// <summary>
        /// 修订可否交给 git：拒绝空、选项形状、空白与 <c>: ~ ^</c>（会与 <c>&lt;rev&gt;:&lt;path&gt;</c> 或修订运算符混义）。
        /// </summary>
        private static bool IsSafeRevision(string revision)
        {
            if (string.IsNullOrEmpty(revision) || revision[0] == '-') return false;

            for (int i = 0; i < revision.Length; i++)
            {
                char c = revision[i];
                if (char.IsWhiteSpace(c) || c == ':' || c == '~' || c == '^') return false;
            }

            return true;
        }

        /// <summary>
        /// 树路径可否交给 git：拒绝选项形状、绝对形状与上跳段。
        /// </summary>
        private static bool IsSafeTreePath(string treePath)
        {
            if (string.IsNullOrEmpty(treePath)) return false;
            if (treePath[0] == '-' || treePath[0] == '/' || treePath[0] == '\\') return false;
            if (treePath.IndexOf('\\') >= 0) return false;

            string[] segments = treePath.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i] == ".." || segments[i].Length == 0) return false;
            }

            return true;
        }

        private static List<string> SplitLines(string text)
        {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(text)) return lines;

            string[] parts = text.Replace('\r', '\n').Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length > 0) lines.Add(parts[i]);
            }

            return lines;
        }

        private GitRunResult RunQuery(string arguments, out string standardOutput, out string failureReason)
        {
            GitRunResult result = GitProcessUtility.Run(_gitPath, _workingDirectory, arguments, QUERY_TIMEOUT_MILLISECONDS);
            standardOutput = result.StandardOutput;
            failureReason = result.Ok ? null : result.FailureReason();
            return result;
        }

        private GitRunResult RunSparse(string arguments, out string failureReason)
        {
            GitRunResult result = GitProcessUtility.Run(_gitPath, _workingDirectory, arguments, QUERY_TIMEOUT_MILLISECONDS);
            failureReason = result.Ok ? null : $"{arguments} 失败：{result.FailureReason()}";
            return result;
        }
    }
}
