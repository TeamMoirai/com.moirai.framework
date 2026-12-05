using UnityEngine;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 语言设置政策：存档键名与读写口径在此定义一次，写入时机由 <see cref="LocalizationService"/> 的显式切换入口决定。
    /// </summary>
    /// <remarks>
    /// 本地化处理器只切换语言，不再自己决定要不要记住用户的选择；
    /// 首启自动解析（检测链给的语言）因此没有写入点，也就不会被固化进存档。
    /// </remarks>
    internal static class LocalizationSettingsPolicy
    {
        /// <summary>
        /// 写语言存档。
        /// </summary>
        /// <param name="code">语言 Code（如 <c>zh-Hans</c>），不是语言 Name。</param>
        internal static void Save(string code) => GameSettings.SetString(GameConstant.Setting.LANGUAGE, code);

        /// <summary>
        /// 读语言存档。
        /// </summary>
        /// <param name="code">已存的语言 Code；没写过或写过空值时为 null。</param>
        /// <returns>存档里确实有一门语言时返回 <c>true</c>。</returns>
        internal static bool TryLoad(out string code)
        {
            code = null;
            if (!GameSettings.HasSetting(GameConstant.Setting.LANGUAGE)) return false;

            code = GameSettings.GetString(GameConstant.Setting.LANGUAGE);
            return !string.IsNullOrEmpty(code);
        }

        /// <summary>
        /// 抹掉语言存档，下一次启动回到检测链。
        /// </summary>
        internal static void Remove() => GameSettings.RemoveSetting(GameConstant.Setting.LANGUAGE);

        /// <summary>
        /// 编辑器语言偏好（仅编辑器有值；未选时为「未指定」哨兵）。
        /// </summary>
        internal static string EditorLanguage
        {
            get
            {
#if UNITY_EDITOR
                return LocalizationServiceSettings.EditorLanguage;
#else
                return null;
#endif
            }
        }

        /// <summary>
        /// 编辑器里未注册处理器时设置中配置的处理器（仅编辑器有值；供语言导出读数）。
        /// </summary>
        internal static LocalizationServiceHandler ExportedLanguageHandler
        {
            get
            {
#if UNITY_EDITOR
                return LocalizationServiceSettings.LocalizationServiceHandler as LocalizationServiceHandler;
#else
                return null;
#endif
            }
        }

        // 构建期渠道烘焙语言缓存：Resources 击中一次后静态缓存（原门面静态债务迁入本策略容器——检测链在处理器就绪前也要工作）
#if !UNITY_EDITOR
        private static LocalizationBuildConfig s_BakedConfig;
        private static bool s_BakedConfigResolved;
#endif

        /// <summary>
        /// 取构建期渠道默认语言（仅播放器读取，Resources 击中一次后静态缓存）。
        /// </summary>
        /// <remarks>构建期烘焙先于系统语言生效（玩家改过语言后存档仍优先）；编辑器域恒无烘焙值。</remarks>
        internal static bool TryGetBakedChannelLanguage(out string code)
        {
            code = null;
#if !UNITY_EDITOR
            if (!s_BakedConfigResolved)
            {
                s_BakedConfigResolved = true;
                s_BakedConfig = Resources.Load<LocalizationBuildConfig>("LocalizationBuildConfig");
            }

            code = s_BakedConfig != null ? s_BakedConfig.LanguageCode : null;
#endif
            return !string.IsNullOrEmpty(code);
        }
    }
}
