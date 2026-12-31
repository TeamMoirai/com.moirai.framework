using System.Runtime.CompilerServices;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 云同步门面（显式对账入口，D1 裁决）：宿主在启动或进入存档界面时 <c>await</c>，零隐式网络等待。
    /// </summary>
    /// <remarks>
    /// 时序：推送待同步变更（本机删除先于拉取确认——不被拉取复活）→ 列远端键 → 持文件门逐档裁决拉取。 <br />
    /// 处理器未就绪或后端无云同步能力（本地文件后端）时空完成：远端内容须经本口对账后可见（读恒走本地镜像）。
    /// </remarks>
    partial class SaveService
    {
        /// <summary>
        /// 云同步对账：推送待同步变更 → 拉取远端存档到本地镜像（含截图 sidecar）。
        /// </summary>
        /// <remarks>
        /// 完成后宿主再列档/读档即可见远端最新状态；远端不可达时逐档降级不抛（本地读写不受影响）。 <br />
        /// 能力缺失（本地文件后端）空完成——对账语义只对云镜像类后端成立。
        /// </remarks>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>对账完成的异步任务。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask SynchronizeAsync(CancellationToken cancellationToken = default) =>
            SynchronizeAsync(Internal_PeekBackend(), cancellationToken);

        /// <summary>
        /// 实例版云同步对账：能力协商作用于传入的存档实例；后端不支持云同步时空完成。
        /// </summary>
        internal static UniTask SynchronizeAsync(ISaveService handler, CancellationToken cancellationToken = default)
        {
            if (handler is null)
            {
                return UniTask.CompletedTask;
            }

            if (!TryGetCapability(handler, out ISaveBackendCloudSyncCapability cloudSync))
            {
                WarnCapabilityMissingOnce(nameof(SynchronizeAsync));
                return UniTask.CompletedTask;
            }

            return cloudSync.SynchronizeAsync(cancellationToken);
        }
    }
}
