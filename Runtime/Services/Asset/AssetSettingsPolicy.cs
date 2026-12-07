namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// 资源设置取数口：运行模式、后端配置推送与维护调度参数都从这里读，门面不直接引用设置类型。
    /// </summary>
    internal static class AssetSettingsPolicy
    {
        /// <summary>运行模式。</summary>
        internal static EAssetPlayMode PlayMode
        {
            get => AssetServiceSettings.PlayMode;
            set => AssetServiceSettings.PlayMode = value;
        }

        /// <summary>
        /// 把远程地址（更新系统单源）与通用配置（资源设置单源）推送给后端；后端初始化前调用。
        /// </summary>
        /// <param name="handler">待初始化的资源后端。</param>
        internal static void PushBackendSettings(IAssetService handler)
        {
            handler.HostServerURL = UpdateSettings.GetResDownLoadPath();
            handler.FallbackHostServerURL = UpdateSettings.GetFallbackResDownLoadPath();
            handler.LoadResWayWebGL = (EAssetLoadWayWebGL)UpdateSettings.LoadResWayWebGL;
            handler.AssetRecordCapacity = AssetServiceSettings.AssetRecordCapacity;
            handler.AssetLeaseCapacity = AssetServiceSettings.AssetLeaseCapacity;
            handler.BindingOwnerCapacity = AssetServiceSettings.BindingOwnerCapacity;
            handler.BindingSlotCapacity = AssetServiceSettings.BindingSlotCapacity;
            handler.IdleAssetExpireTime = AssetServiceSettings.IdleAssetExpireTime;
            handler.IdleAssetCapacity = AssetServiceSettings.IdleAssetCapacity;
        }

        /// <summary>
        /// 启动期配置自检（只报不改，判据住在设置类里）与运行模式日志。
        /// </summary>
        internal static void ReportStartupConfiguration()
        {
            AssetServiceSettings.Instance.ReportConfigurationIssues();
            LogUtility.Info("AssetService Run Mode：{0}", AssetServiceSettings.PlayMode);
        }

        /// <summary>
        /// 读一帧维护调度要用的卸载与 GC 参数。
        /// </summary>
        internal static AssetMaintenancePolicy ReadMaintenancePolicy() => new AssetMaintenancePolicy
        {
            MinUnloadInterval = AssetServiceSettings.MinUnloadUnusedAssetsInterval,
            MaxUnloadInterval = AssetServiceSettings.MaxUnloadUnusedAssetsInterval,
            UseSystemUnload = AssetServiceSettings.UseSystemUnloadUnusedAssets,
            ExpireProcessCountPerFrame = AssetServiceSettings.ExpireProcessCountPerFrame,
            ExpireProcessCountWhenUnloading = AssetServiceSettings.ExpireProcessCountWhenUnloading,
            DestroySweepBudget = AssetServiceSettings.DestroySweepBudget,
            MinGCCollectInterval = AssetServiceSettings.MinGCCollectInterval,
        };
    }

    /// <summary>
    /// 一帧维护调度的卸载与 GC 参数快照。
    /// </summary>
    internal struct AssetMaintenancePolicy
    {
        /// <summary>无用资源卸载的最小间隔（秒）。</summary>
        public float MinUnloadInterval;
        /// <summary>无用资源卸载的最大间隔（秒）。</summary>
        public float MaxUnloadInterval;
        /// <summary>强制卸载时是否走系统级卸载。</summary>
        public bool UseSystemUnload;
        /// <summary>每帧过期处理的资源数。</summary>
        public int ExpireProcessCountPerFrame;
        /// <summary>卸载过程中的每帧过期处理资源数。</summary>
        public int ExpireProcessCountWhenUnloading;
        /// <summary>单帧销毁清扫预算。</summary>
        public int DestroySweepBudget;
        /// <summary>GC 回收的最小间隔（秒）。</summary>
        public float MinGCCollectInterval;
    }
}
