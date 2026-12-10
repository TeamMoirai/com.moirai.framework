using System;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using Moirai.GameMain.UI;

namespace Moirai.GameMain
{
    /// <summary>
    /// 流程 => 下载完成
    /// </summary>
    // ReSharper disable once ClassNeverInstantiated.Global
    [Serializable]
    public class ProcedureDownloadOver : ProcedurePremainBase
    {
        public override bool UseNativeDialog { get; }

        private bool _needClearCache;

        protected override void OnEnter()
        {
            LogUtility.Info("DownLoad_Complete");
            
            LauncherMgr.ShowUI<LoadUpdateUI>(LoadText.Instance.Label_Download_Complete);
            
            // 下载完成之后再保存本地版本。
            SettingUtility.SetString(GameConstant.GAME_VERSION, AssetService.PackageVersion);
        }

        protected override void OnUpdate(float elapseSeconds, float realElapseSeconds)
        {
            if (_needClearCache)
            {
                ChangeState<ProcedureClearCache>();
            }
            else
            {
                ChangeState<ProcedurePreload>();
            }
        }
    }
}