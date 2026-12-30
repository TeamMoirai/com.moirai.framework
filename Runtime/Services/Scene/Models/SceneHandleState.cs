using Moirai.Atropos.Asset;

namespace Moirai.Atropos.Scene
{
    /// <summary>
    /// 场景句柄状态快照——由 <see cref="ISceneService.TryGetSceneState"/> 解析当前服务的登记项产出。
    /// </summary>
    /// <remarks>
    /// 纯值快照，句柄失效、服务未就绪或世界关停时由查询入口返回 <c>false</c>，不使用本结构的默认值做判断。
    /// </remarks>
    public readonly struct SceneHandleState
    {
        /// <summary>场景资源定位地址。</summary>
        public readonly string Location;

        /// <summary>归一化场景短名（加载完成前为空串）。</summary>
        public readonly string SceneName;

        /// <summary>是否为主场景操作。</summary>
        public readonly bool IsMain;

        /// <summary>加载是否已完成（未含卸载在途）。</summary>
        public readonly bool IsLoaded;

        /// <summary>底层资源句柄是否已完成（含挂起未解除时恒为 <c>false</c>）。</summary>
        public readonly bool IsDone;

        /// <summary>加载进度（0..1）；卸载在途时报告卸载进度。</summary>
        public readonly float Progress;

        /// <summary>加载错误（成功时为 <c>null</c>）。</summary>
        public readonly string Error;

        /// <summary>加载完成的 Unity 场景对象（未完成或失败时为默认值）。</summary>
        public readonly UnityEngine.SceneManagement.Scene SceneObject;

        internal readonly AssetSceneHandle AssetHandle;
        internal readonly IAssetOperation UnloadOperation;

        internal SceneHandleState(
            string location, string sceneName, bool isMain, bool isLoaded,
            bool isDone, float progress, string error, UnityEngine.SceneManagement.Scene sceneObject,
            AssetSceneHandle assetHandle, IAssetOperation unloadOperation)
        {
            Location = location;
            SceneName = sceneName;
            IsMain = isMain;
            IsLoaded = isLoaded;
            IsDone = isDone;
            Progress = progress;
            Error = error;
            SceneObject = sceneObject;
            AssetHandle = assetHandle;
            UnloadOperation = unloadOperation;
        }
    }
}
