#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Moirai.Atropos.Localization
{
    internal static partial class LocalizationService
    {
        #region 编辑器预览 [EDITOR PREVIEW]

        /// <summary>
        /// 丢弃编辑器预览缓存。改了编辑器语言、或重新转表之后调用。
        /// </summary>
        public static void InvalidateEditorPreview()
        {
            LocalizationPreviewState.s_PreviewStore = null;
            LocalizationPreviewState.s_PreviewLanguageSetting = null;
            LocalizationPreviewState.s_PreviewFailed = false;

            if (LocalizationPreviewState.s_IsInvalidating) return;

            LocalizationPreviewState.s_IsInvalidating = true;
            try
            {
                // 转表回写之后数据源的语言集合可能已变：候选缓存跟着作废
                ReadEngine?.InvalidateExportedLanguages();
                // 编辑器语言是检测链的一环：改它就等于改了处理器该用的偏好，趁这一次作废一起生效
                ApplyEditorLanguagePreference();
            }
            finally
            {
                LocalizationPreviewState.s_IsInvalidating = false;
            }
        }

        /// <summary>编辑器预览是否已就绪（非播放态、且表数据取到了）。</summary>
        internal static bool IsEditorPreviewAvailable => GetEditorPreviewStore() != null;

        /// <summary>编辑器预览用的语言：Inspector 里设的编辑器语言优先，未设或该语言不在表内时取表内的默认语言列，再退到首列。</summary>
        internal static Language EditorPreviewLanguage
        {
            get
            {
                var store = GetEditorPreviewStore();
                var index = GetPreviewLanguageIndex(store);
                return index < 0 ? DefaultLanguage : store.Languages[index];
            }
        }

        /// <summary>
        /// 解析预览译文：播放态走服务，非播放态走数据源的编辑器直读。
        /// </summary>
        /// <remarks>
        /// 唯一的预览解析入口，按 <see cref="EPreviewResolveStatus"/> 分得开「表内无此 ID」与「该语言留空」——
        /// 组件预览要说得出「这一格没翻」，才谈得上拿译文当地址去查资产。本方法<strong>不</strong>把缺译伪装成 ID； <br />
        /// 要露 ID 的调用方（<see cref="Localize"/> 标记）按状态自己决定。
        /// </remarks>
        /// <param name="id">词条 ID。</param>
        /// <param name="text">解析出的译文；仅 <see cref="EPreviewResolveStatus.Resolved"/> 时非 <c>null</c>。</param>
        /// <param name="language">本次解析所用的语言（未就绪时为 <c>null</c>），供预览点名是哪一门。</param>
        /// <returns>解析档位。</returns>
        public static EPreviewResolveStatus ResolvePreviewText(string id, out string text, out Language language)
        {
            text = null;
            language = null;
            if (string.IsNullOrEmpty(id)) return EPreviewResolveStatus.MissingId;

            if (Application.isPlaying)
            {
                if (!IsValid) return EPreviewResolveStatus.Unavailable;

                return ResolveFromEngine(ActiveEngine, id, ref text, ref language);
            }

            var store = GetEditorPreviewStore();
            if (store == null) return EPreviewResolveStatus.Unavailable;

            var index = GetPreviewLanguageIndex(store);
            if (index < 0) return EPreviewResolveStatus.Unavailable;

            language = store.Languages[index];
            text = store.Resolve(id, index);
            if (text != null) return EPreviewResolveStatus.Resolved;

            return store.HasKey(id) ? EPreviewResolveStatus.BlankCell : EPreviewResolveStatus.MissingId;
        }

        /// <summary>
        /// 播放态的预览解析：只读已装载的数据，与直读按同一口径分档。
        /// </summary>
        /// <remarks>
        /// 数据未就绪一律 <see cref="EPreviewResolveStatus.Unavailable"/>，且不触发懒装载：<see cref="LocalizationEngine.PeekText"/> 自己不装载， <br />
        /// 而 <see cref="LocalizationEngine.Has"/> 会装载——不先判就绪，未装载会被错分成「这格没翻」或「无此 ID」。
        /// </remarks>
        /// <param name="engine">已注册处理器的引擎；为 <c>null</c> 时按未就绪处理。</param>
        /// <param name="id">词条 ID。</param>
        /// <param name="text">解析出的译文；仅 <see cref="EPreviewResolveStatus.Resolved"/> 时非 <c>null</c>。</param>
        /// <param name="language">本次解析所用的语言（未就绪时为 <c>null</c>）。</param>
        /// <returns>解析档位。</returns>
        internal static EPreviewResolveStatus ResolveFromEngine(LocalizationEngine engine, string id, ref string text, ref Language language)
        {
            if (engine == null || !engine.IsDataLoaded) return EPreviewResolveStatus.Unavailable;

            language = engine.CurrentLanguage;
            text = engine.PeekText(id, language);
            if (text != null) return EPreviewResolveStatus.Resolved;

            // PeekText 不计缺译；Has 只断言词条存在，用来拆开「没这条」与「这格没翻」
            return engine.Has(id) ? EPreviewResolveStatus.BlankCell : EPreviewResolveStatus.MissingId;
        }

        /// <summary>编辑器预览用的语言列下标（预览不可用时为 -1）。</summary>
        internal static int EditorPreviewLanguageIndex => GetPreviewLanguageIndex(GetEditorPreviewStore());

        /// <summary>
        /// 取预览用的语言列下标：编辑器语言优先，其次默认语言，再退到首列。
        /// </summary>
        /// <remarks>编辑器语言按语言头认身份：候选里出现得了的自定义语言不在内置语言表里，只能按 Code 或 Name 在语言头里找。</remarks>
        private static int GetPreviewLanguageIndex(LocalizationTextStore store)
        {
            if (store == null) return -1;

            if (store.TryFind(LocalizationSettingsPolicy.EditorLanguage, out var preferred))
            {
                return store.IndexOf(preferred);
            }

            var fallbackIndex = store.IndexOf(DefaultLanguage);
            return fallbackIndex >= 0 ? fallbackIndex : (store.LanguageCount > 0 ? 0 : -1);
        }

        /// <summary>
        /// 取（并按需重建）编辑器预览用的存储。
        /// </summary>
        /// <remarks>播放态恒返回 <c>null</c>：预览只服务非播放态的 Inspector/Scene，运行期只允许一条数据路径。</remarks>
        private static LocalizationTextStore GetEditorPreviewStore()
        {
            if (Application.isPlaying) return null;

            var languageSetting = LocalizationSettingsPolicy.EditorLanguage;
            if (LocalizationPreviewState.s_PreviewLanguageSetting != languageSetting)
            {
                LocalizationPreviewState.s_PreviewStore = null;
                LocalizationPreviewState.s_PreviewFailed = false;
                LocalizationPreviewState.s_PreviewLanguageSetting = languageSetting;
            }

            if (LocalizationPreviewState.s_PreviewStore != null || LocalizationPreviewState.s_PreviewFailed) return LocalizationPreviewState.s_PreviewStore;

            try
            {
                // 取数向数据源要：预览用哪份处理器与导出语言同源（已注册的那份优先，非播放态退到 Settings 里配置的那份）
                var engine = ReadEngine;
                var store = engine?.BuildPreviewStore();
                if (store == null || store.LanguageCount == 0)
                {
                    LocalizationPreviewState.s_PreviewFailed = true;
                    var reportedCount = engine?.ExportedLanguageCodes.Length ?? 0;
                    // 分得开「没转表」与「转了表却给不出预览列」：后者念"先生成配置"会把人引去重转一遍，而重转不修这个问题
                    if (reportedCount == 0)
                    {
                        LogUtility.Warning("Localization preview unavailable: generate config first!");
                    }
                    else
                    {
                        LogUtility.Error("Localization preview unavailable: {0} reports {1} language(s) but supplies no preview column.",
                            engine.SourceName, reportedCount);
                    }

                    return null;
                }

                LocalizationPreviewState.s_PreviewStore = store;
                return store;
            }
            catch (Exception ex)
            {
                // 预览面在 Inspector 的重绘路径上，任何一次抛出都会打断编辑器；失败即静默降级为显示 ID
                LocalizationPreviewState.s_PreviewFailed = true;
                LogUtility.Error(ex);
                return null;
            }
        }

        #endregion
    }
}
#endif
