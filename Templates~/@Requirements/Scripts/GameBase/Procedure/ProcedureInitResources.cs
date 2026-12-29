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
    /// 流程 => 初始化资源。
    /// </summary>
    /// <remarks>
    /// 异步流程范式：<see cref="RunAsync"/> 内串行推进「取清单版本 → 载入清单 → 决定下一站」，
    /// 全程携带取消令牌（切流程/退出即掐断在途 IO），失败按「提示重试 / 退出」与可选更新回退处理，
    /// 不再使用协程与完成旗标。
    /// </remarks>
    // ReSharper disable once ClassNeverInstantiated.Global
    [Serializable]
    public class ProcedureInitResources : AsyncProcedurePremainBase
    {
        public override bool UseNativeDialog => true;

        protected override async UniTask RunAsync(CancellationToken cancellationToken)
        {
            LogUtility.Info("Update the manifest file...");
            LauncherMgr.ShowUI<LoadUpdateUI>(LoadText.Instance.Label_UpdateManifest);

            // 1. 获取资源清单的版本信息（失败按提示重试，或走可选更新回退）
            string packageVersion = await LoadPackageVersionAsync(cancellationToken);
            if (packageVersion == null)
            {
                // 回退路径已自行决定下一站（切预加载）或退出，本流程不再推进
                return;
            }

            GameApp.Asset.PackageVersion = packageVersion;
            GameSettings.SetString(GameConstant.GAME_VERSION, GameApp.Asset.PackageVersion);
            LogUtility.Info("Init resource package version : {0}", packageVersion);

            // 2. 用版本信息更新资源清单
            if (!await LoadManifestAsync(packageVersion, cancellationToken))
            {
                return;
            }

            // 3. 决定下一站：WebGL 或边玩边下载直接进预加载，其余先建补丁下载器
            if (GameApp.Asset.PlayMode == EAssetPlayMode.HostPlay || GameApp.Asset.PlayMode == EAssetPlayMode.WebGLPlay)
            {
                LogUtility.Debug("Updated package Version : from {0} to {1}",
                    GameApp.Asset.GetPackageVersion(), GameApp.Asset.PackageVersion);

                if (GameApp.Asset.PlayMode == EAssetPlayMode.WebGLPlay || GameApp.Asset.UpdatableWhilePlaying)
                {
                    TryChangeState<ProcedurePreload>(cancellationToken);
                    return;
                }

                TryChangeState<ProcedureCreateDownloader>(cancellationToken);
                return;
            }

            TryChangeState<ProcedurePreload>(cancellationToken);
        }

        /// <summary>
        /// 取清单版本：失败时提示重试；HostPlay 下的可选更新可回退到上次成功记录的版本。
        /// </summary>
        /// <returns>可用的清单版本；返回 <c>null</c> 表示流程已被接管（切预加载）或玩家选择退出。</returns>
        private async UniTask<string> LoadPackageVersionAsync(CancellationToken cancellationToken)
        {
            for (;;)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var operation = GameApp.Asset.RequestPackageVersion();
                    while (operation?.Operation != null && !operation.Operation.IsDone)
                    {
                        await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
                    }

                    if (operation?.Operation == null || !operation.Operation.Succeed)
                    {
                        throw new GameException(StringUtility.Format(
                            "获取资源清单版本失败：{0}", operation?.Operation?.Error ?? "未知错误"));
                    }

                    return operation.PackageVersion;
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (await HandleVersionFailureAsync(exception.Message, cancellationToken))
                    {
                        continue;
                    }

                    return null;
                }
            }
        }

        /// <summary>
        /// 载入清单；失败提示重试。
        /// </summary>
        /// <returns>是否成功载入并可以继续推进流程。</returns>
        private static async UniTask<bool> LoadManifestAsync(string packageVersion, CancellationToken cancellationToken)
        {
            for (;;)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var operation = GameApp.Asset.LoadPackageManifestAsync(packageVersion);
                    while (operation != null && !operation.IsDone)
                    {
                        await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
                    }

                    if (operation == null || !operation.Succeed)
                    {
                        throw new GameException(StringUtility.Format(
                            "载入资源清单失败：{0}", operation?.Error ?? "未知错误"));
                    }

                    return true;
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!await ConfirmRetryAsync(
                            StringUtility.Format("初始化资源失败！点击确认重试\n <color=#FF0000>{0}</color>", exception.Message),
                            cancellationToken))
                    {
                        return false;
                    }
                }
            }
        }

        /// <summary>
        /// 版本获取失败的处理：可选更新可回退到本地记录的版本，其余提示重试或退出。
        /// </summary>
        /// <returns>是否重试。</returns>
        private async UniTask<bool> HandleVersionFailureAsync(string message, CancellationToken cancellationToken)
        {
            // 不能联网且当前更新非强制：有本地记录就按记录版本继续，不把玩家挡在启动界面
            if (GameApp.Asset.PlayMode == EAssetPlayMode.HostPlay
                && UpdateSettings.UpdateStyle == EUpdateStyle.Optional
                && !GameApp.Asset.UpdatableWhilePlaying)
            {
                string packageVersion = GameSettings.GetString(GameConstant.GAME_VERSION, string.Empty);
                if (string.IsNullOrEmpty(packageVersion))
                {
                    LogUtility.Error(message);
                    LauncherMgr.ShowUI<LoadUpdateUI>(LoadText.Instance.Label_Net_UnReachable);
                    return await ConfirmRetryAsync(
                        StringUtility.Format("没有找到本地版本记录，需要更新资源！\n <color=#FF0000>{0}</color>", message),
                        cancellationToken);
                }

                GameApp.Asset.PackageVersion = packageVersion;

                if (UpdateSettings.UpdateNotice == EUpdateNotice.Notice)
                {
                    LauncherMgr.ShowUI<LoadUpdateUI>(LoadText.Instance.Label_Load_Notice);
                    if (await ConfirmRetryAsync(
                            "更新失败，检测到可选资源更新，推荐完成更新提升游戏体验！ \n \n 确定再试一次，取消进入游戏",
                            cancellationToken))
                    {
                        return true;
                    }
                }

                // 回退：用本地记录版本直接进入预加载
                TryChangeState<ProcedurePreload>(cancellationToken);
                return false;
            }

            LogUtility.Error(message);
            return await ConfirmRetryAsync(
                StringUtility.Format("获取远程版本失败！点击确认重试\n <color=#FF0000>{0}</color>", message),
                cancellationToken);
        }

        /// <summary>
        /// 弹「重试 / 退出」并等待玩家选择；选择退出即请求退出应用。
        /// </summary>
        /// <returns>是否重试。</returns>
        private static async UniTask<bool> ConfirmRetryAsync(string message, CancellationToken cancellationToken)
        {
            var choice = new UniTaskCompletionSource<bool>();
            LauncherMgr.ShowMessageBox(message,
                () => choice.TrySetResult(true),
                () => choice.TrySetResult(false));

            bool retry = await choice.Task.AttachExternalCancellation(cancellationToken);
            if (!retry)
            {
                Application.Quit();
            }

            return retry;
        }
    }
}
