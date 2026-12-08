using System;
using Cysharp.Threading.Tasks;
using Sirenix.OdinInspector;
using UnityEngine;
using Moirai.Atropos;

namespace Moirai.Atropos
{
    /// <summary>框架基础设置：帧率 / 游戏速度 / 后台运行 / 休眠的开机默认值，以及各 Utility 的可拔插 Handler 配置。</summary>
    /// <remarks><c>m_*</c> 字段仅作开机默认值，由 <c>Initiation</c> 推给引擎一次；运行期读写走 <see cref="GameApp"/>，不回写本资产。</remarks>
    [FrameworkSetting("[框架]基础配置", "框架基础设置", int.MinValue)]
    public sealed partial class GameAppSettings : FrameworkSettings<GameAppSettings>
    {
        [DisableInPlayMode]
        [Range(1, 300)]
        [SerializeField] private int m_FrameRate = 120;

        [DisableInPlayMode]
        [Range(0f, 8f)]
        [SerializeField] private float m_GameSpeed = 1f;

        [DisableInPlayMode]
        [SerializeField] private bool m_RunInBackground = true;

        [DisableInPlayMode]
        [SerializeField] private bool m_NeverSleep = true;

        private const string SHUTDOWN_GROUP = "框架关闭 [Shutdown]";

        [BoxGroup(SHUTDOWN_GROUP), DisableInPlayMode, Range(0.5f, 120f)]
        [Tooltip("单个作用域异步关闭的总预算（秒）。耗尽后余下服务不再等待 OnShutdownAsync，直接进入同步兜底。")]
        [SerializeField] private float m_ShutdownTimeout = 5f;

        [BoxGroup(SHUTDOWN_GROUP), DisableInPlayMode, Range(0.1f, 60f)]
        [Tooltip("单个服务 OnShutdownAsync 的预算（秒）。超时记 Fatal 并进入同步兜底。")]
        [SerializeField] private float m_ServiceShutdownTimeout = 2f;

        /// <summary>测试接缝：覆写作用域总计预算（null = 读设置资产）。</summary>
        internal static TimeSpan? s_ShutdownTimeoutForTests;

        /// <summary>测试接缝：覆写单服务预算（null = 读设置资产）。</summary>
        internal static TimeSpan? s_ServiceShutdownTimeoutForTests;

        /// <summary>作用域总计关闭预算（设置资产或测试接缝）。</summary>
        internal static TimeSpan ShutdownTimeout =>
            s_ShutdownTimeoutForTests ?? TimeSpan.FromSeconds(Instance.m_ShutdownTimeout);

        /// <summary>单服务关闭预算（设置资产或测试接缝）；服务自测排空时读它，与容器计时同源。</summary>
        internal static TimeSpan ServiceShutdownTimeout =>
            s_ServiceShutdownTimeoutForTests ?? TimeSpan.FromSeconds(Instance.m_ServiceShutdownTimeout);

        /// <summary>异步关闭预算：由宿主统一设定，容器在 <c>OnShutdownAsync</c> 外围计时，服务不得自行约定。</summary>
        /// <remarks>在主线程读取（<see cref="FrameworkSettings{T}.Instance"/> 走 <c>Resources.Load</c>）；关闭编排本就是主线程契约。</remarks>
        internal static ShutdownBudget ShutdownBudget => new ShutdownBudget(ShutdownTimeout, ServiceShutdownTimeout);

        /// <!-- Utilities -->
        private const string HELPER_GROUP = "框架工具 [Global Utilities]";

        [BoxGroup(HELPER_GROUP), DisableInPlayMode]
        [ProviderDropdown]
        [SerializeReference] private StringPolicy m_StringHandler = StringUtility.CreateDefaultHandler();
        internal static StringPolicy StringPolicy => Instance.m_StringHandler;

        [BoxGroup(HELPER_GROUP), DisableInPlayMode]
        [ProviderDropdown]
        [SerializeReference] private GameVersionProvider m_VersionHandler = VersionUtility.CreateDefaultHandler();
        internal static GameVersionProvider GameVersionProvider => Instance.m_VersionHandler;

        [BoxGroup(HELPER_GROUP), DisableInPlayMode]
        [ProviderDropdown]
        [SerializeReference] private GameSettingStore m_SettingHandler = GameSettings.CreateDefaultHandler();
        internal static GameSettingStore SettingHandler => Instance.m_SettingHandler;

        [BoxGroup(HELPER_GROUP), DisableInPlayMode]
        [ProviderDropdown]
        [SerializeReference] private LogSink m_LogHandler = LogUtility.CreateDefaultHandler();
        internal static LogSink LogSink => Instance.m_LogHandler;

        [BoxGroup(HELPER_GROUP), DisableInPlayMode]
        [ProviderDropdown]
        [SerializeReference] private ObjectPolicy m_ObjectHandler = ObjectUtility.CreateDefaultHandler();
        internal static ObjectPolicy ObjectPolicy => Instance.m_ObjectHandler;

        [BoxGroup(HELPER_GROUP), DisableInPlayMode]
        [ProviderDropdown]
        [SerializeReference] private JsonSerializer m_JsonHandler = JsonUtility.CreateDefaultHandler();
        internal static JsonSerializer JsonSerializer => Instance.m_JsonHandler;

        [BoxGroup(HELPER_GROUP), DisableInPlayMode]
        [ProviderDropdown]
        [SerializeReference] private TweenEngine m_TweenHandler = TweenUtility.CreateDefaultHandler();
        internal static TweenEngine TweenEngine => Instance.m_TweenHandler;

        /// <summary>
        /// 游戏设置初始化。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initiation()
        {
            // 系统设置
            ConverterUtility.ScreenDpi = Screen.dpi;
            if (ConverterUtility.ScreenDpi <= 0) ConverterUtility.ScreenDpi = 96; // default windows dpi

            Application.targetFrameRate = Instance.m_FrameRate;
            Time.timeScale = Instance.m_GameSpeed;
            Application.runInBackground = Instance.m_RunInBackground;
            Screen.sleepTimeout = Instance.m_NeverSleep ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;

            if (GameApp.AutoBoot) GameApp.Boot();
        }

        /// <summary>
        /// 组合根：注册内置 App 服务并驱动世界初始化（由 <see cref="GameApp.Boot"/> 调用）。
        /// </summary>
        internal static partial UniTaskVoid InitializeAppServices();
    }
}