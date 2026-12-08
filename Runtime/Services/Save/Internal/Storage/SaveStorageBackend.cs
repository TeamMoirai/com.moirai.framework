using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档存储后端抽象基类（<see cref="SaveServiceSettings"/> 以 [SerializeReference] + ProviderDropdown 持有实例）。
    /// </summary>
    /// <remarks>
    /// 实现 <see cref="ISaveStorage"/>：同步原语为抽象契约（后端必须实现）；异步包装默认线程池卸载同步原语， <br />
    /// 真异步后端（如云存储）覆盖异步方法并以 <see cref="SaveStorageCapabilities.SupportsTrueAsyncIO"/> 声明。 <br />
    /// 不支持同步 IO 的后端可在同步方法抛 <see cref="NotSupportedException"/>（同步裸名 API 随之不可用，调用方按能力降级）。 <br />
    /// 实现必须为纯 .NET 逻辑（可在任意线程调用），禁止触达 Unity 主线程 API。
    /// </remarks>
    [Serializable]
    public abstract class SaveStorageBackend : ISaveStorage, ISaveIdempotentCapability
    {
        /// <summary>后端能力自描述（原子改名/真异步/尺寸上限/易失性）。</summary>
        public abstract SaveStorageCapabilities Capabilities { get; }

        /// <inheritdoc />
        /// <remarks>
        /// 本地写经原子替换 / 日志位中转（<see cref="SaveStorageCapabilities.SupportsAtomicRename"/> 判据），
        /// 同参数重复写入与单次写入终态一致，声明幂等；云镜像类派生按真实语义覆写。
        /// </remarks>
        public virtual bool IsWriteIdempotent => true;

        #region 同步原语 [SYNC PRIMITIVES]

        /// <summary>
        /// 是否存在目标文件。
        /// </summary>
        /// <param name="filePath">文件完整路径。</param>
        /// <returns>存在返回 <c>true</c>。</returns>
        public abstract bool Exists(string filePath);

        /// <summary>
        /// 是否存在目标目录（与 <see cref="Exists"/> 对称——目录级删除的存在性判定依赖）。
        /// </summary>
        /// <param name="directoryPath">目录完整路径。</param>
        /// <returns>存在返回 <c>true</c>。</returns>
        public abstract bool DirectoryExists(string directoryPath);

        /// <summary>
        /// 查询目标文件的最后写入时间（轻量元数据查询——会话级增量守卫依赖）。
        /// </summary>
        /// <param name="filePath">文件完整路径。</param>
        /// <param name="writeTimeUtc">成功时的最后写入时间（UTC）。</param>
        /// <returns>文件存在返回 <c>true</c>；缺档/查询失败返回 <c>false</c>。</returns>
        public abstract bool TryGetWriteTimeUtc(string filePath, out DateTime writeTimeUtc);

        /// <summary>
        /// 读取文件全部字节（错误分型返回；IO 失败由实现记录详细日志）。
        /// </summary>
        /// <param name="filePath">文件完整路径。</param>
        /// <param name="bytes">成功时的文件字节。</param>
        /// <returns>错误码：<see cref="SaveError.None"/>、<see cref="SaveError.FileNotFound"/> 或 <see cref="SaveError.IoFailed"/>。</returns>
        public abstract SaveError TryReadAllBytes(string filePath, out byte[] bytes);

        /// <summary>
        /// 原子写入：完整文件字节经临时文件 + 落盘刷新 + 原子替换提交（失败抛 <see cref="GameException"/>，不留半文件窗口）。
        /// </summary>
        /// <param name="filePath">目标文件完整路径（目录由实现确保存在）。</param>
        /// <param name="bytes">完整文件字节（含文件头）。</param>
        /// <param name="cancellationToken">取消令牌（替换前检查，取消时清理临时文件）。</param>
        public abstract void WriteAtomic(string filePath, byte[] bytes, CancellationToken cancellationToken);

        /// <summary>
        /// 原子写入（两段式）：头部与载荷不经拼接拷贝直接分段落盘（语义与 <see cref="WriteAtomic(string, byte[], CancellationToken)"/> 一致）。
        /// </summary>
        /// <remarks>默认实现拼接后走整段写入（保持正确性）；具备流式写能力的后端应覆写为真分段落盘以消灭拼接分配。</remarks>
        /// <param name="filePath">目标文件完整路径（目录由实现确保存在）。</param>
        /// <param name="head">文件头部字节（先写入）。</param>
        /// <param name="payload">载荷字节（头部之后写入）。</param>
        /// <param name="cancellationToken">取消令牌（替换前检查，取消时清理临时文件）。</param>
        public virtual void WriteAtomic(string filePath, ReadOnlySpan<byte> head, ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
        {
            byte[] combined = new byte[head.Length + payload.Length];
            head.CopyTo(combined);
            payload.CopyTo(combined.AsSpan(head.Length));
            WriteAtomic(filePath, combined, cancellationToken);
        }

        /// <summary>
        /// 流式原子写入（默认实现：委托对内存流聚合后走两段式原子写——正确性兜底；具备临时文件流的后端应覆写为真流式落盘以消灭整档聚合）。
        /// </summary>
        /// <param name="filePath">目标文件完整路径（目录由实现确保存在）。</param>
        /// <param name="writeFile">写入委托（收到的流生命周期仅限本次调用）。</param>
        /// <param name="cancellationToken">取消令牌（替换前检查，取消时清理临时文件）。</param>
        public virtual void WriteAtomic(string filePath, Action<Stream> writeFile, CancellationToken cancellationToken)
        {
            if (writeFile == null)
            {
                throw new ArgumentNullException(nameof(writeFile));
            }

            using (MemoryStream buffer = new MemoryStream())
            {
                writeFile(buffer);
                WriteAtomic(filePath, ReadOnlySpan<byte>.Empty, buffer.GetBuffer().AsSpan(0, (int)buffer.Length), cancellationToken);
            }
        }

        /// <summary>
        /// 流式读（默认实现：整档读入后包装内存流——正确性兜底；文件后端覆写为真文件流以消灭整档预读）。
        /// </summary>
        /// <param name="filePath">文件完整路径。</param>
        /// <param name="stream">成功时的只读流（生命周期由调用方管理）。</param>
        /// <returns>错误码：<see cref="SaveError.None"/>、<see cref="SaveError.FileNotFound"/> 或 <see cref="SaveError.IoFailed"/>。</returns>
        public virtual SaveError TryOpenRead(string filePath, out Stream stream)
        {
            SaveError error = TryReadAllBytes(filePath, out byte[] bytes);
            stream = error == SaveError.None ? new MemoryStream(bytes, writable: false) : null;
            return error;
        }

        /// <summary>
        /// 删除文件（幂等：不存在视为成功；带退避重试应对云同步/杀毒短时锁）。
        /// </summary>
        /// <param name="filePath">文件完整路径。</param>
        public abstract void DeleteFile(string filePath);

        /// <summary>
        /// 递归删除目录树（幂等：不存在视为成功；只读文件先清除只读属性；带退避重试）。
        /// </summary>
        /// <param name="directoryPath">目录完整路径。</param>
        public abstract void DeleteDirectory(string directoryPath);

        /// <summary>
        /// 枚举目录内指定扩展名的文件（按最后写入时间倒序；目录不存在返回空数组）。
        /// </summary>
        /// <param name="directoryPath">目录完整路径。</param>
        /// <param name="extension">扩展名（含点，精确匹配）。</param>
        /// <returns>文件元信息数组。</returns>
        public abstract SaveFileInfo[] EnumerateFiles(string directoryPath, string extension);

        /// <summary>
        /// 创建单档备份（覆盖旧备份；源不存在抛 <see cref="GameException"/>）。
        /// </summary>
        /// <param name="filePath">源文件完整路径。</param>
        public abstract void CreateBackup(string filePath);

        /// <summary>
        /// 从单档备份恢复（备份经临时文件原子替换回源路径；备份不存在抛 <see cref="GameException"/>）。
        /// </summary>
        /// <param name="filePath">目标文件完整路径。</param>
        public abstract void RestoreBackup(string filePath);

        /// <summary>
        /// 清扫上次写入中断残留的孤儿临时文件（尽力而为，失败仅告警；无临时文件语义的后端空实现）。
        /// </summary>
        /// <param name="rootDirectory">存档数据根目录。</param>
        public virtual void CleanupOrphanTempFiles(string rootDirectory)
        {
        }

        /// <summary>
        /// 恢复上次写入中断留下的中转文件，使主档位置重新可读（尽力而为，失败仅告警；无中断窗口的后端空实现）。
        /// </summary>
        /// <remarks>须在 <see cref="CleanupOrphanTempFiles"/> 之前调用。</remarks>
        /// <param name="rootDirectory">存档数据根目录。</param>
        public virtual void RecoverInterruptedWrites(string rootDirectory)
        {
        }

        #endregion

        #region 异步包装 [ASYNC WRAPPERS]

        /// <summary>
        /// 异步是否存在目标文件（默认线程池卸载同步原语；真异步后端覆盖）。
        /// </summary>
        /// <param name="filePath">文件完整路径。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>存在返回 <c>true</c>。</returns>
        public virtual UniTask<bool> ExistsAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return UniTask.RunOnThreadPool(() => Exists(filePath), configureAwait: false, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 异步读取文件全部字节（默认线程池卸载同步原语；缺档/失败返回 <c>null</c>，失败已由实现记录日志）。
        /// </summary>
        /// <param name="filePath">文件完整路径。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>文件字节；缺档或失败为 <c>null</c>。</returns>
        public virtual UniTask<byte[]> ReadAllBytesAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return UniTask.RunOnThreadPool(() =>
            {
                SaveError error = TryReadAllBytes(filePath, out byte[] bytes);
                return error == SaveError.None ? bytes : null;
            }, configureAwait: false, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 异步原子写入（默认线程池卸载同步原语；语义同 <see cref="WriteAtomic"/>）。
        /// </summary>
        /// <param name="filePath">目标文件完整路径。</param>
        /// <param name="bytes">完整文件字节。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>写入完成的异步任务；失败抛出 <see cref="GameException"/>。</returns>
        public virtual UniTask WriteAtomicAsync(string filePath, byte[] bytes, CancellationToken cancellationToken = default)
        {
            return UniTask.RunOnThreadPool(() => WriteAtomic(filePath, bytes, cancellationToken), configureAwait: false, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 异步删除文件（默认线程池卸载同步原语；幂等）。
        /// </summary>
        /// <param name="filePath">文件完整路径。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>删除完成的异步任务。</returns>
        public virtual UniTask DeleteFileAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return UniTask.RunOnThreadPool(() => DeleteFile(filePath), configureAwait: false, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 异步递归删除目录树（默认线程池卸载同步原语；幂等）。
        /// </summary>
        /// <param name="directoryPath">目录完整路径。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>删除完成的异步任务。</returns>
        public virtual UniTask DeleteDirectoryAsync(string directoryPath, CancellationToken cancellationToken = default)
        {
            return UniTask.RunOnThreadPool(() => DeleteDirectory(directoryPath), configureAwait: false, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 异步枚举目录内指定扩展名的文件（默认线程池卸载同步原语；按最后写入时间倒序）。
        /// </summary>
        /// <param name="directoryPath">目录完整路径。</param>
        /// <param name="extension">扩展名（含点，精确匹配）。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>文件元信息数组。</returns>
        public virtual UniTask<SaveFileInfo[]> EnumerateFilesAsync(string directoryPath, string extension, CancellationToken cancellationToken = default)
        {
            return UniTask.RunOnThreadPool(() => EnumerateFiles(directoryPath, extension), configureAwait: false, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 异步创建单档备份（默认线程池卸载同步原语）。
        /// </summary>
        /// <param name="filePath">源文件完整路径。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>备份完成的异步任务；失败抛出 <see cref="GameException"/>。</returns>
        public virtual UniTask CreateBackupAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return UniTask.RunOnThreadPool(() => CreateBackup(filePath), configureAwait: false, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 异步从单档备份恢复（默认线程池卸载同步原语）。
        /// </summary>
        /// <param name="filePath">目标文件完整路径。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>恢复完成的异步任务；失败抛出 <see cref="GameException"/>。</returns>
        public virtual UniTask RestoreBackupAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return UniTask.RunOnThreadPool(() => RestoreBackup(filePath), configureAwait: false, cancellationToken: cancellationToken);
        }

        #endregion

        #region 待同步状态 [PENDING SYNC]

        /// <summary>是否存在未同步到下沉目标的待回传变更（云镜像类后端返回真；本地文件后端恒假）。</summary>
        /// <remarks>处理器云同步泵据此循环回传；登记新意图（含启动时加载落盘日志）与重放成功都会改变该状态。</remarks>
        public virtual bool HasPendingSync => false;

        /// <summary>
        /// 回放待同步变更（尽力而为：失败不抛、保留待同步记录，重试节奏由触发方决定；无待回传语义的后端为空操作）。
        /// </summary>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>回放完成的异步任务。</returns>
        public virtual UniTask SynchronizeAsync(CancellationToken cancellationToken = default)
        {
            return UniTask.CompletedTask;
        }

        /// <summary>待同步状态变化回调（登记新意图后触发；处理器据此调度云同步泵。事件由基类持有，派生实现经 <see cref="RaisePendingSyncChanged"/> 触发）。</summary>
        internal event Action PendingSyncChanged;

        /// <summary>
        /// 触发待同步状态变化回调（派生实现在登记新意图后调用）。
        /// </summary>
        protected void RaisePendingSyncChanged()
        {
            PendingSyncChanged?.Invoke();
        }

        #endregion
    }
}
