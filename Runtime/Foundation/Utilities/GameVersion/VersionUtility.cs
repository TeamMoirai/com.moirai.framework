namespace Moirai.Atropos
{
    /// <summary>
    /// 版本号类。
    /// </summary>
    [ProviderHandlerHost(typeof(GameVersionProvider), typeof(DefaultGameVersionProvider))]
    public static partial class VersionUtility
    {
        #region 处理器 [HANDLER]

        private static GameVersionProvider GetBackendFromSettings() => GameAppSettings.GameVersionProvider;

        #endregion

        #region 公共 API [PUBLIC API]

        /// <summary>获取游戏版本号。</summary>
        public static string GameVersion => Backend.GameVersion;

        /// <summary>获取内部游戏版本号。</summary>
        public static string InternalGameVersion => Backend.InternalGameVersion;

        /// <summary>获取资源版本号。</summary>
        public static string ResourceVersion => Backend.ResourceVersion;

        /// <summary>获取内部资源版本号。</summary>
        public static string InternalResourceVersion => Backend.InternalResourceVersion;

        #endregion
    }
}