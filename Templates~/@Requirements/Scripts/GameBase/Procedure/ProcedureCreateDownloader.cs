using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using Moirai.GameMain.UI;
using UnityEngine;

namespace Moirai.GameMain
{
    /// <summary>
    /// 流程 => 创建补丁下载器。
    /// </summary>
    /// <remarks>
    /// 异步流程范式：建下载器 → 无补丁直进下一站 → 有补丁挂起等玩家选择（确认下载 / 退出），
    /// 等待经 <see cref="UniTaskCompletionSource{T}"/> 与取消令牌实现，不用协程也不用完成旗标。
    /// </remarks>
    // ReSharper disable once ClassNeverInstantiated.Global
    [Serializable]
    public class ProcedureCreateDownloader : AsyncProcedurePremainBase
    {
        public override bool UseNativeDialog { get; }

        protected override async UniTask RunAsync(CancellationToken cancellationToken)
        {
            LogUtility.Info("Create a patch downloader...");
            LauncherMgr.ShowUI<LoadUpdateUI>(LoadText.Instance.Label_CreateDownloader);

            // 让启动界面先落地一帧以上；用真实时间，切后台/低帧率时不被拉伸
            await UniTask.Delay(TimeSpan.FromSeconds(0.5f), DelayType.Realtime, cancellationToken: cancellationToken);

            IAssetDownloader downloader = GameApp.Asset.CreateAssetDownloader();

            if (downloader.TotalDownloadCount == 0)
            {
                LogUtility.Info("Not found any download files !");
                TryChangeState<ProcedureDownloadOver>(cancellationToken);
                return;
            }

            // 一共发现 n 个文件需要下载
            LogUtility.Info("Found total {0} files that need download !", downloader.TotalDownloadCount);

            // 发现新更新文件后，挂起流程系统
            // 注意：开发者需要在下载前检测磁盘空间不足
            long totalDownloadBytes = downloader.TotalDownloadBytes;
            float sizeMb = Mathf.Clamp(totalDownloadBytes / 1048576f, 0.1f, float.MaxValue);
            string totalSizeMB = sizeMb.ToString("f1");

            var choice = new UniTaskCompletionSource<bool>();
            LauncherMgr.ShowMessageBox(
                StringUtility.Format("Found update patch files, Total count {0} Total size {1}MB",
                    downloader.TotalDownloadCount, totalSizeMB),
                () => choice.TrySetResult(true),
                () => choice.TrySetResult(false));

            bool confirmed = await choice.Task.AttachExternalCancellation(cancellationToken);
            if (!confirmed)
            {
                Application.Quit();
                return;
            }

            TryChangeState<ProcedureDownloadFile>(cancellationToken);
        }
    }
}
