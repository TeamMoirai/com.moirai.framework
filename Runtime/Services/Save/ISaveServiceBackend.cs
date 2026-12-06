using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档门面核心能力契约（internal，方案 W8.3 编译期化）：原始块读写、存储后端选择、写时查询——后端接入的必实现面。
    /// </summary>
    /// <remarks>
    /// 替代家族基座强转：门面经 <c>is ISaveServiceBackend</c> 能力协商取用，不再依赖 <see cref="SaveServiceHandler"/> 谱系。 <br />
    /// 核心成员缺一即无法接入（编译期强制）；可选增强走 <see cref="ISaveBackendScreenshotCapability"/> /
    /// <see cref="ISaveBackendSyncBlockWriteCapability"/> 独立契约 + <see cref="SaveService.TryGetCapability"/> 协商：读路径与非关键 sidecar 缺失按未就绪同款降级，写路径缺失 fail-fast（写不得静默丢档）。 <br />
    /// 实现约束：签名携带 internal 类型（<see cref="SavePaths"/>/<see cref="SaveBlockEntry"/>），实现类须**显式接口实现**转发既有 internal 成员（隐式实现会因参数可见性触发 CS0051 并外扩公开面）。 <br />
    /// 内建路径：派生 <see cref="SaveServiceHandler"/>（自动获得全部能力）；框架友元程序集（IVT 放行面）可直接实现本契约接入自定义后端。
    /// </remarks>
    internal interface ISaveServiceBackend
    {
        /// <summary>存储后端（未配置时回退共享文件后端）。</summary>
        SaveStorageBackend StorageBackend { get; }

        /// <summary>组件/具名块的原始条目 upsert（单趟合并写回，持文件级串行门）。</summary>
        UniTask UpsertRawBlocksAsync(SavePaths paths, List<SaveBlockEntry> additions, CancellationToken cancellationToken);

        /// <summary>读取存档文件内全部块载荷（键 → 字节；IO 与容器解析在工作线程执行）。</summary>
        UniTask<Dictionary<string, byte[]>> ReadRawBlocksAsync(SavePaths paths, CancellationToken cancellationToken);

        /// <summary>单趟合并写回（读档 → 迁移 → 双通道删除 → upsert → 写回；持文件级串行门）。</summary>
        UniTask MergeRawBlocksAsync(SavePaths paths, List<SaveBlockEntry> additions, List<string> removals, Func<Dictionary<string, byte[]>, List<string>> removalResolver, CancellationToken cancellationToken);

        /// <summary>查询存档文件最后写入时间（UTC；档缺失返回 false）。</summary>
        bool TryGetSaveWriteTimeUtc(SavePaths paths, out DateTime writeTimeUtc);
    }

    /// <summary>
    /// 截图 sidecar 写出能力（internal，可选增强）：后端具备本地截图落盘管线时声明。
    /// </summary>
    /// <remarks>
    /// 能力缺失时 <see cref="SaveService"/> 截图管线按未就绪同款降级（会话级告警 + 跳过截图），不阻断存档写路径。
    /// </remarks>
    internal interface ISaveBackendScreenshotCapability
    {
        /// <summary>写入截图 sidecar（异步 IO；须在任何线程池 await 之前读取场景名）。</summary>
        UniTask WriteScreenshotAsync(SavePaths paths, byte[] pngBytes, CancellationToken cancellationToken);
    }

    /// <summary>
    /// 同步数据块写入能力（internal，可选增强）：后端具备「带完整管线的同步便捷写」时声明。
    /// </summary>
    /// <remarks>
    /// 能力缺失时 <see cref="SaveService.SaveBlock{T}"/> / <see cref="SaveService.SaveMetadata"/> 等同步写 API
    /// fail-fast 抛 <see cref="GameException"/>（带接入指引），不得静默跳过写入。
    /// </remarks>
    internal interface ISaveBackendSyncBlockWriteCapability
    {
        /// <summary>同步写入数据块（扩展重载：带 backend/dataVersion 的完整管线，门面同步 API 专用）。</summary>
        void SaveBlock<T>(T data, string fileName, string key, string folderName, ushort backend, int dataVersion);
    }

    /// <summary>
    /// 云同步对账能力（internal，可选增强）：后端具备「推送待同步 + 拉取远端对账」的完整同步管线时声明。
    /// </summary>
    /// <remarks>
    /// 能力缺失时 <see cref="SaveService.SynchronizeAsync"/> 按未就绪同款降级（会话级告警 + 空完成）——本地文件后端无远端可对账，属正常形态。
    /// </remarks>
    internal interface ISaveBackendCloudSyncCapability
    {
        /// <summary>云同步对账：推送待同步变更 → 拉取远端存档到本地镜像（持文件门逐档裁决）。</summary>
        UniTask SynchronizeAsync(CancellationToken cancellationToken);
    }
}
