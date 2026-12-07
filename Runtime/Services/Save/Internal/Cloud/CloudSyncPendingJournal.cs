using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Moirai.Atropos;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 待同步意图类别。
    /// </summary>
    internal enum ECloudSyncIntentKind : byte
    {
        /// <summary>推送镜像当前内容到远端。</summary>
        Upload,

        /// <summary>删除远端单键。</summary>
        DeleteKey,

        /// <summary>删除远端前缀（目录级；空前缀 = 清空整个远端命名空间）。</summary>
        DeletePrefix,
    }

    /// <summary>
    /// 待同步意图（类别 + 云端键/前缀）。
    /// </summary>
    internal readonly struct CloudSyncIntent
    {
        /// <summary>意图类别。</summary>
        public readonly ECloudSyncIntentKind Kind;

        /// <summary>云端键或前缀。</summary>
        public readonly string Key;

        public CloudSyncIntent(ECloudSyncIntentKind kind, string key)
        {
            Kind = kind;
            Key = key;
        }
    }

    /// <summary>
    /// 云存档待同步日志（<c>&lt;存档数据根&gt;/.cloud-sync.pending</c>，UTF-8 文本，每行 <c>Kind\tKey</c>）。
    /// </summary>
    /// <remarks>
    /// 意图先于数据落盘：进程在镜像提交与远端回传之间崩溃时，下次启动经 <see cref="Load"/> 复原意图继续补传。 <br />
    /// 完整写入必以换行收尾——末行无换行视为上次进程在追加中途被截断，丢弃并告警。 <br />
    /// 追加与整写经进程级锁串行（同一数据根全局一份日志）；整写走临时文件 + 原子替换，中途崩溃不留半截清单。
    /// </remarks>
    internal static class CloudSyncPendingJournal
    {
        /// <summary>日志文件名（存档数据根目录下）。</summary>
        internal const string PendingFileName = ".cloud-sync.pending";

        /// <summary>日志文件锁（进程级串行；叶子锁，不得在持有期间获取其他锁）。</summary>
        private static readonly object s_Lock = new object();

        private static readonly UTF8Encoding s_Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        /// <summary>
        /// 拼接日志完整路径。
        /// </summary>
        /// <param name="dataRootDirectory">存档数据根目录。</param>
        /// <returns>日志完整路径。</returns>
        internal static string ResolvePath(string dataRootDirectory)
        {
            return Path.Combine(dataRootDirectory, PendingFileName);
        }

        /// <summary>
        /// 从数据根下的条目路径反推数据根目录（按 <c>/Data/</c> 标记截取；条目在数据根外返回 <c>false</c>）。
        /// </summary>
        /// <param name="pathUnderDataRoot">数据根下的文件或目录完整路径。</param>
        /// <param name="dataRootDirectory">成功时的数据根目录。</param>
        /// <returns>可反推返回 <c>true</c>。</returns>
        internal static bool TryResolveDataRoot(string pathUnderDataRoot, out string dataRootDirectory)
        {
            string normalized = pathUnderDataRoot.Replace('\\', '/');
            string marker = "/" + SaveServiceDefaults.DATA_FOLDER_NAME + "/";
            int index = normalized.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                dataRootDirectory = null;
                return false;
            }

            dataRootDirectory = normalized.Substring(0, index + 1 + SaveServiceDefaults.DATA_FOLDER_NAME.Length);
            return true;
        }

        /// <summary>
        /// 从磁盘加载意图清单（容错：空行、撕裂末行、畸形行丢弃并告警；文件缺失返回空清单）。
        /// </summary>
        /// <param name="journalPath">日志完整路径。</param>
        /// <returns>复原的意图清单（保持登记顺序）。</returns>
        internal static List<CloudSyncIntent> Load(string journalPath)
        {
            var intents = new List<CloudSyncIntent>();
            if (journalPath == null || !File.Exists(journalPath))
            {
                return intents;
            }

            lock (s_Lock)
            {
                string text;
                try
                {
                    text = File.ReadAllText(journalPath);
                }
                catch (Exception exception)
                {
                    LogUtility.Warning("[SaveService] Failed to read cloud sync journal, path: {0}, exception: {1}.", journalPath, exception.GetType().Name);
                    return intents;
                }

                bool torn = !text.EndsWith("\n", StringComparison.Ordinal);
                string[] lines = text.Split('\n');
                int usableCount = torn ? lines.Length - 1 : lines.Length;
                if (torn)
                {
                    LogUtility.Warning("[SaveService] Cloud sync journal tail is torn (crash during append), dropping the incomplete last line, path: {0}.", journalPath);
                }

                for (int i = 0; i < usableCount; i++)
                {
                    string line = lines[i].TrimEnd('\r');
                    if (line.Length == 0)
                    {
                        continue;
                    }

                    int tab = line.IndexOf('\t');
                    if (tab != 1 || !TryParseKind(line[0], out ECloudSyncIntentKind kind))
                    {
                        LogUtility.Warning("[SaveService] Malformed cloud sync journal line dropped, path: {0}, line: {1}.", journalPath, line);
                        continue;
                    }

                    string key = line.Substring(2);
                    if (key.Length == 0 && kind != ECloudSyncIntentKind.DeletePrefix)
                    {
                        LogUtility.Warning("[SaveService] Malformed cloud sync journal line dropped, path: {0}, line: {1}.", journalPath, line);
                        continue;
                    }

                    intents.Add(new CloudSyncIntent(kind, key));
                }
            }

            return intents;
        }

        /// <summary>
        /// 解析行首意图字符（U/D/P；未知字符返回 <c>false</c>）。
        /// </summary>
        private static bool TryParseKind(char kindChar, out ECloudSyncIntentKind kind)
        {
            switch (kindChar)
            {
                case 'U':
                    kind = ECloudSyncIntentKind.Upload;
                    return true;
                case 'D':
                    kind = ECloudSyncIntentKind.DeleteKey;
                    return true;
                case 'P':
                    kind = ECloudSyncIntentKind.DeletePrefix;
                    return true;
                default:
                    kind = default;
                    return false;
            }
        }

        /// <summary>
        /// 追加一条意图（先记意图后落数据：数据根目录可能尚未创建，按需创建）。
        /// </summary>
        /// <param name="journalPath">日志完整路径（<c>null</c> 直接返回——调用方语义为仅内存登记）。</param>
        /// <param name="intent">待登记意图。</param>
        internal static void Append(string journalPath, in CloudSyncIntent intent)
        {
            if (journalPath == null)
            {
                return;
            }

            lock (s_Lock)
            {
                string directoryPath = Path.GetDirectoryName(journalPath);
                if (!string.IsNullOrEmpty(directoryPath) && !Directory.Exists(directoryPath))
                {
                    Directory.CreateDirectory(directoryPath);
                }

                File.AppendAllText(journalPath, Format(intent) + "\n", s_Utf8NoBom);
            }
        }

        /// <summary>
        /// 按当前意图清单整文件原子重写（临时文件 + 原子替换；失败仅告警——下次追加或整写自愈）。
        /// </summary>
        /// <param name="journalPath">日志完整路径（<c>null</c> 直接返回）。</param>
        /// <param name="intents">当前剩余意图（保持顺序）。</param>
        internal static void Rewrite(string journalPath, IReadOnlyList<CloudSyncIntent> intents)
        {
            if (journalPath == null)
            {
                return;
            }

            lock (s_Lock)
            {
                try
                {
                    var text = new StringBuilder();
                    for (int i = 0; i < intents.Count; i++)
                    {
                        text.Append(Format(intents[i])).Append('\n');
                    }

                    string tempFilePath = journalPath + FileSaveStorageBackend.TEMP_FILE_SUFFIX + Guid.NewGuid().ToString("N");
                    File.WriteAllText(tempFilePath, text.ToString(), s_Utf8NoBom);
                    FileSaveStorageBackend.AtomicReplace(tempFilePath, journalPath);
                }
                catch (Exception exception)
                {
                    LogUtility.Warning("[SaveService] Failed to rewrite cloud sync journal, path: {0}, exception: {1}.", journalPath, exception.GetType().Name);
                }
            }
        }

        /// <summary>
        /// 格式化一行意图（<c>Kind\tKey</c>）。
        /// </summary>
        private static string Format(in CloudSyncIntent intent)
        {
            char kindChar;
            switch (intent.Kind)
            {
                case ECloudSyncIntentKind.Upload:
                    kindChar = 'U';
                    break;
                case ECloudSyncIntentKind.DeleteKey:
                    kindChar = 'D';
                    break;
                case ECloudSyncIntentKind.DeletePrefix:
                    kindChar = 'P';
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(intent));
            }

            return kindChar + "\t" + intent.Key;
        }
    }
}
