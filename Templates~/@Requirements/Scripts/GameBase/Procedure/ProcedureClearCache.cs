using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using Moirai.GameMain.UI;

namespace Moirai.GameMain
{
    /// <summary>
    /// 流程 => 清理缓存。
    /// </summary>
    /// <remarks>
    /// 异步流程范式示例：<c>RunAsync</c> 内串行 await、每一步带取消令牌、失败按 <see cref="AsyncProcedureBase"/> 的重试策略处理，
    /// 结束时用 <c>TryChangeState</c> 推进——不再需要协程与完成旗标。
    /// </remarks>
    // ReSharper disable once ClassNeverInstantiated.Global
    [Serializable]
    public class ProcedureClearCache : AsyncProcedurePremainBase
    {
        public override bool UseNativeDialog { get; }

        protected override async UniTask RunAsync(CancellationToken cancellationToken)
        {
            LogUtility.Info("Clean up unused cache files...");

            LauncherMgr.ShowUI<LoadUpdateUI>(LoadText.Instance.Label_ClearCache);

            await RetryAsync(ClearUnusedBundleFilesAsync, cancellationToken);

            LauncherMgr.ShowUI<LoadUpdateUI>(LoadText.Instance.Label_ClearCache_Completed);

            TryChangeState<ProcedureLoadAssembly>(cancellationToken);
        }

        /// <summary>启动清理并按帧等待完成；失败抛出让 RetryAsync 决定是否重试。</summary>
        private static async UniTask ClearUnusedBundleFilesAsync(CancellationToken cancellationToken)
        {
            var options = EAssetClearMode.ClearUnusedBundleFiles;
            AssetClearCacheResult operation = GameApp.Asset.StartClearCache(options);

            while (operation?.Operation != null && !operation.Operation.IsDone)
            {
                await UniTask.Yield(cancellationToken);
            }

            if (operation?.Operation == null || !operation.Operation.Succeed)
            {
                throw new GameException(StringUtility.Format(
                    "清理未使用缓存失败：{0}", operation?.Operation?.Error ?? "未知错误"));
            }
        }
    }
}