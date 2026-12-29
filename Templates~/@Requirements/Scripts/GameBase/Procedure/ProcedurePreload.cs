using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using Moirai.GameMain.UI;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Moirai.GameMain
{
    /// <summary>
    /// 流程 => 预加载
    /// </summary>
    // ReSharper disable once ClassNeverInstantiated.Global
    [Serializable]
    public class ProcedurePreload : ProcedurePremainBase
    {
        public override bool UseNativeDialog => true;

        // 预加载开关
        private readonly bool _preloadSwitch = true;

        private readonly Dictionary<string, bool> _loadedFlag = new Dictionary<string, bool>();

        // 无预加载时的假加载进度
        [NonSerialized] private float _fakeProgress = 0f;
        
        /// <inheritdoc />
        protected override void OnInit()
        {
            base.OnInit();

            // 流程实例存在设置资产里、同域内跨多次启动复用：运行期状态必须在此复位
            _fakeProgress = 0f;
            _loadedFlag.Clear();
        }

        protected override void OnEnter()
        {
            base.OnEnter();

            _loadedFlag.Clear();

            LauncherMgr.ShowUI<LoadUpdateUI>(StringUtility.Format(LoadText.Instance.Label_Load_Load_Progress, 0));
            LauncherMgr.RefreshVersion(VersionUtility.GameVersion, VersionUtility.ResourceVersion);
            
            PreloadResources();
        }

        protected override void OnUpdate(float elapseSeconds, float realElapseSeconds)
        {
            base.OnUpdate(elapseSeconds, realElapseSeconds);

            LauncherMgr.RefreshProgress(_fakeProgress);

            float progress = _fakeProgress;
            if (_loadedFlag.Count != 0)
            {
                var totalCount = _loadedFlag.Count <= 0 ? 1 : _loadedFlag.Count;

                var loadCount = _loadedFlag.Count <= 0 ? 1 : 0;

                foreach (KeyValuePair<string, bool> loadedFlag in _loadedFlag)
                {
                    if (!loadedFlag.Value) break;
                    loadCount++;
                }

                // 假进度 90% + 加载进度 10%
                progress = (progress - 0.1f) + (float)loadCount/totalCount/10f;
            }

            bool isComplete = _loadedFlag.Count > 0 && Math.Abs(progress - 1f) < 0.001f;
            if (!isComplete)
            {
                string progressStr = $"{progress * 100:f1}";
                LauncherMgr.ShowUI<LoadUpdateUI>(StringUtility.Format(LoadText.Instance.Label_Load_Load_Progress, progressStr));
                return;
            }

            LauncherMgr.ShowUI<LoadUpdateUI>(LoadText.Instance.Label_Load_Load_Complete);
            ChangeState<ProcedureLoadAssembly>();
        }

        private void PreloadResources()
        {
            if (!_preloadSwitch) return;

            AssetInfoEntry[] assetInfos = GameApp.Asset.GetAssetInfos("PRELOAD");
            foreach (var assetInfo in assetInfos)
            {
                PreLoad(assetInfo.Location).Forget();
            }
#if UNITY_WEBGL
            AssetInfoEntry[] webAssetInfos = GameApp.Asset.GetAssetInfos("WEBGL_PRELOAD");
            foreach (var assetInfo in webAssetInfos)
            {
                PreLoadAsync(assetInfo.Location).Forget();
            }
#endif

            // 假进度
            SmoothValue(1, 0.85f).Forget();

        }

        private async UniTaskVoid PreLoad(string location)
        {
            _loadedFlag.Add(location, false);

            var lease = await GameApp.Asset.LoadLeaseAsync<UObject>(location);
            try
            {
                LogUtility.Debug("Success preload asset from '{0}' duration '{1}'.", location, 0);
            }
            catch (Exception e)
            {
                LogUtility.Warning("Can not preload asset from '{0}' with error message '{1}'.", location, e.Message);
            }
            finally
            {
                _loadedFlag[location] = true;
                // 完成后即释放租约。
                lease.Dispose();
            }
        }

        private async UniTaskVoid SmoothValue(float value, float duration, Action callback = null)
        {
            float time = 0f;
            while (time < duration)
            {
                time += Time.deltaTime;
                _fakeProgress = Mathf.Lerp(0, value, time / duration);
                await UniTask.Yield();
            }

            _fakeProgress = value;
            callback?.Invoke();
        }
    }
}