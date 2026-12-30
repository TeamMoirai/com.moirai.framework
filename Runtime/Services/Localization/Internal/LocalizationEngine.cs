using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化引擎：持有语言头、已装载的词条列与当前语言，承接装载、语言切换、本地化器重注入与变更广播。
    /// </summary>
    /// <remarks>
    /// 普通 C# 对象，由后端惰性创建、随会话 <see cref="Reset"/> 复位。 <br />
    /// 取数只经 <see cref="ILocalizationSource"/>；语言偏好取自检测链，每次语言操作前重走一遍。 <br />
    /// 语言是否落存档由门面决定，引擎只回报受理结果（<see cref="LastAcceptedLanguage"/>）。 <br />
    /// 数据未就绪时的自动重试按时间节流（<see cref="RetryIntervalSeconds"/>）。 <br />
    /// 仅限主线程调用。
    /// </remarks>
    internal sealed class LocalizationEngine
    {
        /// <summary>数据未就绪时两次自动重试之间的默认间隔（秒）。</summary>
        internal const float DEFAULT_RETRY_INTERVAL_SECONDS = 1f;

        private const int MAX_TRACKED_MISSING_KEYS = 256;

        private readonly ILocalizationSource _source;
        private readonly List<LocalizerBase> _localizers = new List<LocalizerBase>(32);
        private readonly HashSet<LocalizerBase> _localizerSet = new HashSet<LocalizerBase>();
        private readonly HashSet<Language> _warnedUnavailableLanguages = new HashSet<Language>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private readonly HashSet<string> _warnedMissingKeys = new HashSet<string>(StringComparer.Ordinal);
        private bool _hasLoggedMissingCap;
#endif

        private LocalizationTextStore _store = new LocalizationTextStore();
        private Func<(string Raw, string Source)> _preferenceDetector = LanguagePreference.Detect;
        private Language[] _exportedLanguages = Array.Empty<Language>();
        private string[] _exportedCodes = Array.Empty<string>();

        private Language _currentLanguage;
        private CultureInfo _formatCulture;
        private Language _pendingLanguage;
        private string _preferredRaw;
        private string _preferredSource;
        private UniTask _pendingLoad;
        private int _currentLanguageIndex = -1;
        private int _generation;
        private float _nextRetryTime;
        private float _retryIntervalSeconds = DEFAULT_RETRY_INTERVAL_SECONDS;
        private bool _exportedResolved;
        private bool _hasLoggedExportError;
        private bool _hasLoggedFormatError;
        private bool _hasLoggedLoadError;
        private bool _hasLoggedNoLanguage;
        private bool _hasLoggedReloadError;
        private bool _hasPreference;
        private bool _isHeaderLoaded;
        private bool _isLoading;
        private bool _isSwitching;

        /// <summary>
        /// 创建引擎。
        /// </summary>
        /// <param name="source">词条数据源；引擎的全部取数都经它。</param>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 <c>null</c>。</exception>
        internal LocalizationEngine(ILocalizationSource source)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
        }

        /// <summary>语言变更广播：先重注入全部本地化器，再触发；订阅者回调里取到的已是新语言。</summary>
        internal event Action<Language> LanguageChanged;

        /// <summary>自动重试间隔（秒）；数据未就绪时的查询按此节流。</summary>
        internal float RetryIntervalSeconds
        {
            get => _retryIntervalSeconds;
            set => _retryIntervalSeconds = value;
        }

        /// <summary>当前使用的语言；语言尚未解析时按检测链给的语言身份解析。</summary>
        internal Language CurrentLanguage
        {
            get
            {
                if (_currentLanguage != null) return _currentLanguage;
                if (!_hasPreference) RefreshPreference();

                return ResolvePreference(_preferredRaw);
            }
        }

        /// <summary>当前语言在语言头内的列下标；数据未就绪或语言未落实时为 -1。</summary>
        internal int CurrentLanguageIndex
        {
            get
            {
                EnsureLoaded();
                return _currentLanguageIndex;
            }
        }

        /// <summary>语言头（查询会触发懒装载）。</summary>
        internal IReadOnlyList<Language> LoadedLanguages
        {
            get
            {
                EnsureLoaded();
                return _store.Languages;
            }
        }

        /// <summary>语言数（查询会触发懒装载）。</summary>
        internal int LanguageCount
        {
            get
            {
                EnsureLoaded();
                return _store.LanguageCount;
            }
        }

        /// <summary>已装载列中最大的词条数（查询会触发懒装载）。</summary>
        internal int EntryCount
        {
            get
            {
                EnsureLoaded();
                return _store.GetEntryCount();
            }
        }

        /// <summary>常驻译文总字符数（查询会触发懒装载）。</summary>
        internal long ResidentChars
        {
            get
            {
                EnsureLoaded();
                return _store.ResidentChars;
            }
        }

        /// <summary>数据是否可用（当前语言已落实；只读快照，不触发懒装载）。</summary>
        /// <remarks>本地化器据此区分「数据未就绪」（静默推迟注入）与「词条真缺失」（告警）。 <br />
        /// 异步装载在途、或语言头就位但列取不到时都为 <c>false</c>：那两种状态下「查不到」不等于缺译。</remarks>
        internal bool IsDataLoaded => _currentLanguage != null;

        /// <summary>异步装载是否在途。</summary>
        internal bool IsLoading => _isLoading;

        /// <summary>当前语言是否从右向左书写（未就绪为 <c>false</c>）。</summary>
        internal bool IsCurrentLanguageRightToLeft => _currentLanguage?.IsRightToLeft ?? false;

        /// <summary>当前语言的格式化文化（数字/日期等随游戏语言而非设备系统文化）。</summary>
        internal CultureInfo FormatCulture => _formatCulture ?? CultureInfo.InvariantCulture;

        /// <summary>本轮显式切换受理到的语言：立即生效时为切换后的语言，数据未就绪时为记下的待应用意图；未被受理时为 <c>null</c>。</summary>
        internal Language LastAcceptedLanguage { get; private set; }

        /// <summary>最近一次检测链读数的来路（CommandLine / EditorSetting / SavedSetting / SystemLanguage）；还没走过检测链时为 <c>null</c>。</summary>
        internal string PreferredSource => _hasPreference ? _preferredSource : null;

        /// <summary>数据源的类型名（日志用）。</summary>
        internal string SourceName => _source.GetType().Name;

        /// <summary>数据源自报的语言序列（读数用，不触发懒装载）。</summary>
        internal IReadOnlyList<Language> ExportedLanguages
        {
            get
            {
                EnsureExported();
                return _exportedLanguages;
            }
        }

        /// <summary>数据源自报的语言码序列（读数用，不触发懒装载）。</summary>
        internal string[] ExportedLanguageCodes
        {
            get
            {
                EnsureExported();
                return _exportedCodes;
            }
        }

        /// <summary>已登记的本地化器数量。</summary>
        internal int LocalizerCount => _localizers.Count;

        /// <summary>
        /// 指定语言的列是否已装载（含「已装载的空列」）。
        /// </summary>
        /// <param name="index">语言列下标。</param>
        internal bool IsColumnLoaded(int index) => _store.IsColumnLoaded(index);

        #region 偏好 [PREFERENCE]

        /// <summary>
        /// 钉住语言偏好：此后不再走检测链，检测链成员也不再改写读数。
        /// </summary>
        /// <param name="rawValue">语言原值（Name 或 Code）。</param>
        /// <param name="source">来路标签（诊断用）。</param>
        internal void ApplyPreference(string rawValue, string source)
        {
            _preferenceDetector = null;
            _preferredRaw = rawValue;
            _preferredSource = source;
            _hasPreference = true;
        }

        /// <summary>
        /// 走一遍检测链并交出读数（偏好被钉住时读数不变）。
        /// </summary>
        /// <returns>语言原值（Name 或 Code）与来路。</returns>
        internal (string Raw, string Source) CapturePreference()
        {
            RefreshPreference();
            return (_preferredRaw, _preferredSource);
        }

        /// <summary>
        /// 重走一遍检测链并记下读数（偏好被钉住时不动）。
        /// </summary>
        /// <remarks>编辑器侧改了「编辑器语言」后由门面调用，让下一次语言操作用上新读数。</remarks>
        internal void RefreshPreference()
        {
            if (_preferenceDetector == null) return;

            var detected = _preferenceDetector();
            _preferredRaw = detected.Raw;
            _preferredSource = detected.Source;
            _hasPreference = true;
        }

        /// <summary>
        /// 解析语言偏好原值：语言头已就位时先在语言头内认身份，其次内置语言表；可用性按语言头判。
        /// </summary>
        /// <param name="rawValue">语言原值（Name 或 Code）。</param>
        /// <returns>认不出、或语言头已就位但没有该语言时落默认语言；语言头未就绪时退化为身份解析。</returns>
        /// <remarks>表里发行的自定义语言不在内置语言表里：存档记下的 Code 只能在语言头里认回来。</remarks>
        internal Language ResolvePreference(string rawValue)
        {
            if (string.IsNullOrEmpty(rawValue)) return LocalizationService.DefaultLanguage;
            if (_isHeaderLoaded && _store.TryFind(rawValue, out var shipped)) return shipped;

            if (!LanguageUtility.TryGetBuiltIn(rawValue, out var language)) return LocalizationService.DefaultLanguage;

            return _isHeaderLoaded && _store.IndexOf(language) < 0 ? LocalizationService.DefaultLanguage : language;
        }

        #endregion

        #region 装载 [LOADING]

        /// <summary>
        /// 确保语言头与当前语言的列就位。
        /// </summary>
        /// <returns>当前是否可取值；未就绪时按 <see cref="RetryIntervalSeconds"/> 节流重试。</returns>
        private bool EnsureLoaded()
        {
            if (_currentLanguage != null) return true;
            if (_isLoading || Time.realtimeSinceStartup < _nextRetryTime) return false;

            return (_isHeaderLoaded || TryLoadHeader()) && TryCommitInitialLanguage();
        }

        /// <summary>
        /// 解析并缓存数据源的语言自报。
        /// </summary>
        /// <returns>自报读到时为 <c>true</c>（空自报也算读到）；数据源抛出时为 <c>false</c>，原因只报一次。</returns>
        private bool EnsureExported()
        {
            if (_exportedResolved) return true;

            _exportedResolved = true;
            try
            {
                var reported = _source.LoadLanguageCodes();
                if (reported == null || reported.Count == 0)
                {
                    _exportedCodes = Array.Empty<string>();
                    _exportedLanguages = Array.Empty<Language>();
                    return true;
                }

                var codes = new string[reported.Count];
                for (var i = 0; i < codes.Length; i++) codes[i] = reported[i];

                _exportedCodes = codes;
                _exportedLanguages = LanguageUtility.Resolve(codes).ToArray();
                _hasLoggedExportError = false;
                return true;
            }
            catch (Exception ex)
            {
                // 读表抛出 ≠ 没生成配置：只报真实原因，不叠「请先生成配置」把排查方向带偏
                _exportedCodes = Array.Empty<string>();
                _exportedLanguages = Array.Empty<Language>();
                if (!_hasLoggedExportError)
                {
                    _hasLoggedExportError = true;
                    LogUtility.Error("Failed to read the language self-report from {0}: {1}", SourceName, ex);
                }

                return false;
            }
        }

        /// <summary>
        /// 丢弃语言自报缓存，下一次读数重新问数据源。
        /// </summary>
        internal void InvalidateExportedLanguages()
        {
            _exportedResolved = false;
            _hasLoggedExportError = false;
        }

        /// <summary>
        /// 装载语言头。
        /// </summary>
        /// <returns>语言头就位时为 <c>true</c>；自报为空或数据源抛出时为 <c>false</c>。</returns>
        private bool TryLoadHeader()
        {
            _nextRetryTime = Time.realtimeSinceStartup + _retryIntervalSeconds;

            // 装载路径每次都重新问数据源：上一次读到空自报后，配置可能已经生成
            _exportedResolved = false;
            if (!EnsureExported()) return false;

            if (_exportedLanguages.Length == 0)
            {
                if (!_hasLoggedLoadError)
                {
                    _hasLoggedLoadError = true;
                    LogUtility.Error("Failed to load localization language header, generate config first!");
                }

                return false;
            }

            _store.Begin(_exportedLanguages);
            _isHeaderLoaded = true;
            _hasLoggedLoadError = false;
            _hasLoggedNoLanguage = false;
            LogUtility.Info("Localization language header loaded ({0} languages).", _store.LanguageCount);
            return true;
        }

        /// <summary>
        /// 落实首启语言：待应用意图优先，其次检测链给的语言，该语言未随语言头发行时落首项。
        /// </summary>
        private bool TryCommitInitialLanguage()
        {
            var index = _pendingLanguage != null ? _store.IndexOf(_pendingLanguage) : -1;
            if (_pendingLanguage != null && index < 0) WarnLanguageUnavailable(_pendingLanguage);
            if (index < 0) index = _store.IndexOf(ResolveInitialLanguage());
            if (index < 0) index = 0;

            if (!TryLoadColumn(index)) return false;

            CommitLanguage(index);
            _pendingLanguage = null;
            return true;
        }

        /// <summary>
        /// 解析首启语言：检测链结果优先，该语言未随本批词条发行时按语言表首项兜底。
        /// </summary>
        /// <remarks>检测链给出的语言可能未随包发行，早退会让当前语言停在空值，使每条查询都露出 ID。</remarks>
        private Language ResolveInitialLanguage()
        {
            var detectedIndex = _store.IndexOf(CurrentLanguage);
            return detectedIndex >= 0 ? _store.LanguageAt(detectedIndex) : _store.LanguageAt(0);
        }

        /// <summary>
        /// 确保指定语言的列已装载。
        /// </summary>
        /// <param name="index">语言列下标。</param>
        /// <returns>列可用时为 <c>true</c>；数据源取不到时报一次 Error 并返回 <c>false</c>。</returns>
        private bool TryLoadColumn(int index)
        {
            if (_store.IsColumnLoaded(index)) return true;

            Dictionary<string, string> column = null;
            Exception error = null;
            try
            {
                column = _source.LoadLanguageColumn(_store.LanguageAt(index).Code);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            return TryApplyColumn(_store, index, column, error);
        }

        /// <summary>
        /// 换入一列；取不到（返回 <c>null</c> 或抛出）时只报一次 Error。
        /// </summary>
        /// <param name="store">目标存储。</param>
        /// <param name="index">语言列下标。</param>
        /// <param name="column">数据源给出的列。</param>
        /// <param name="error">数据源抛出的异常；未抛出时为 <c>null</c>。</param>
        private bool TryApplyColumn(LocalizationTextStore store, int index, Dictionary<string, string> column, Exception error)
        {
            if (column != null)
            {
                _hasLoggedLoadError = false;
                store.ApplyColumn(index, column);
                return true;
            }

            if (!_hasLoggedLoadError)
            {
                _hasLoggedLoadError = true;
                var language = store.LanguageAt(index);
                if (error != null) LogUtility.Error("Failed to load localized column for {0}: {1}", language, error);
                else LogUtility.Error("Failed to load localized column for {0} (source returned no data).", language);
            }

            return false;
        }

        #endregion

        #region 语言切换 [LANGUAGE SWITCH]

        /// <summary>
        /// 切换到指定语言。
        /// </summary>
        /// <param name="language">目标语言，例如 <see cref="Language.ChineseSimplified"/>。</param>
        /// <param name="logSource">是否在日志里标注检测链来路。</param>
        /// <remarks>要不要把这次选择记进存档由门面决定；直接调引擎的代码因此不写存档。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void ChangeLanguage(Language language, bool logSource)
        {
            RefreshPreference();
            LastAcceptedLanguage = null;
            SwitchTo(language, logSource);
        }

        /// <summary>
        /// 切换到指定语言（按 Name 或 Code；语言头已就位时自定义语言也按 Code 可选，认不出时落默认语言）。
        /// </summary>
        /// <param name="language">要切换的语言 Name 或 Code。</param>
        internal void ChangeLanguage(string language)
        {
            RefreshPreference();
            LastAcceptedLanguage = null;
            EnsureLoaded();

            // 显式切换只认身份、不判可用性：没发行的语言交给 SwitchTo 告警并保持当前语言
            SwitchTo(ResolveIdentity(language), false);
        }

        /// <summary>
        /// 按 Name 或 Code 认语言身份：语言头内优先（自定义语言在此列），其次内置语言表。
        /// </summary>
        /// <param name="value">语言的 Name 或 Code。</param>
        /// <returns>认不出的写法落默认语言。</returns>
        private Language ResolveIdentity(string value)
        {
            if (_isHeaderLoaded && _store.TryFind(value, out var shipped)) return shipped;

            return LanguageUtility.TryGetBuiltIn(value, out var builtIn) ? builtIn : LocalizationService.DefaultLanguage;
        }

        /// <summary>
        /// 切换到语言头内指定下标的语言。
        /// </summary>
        /// <param name="index">语言列下标。</param>
        internal void ChangeLanguage(int index)
        {
            RefreshPreference();
            LastAcceptedLanguage = null;
            EnsureLoaded();

            var count = _store.LanguageCount;
            if (index < 0 || index >= count)
            {
                LogUtility.Error("Language index {0} out of range [0, {1}).", index, count);
                return;
            }

            SwitchTo(_store.LanguageAt(index), false);
        }

        /// <summary>
        /// 切换的内部实现：重入拒绝、未就绪记意图、未发行告警、列取不到拒绝切换，落实后重注入并广播。
        /// </summary>
        /// <param name="language">目标语言。</param>
        /// <param name="logSource">是否在日志里标注检测链来路。</param>
        private void SwitchTo(Language language, bool logSource)
        {
            if (language == null) return;

            if (_isSwitching)
            {
                LogUtility.Error("ChangeLanguage({0}) is ignored: another language switch is already in progress.", language);
                return;
            }

            EnsureLoaded();
            if (!_isHeaderLoaded)
            {
                // 数据未就绪：记下意图，首次装载成功时优先应用；意图即用户的选择，受理即回报
                _pendingLanguage = language;
                LastAcceptedLanguage = language;
                if (!_hasLoggedNoLanguage)
                {
                    _hasLoggedNoLanguage = true;
                    LogUtility.Error("No language available!");
                }

                return;
            }

            if (_currentLanguage == language) return;

            var index = _store.IndexOf(language);
            if (index < 0)
            {
                WarnLanguageUnavailable(language);
                return;
            }

            // 显式切换由用户驱动、不在逐帧路径上：这次装载失败必须报出来，不被更早的懒装载失败闸门吞掉
            _hasLoggedLoadError = false;
            if (!TryLoadColumn(index)) return;

            CommitLanguage(index);
            LastAcceptedLanguage = _currentLanguage;
            if (logSource) LogUtility.Info($"Change the language: {_currentLanguage}(by {_preferredSource})");
            else LogUtility.Info($"Change the language: {_currentLanguage}");
        }

        /// <summary>
        /// 目标语言没随数据源发行：每门语言只告警一次。
        /// </summary>
        /// <param name="language">落空的目标语言。</param>
        private void WarnLanguageUnavailable(Language language)
        {
            if (language != null && _warnedUnavailableLanguages.Add(language))
            {
                LogUtility.Warning("Language {0} is not available.", language);
            }
        }

        /// <summary>
        /// 落实语言并广播：先重注入全部本地化器，再触发变更事件。
        /// </summary>
        /// <param name="index">语言列下标。</param>
        /// <remarks>以 <see cref="ArrayPool{T}"/> 租用快照遍历并逐项异常隔离，单个本地化器失败不影响其余，也不受注入期间集合变更影响。</remarks>
        private void CommitLanguage(int index)
        {
            _isSwitching = true;
            try
            {
                _currentLanguage = _store.LanguageAt(index);
                _currentLanguageIndex = index;
                _formatCulture = ResolveFormatCulture(_currentLanguage);

                var count = _localizers.Count;
                if (count > 0)
                {
                    var snapshot = ArrayPool<LocalizerBase>.Shared.Rent(count);
                    try
                    {
                        _localizers.CopyTo(snapshot);
                        for (var i = 0; i < count; i++)
                        {
                            var localizer = snapshot[i];
                            if (localizer == null) continue;

                            try
                            {
                                localizer.InvokeLocalize();
                            }
                            catch (Exception ex)
                            {
                                LogUtility.Error(ex);
                            }
                        }
                    }
                    finally
                    {
                        Array.Clear(snapshot, 0, count);
                        ArrayPool<LocalizerBase>.Shared.Return(snapshot);
                    }
                }

                LanguageChanged?.Invoke(_currentLanguage);
            }
            finally
            {
                _isSwitching = false;
            }
        }

        /// <summary>
        /// 强制重载词条（配置表热更、远程词库下发后调用）。
        /// </summary>
        /// <remarks>重载失败（自报读不到、新语言头下当前语言的列取不到）保留上一份可用快照。 <br />
        /// 换批后重注入全部本地化器并广播；语言未变也会广播，词条内容可能已更新。</remarks>
        internal void ReloadTexts()
        {
            if (_isSwitching)
            {
                LogUtility.Error("ReloadTexts is ignored: a language switch is already in progress.");
                return;
            }

            if (_isLoading)
            {
                LogUtility.Error("ReloadTexts is ignored: an asynchronous load is already in progress.");
                return;
            }

            RefreshPreference();
            _exportedResolved = false;
            if (!EnsureExported()) return;

            if (_exportedLanguages.Length == 0)
            {
                LogReloadFailureOnce(null);
                return;
            }

            // 先把目标语言的列装进新存储再换入：列取不到时上一份快照原样保留
            var next = new LocalizationTextStore();
            next.Begin(_exportedLanguages);
            var index = next.IndexOf(_currentLanguage ?? CurrentLanguage);
            if (index < 0)
            {
                // 当前语言被新语言头砍掉：待应用意图优先，否则落首项
                index = next.IndexOf(_pendingLanguage);
                if (index < 0) index = 0;
            }

            Dictionary<string, string> column = null;
            Exception error = null;
            try
            {
                column = _source.LoadLanguageColumn(next.LanguageAt(index).Code);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            if (column == null)
            {
                LogReloadFailureOnce(error);
                return;
            }

            next.ApplyColumn(index, column);
            _store = next;
            _isHeaderLoaded = true;
            _hasLoggedLoadError = false;
            _hasLoggedNoLanguage = false;
            _hasLoggedReloadError = false;
            _warnedUnavailableLanguages.Clear();
            _pendingLanguage = null;
            CommitLanguage(index);
        }

        /// <summary>
        /// 重载失败只报一次，并说明上一份快照被保留。
        /// </summary>
        /// <param name="error">数据源抛出的异常；未抛出时为 <c>null</c>。</param>
        private void LogReloadFailureOnce(Exception error)
        {
            if (_hasLoggedReloadError) return;

            _hasLoggedReloadError = true;
            LogUtility.Error("Failed to reload localization language header{0}; keeping the previous snapshot.",
                error != null ? ": " + error : " (source returned no data)");
        }

        /// <summary>
        /// 异步装载语言头与首启语言的列（启动期预热入口）。
        /// </summary>
        /// <returns>在途去重的装载任务；已就绪时立即完成。</returns>
        /// <remarks>装载在途期间同步查询按未就绪降级（返回 ID 原文），完成后自动重注入全部本地化器。</remarks>
        internal UniTask LoadAsync()
        {
            if (_currentLanguage != null) return UniTask.CompletedTask;
            if (_isLoading) return _pendingLoad;

            RefreshPreference();
            _isLoading = true;
            _pendingLoad = LoadAsyncCore().Preserve();
            return _pendingLoad;
        }

        /// <summary>
        /// 异步装载的实现：让出一帧后读语言头，再经数据源的异步口取首启语言的列。
        /// </summary>
        private async UniTask LoadAsyncCore()
        {
            var generation = _generation;
            var store = _store;
            try
            {
                await UniTask.Yield();
                if (generation != _generation) return;

                if (!_isHeaderLoaded && !TryLoadHeader()) return;
                if (_currentLanguage != null) return;

                var index = _pendingLanguage != null ? _store.IndexOf(_pendingLanguage) : -1;
                if (_pendingLanguage != null && index < 0) WarnLanguageUnavailable(_pendingLanguage);
                if (index < 0) index = _store.IndexOf(ResolveInitialLanguage());
                if (index < 0) index = 0;

                Dictionary<string, string> column = null;
                Exception error = null;
                try
                {
                    column = await _source.LoadLanguageColumnAsync(_store.LanguageAt(index).Code);
                }
                catch (Exception ex)
                {
                    error = ex;
                }

                // 让出期间会话被复位或词条被重载：这一份结果作废
                if (generation != _generation || !ReferenceEquals(store, _store)) return;
                if (!TryApplyColumn(_store, index, column, error)) return;

                CommitLanguage(index);
                _pendingLanguage = null;
            }
            finally
            {
                if (generation == _generation)
                {
                    _isLoading = false;
                    _pendingLoad = default;
                }
            }
        }

        /// <summary>
        /// 等待在途的异步装载结束。
        /// </summary>
        /// <param name="cancellationToken">取消令牌。</param>
        internal async UniTask WaitLoadingAsync(CancellationToken cancellationToken)
        {
            if (!_isLoading) return;

            await _pendingLoad.AttachExternalCancellation(cancellationToken);
        }

        #endregion

        #region 文本查询 [TEXT QUERIES]

        /// <summary>
        /// 词条是否存在于任一已装载的语言列（留空的词条也算存在）。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        internal bool Has(string id)
        {
            EnsureLoaded();
            return _store.HasKey(id);
        }

        /// <summary>
        /// 单趟按 ID 取当前语言译文，缺译按口径追踪一次，不返回 ID 原文。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        /// <param name="text">命中的译文；缺失、留空或数据未就绪时为 <c>null</c>。</param>
        /// <returns>取到译文时为 <c>true</c>。</returns>
        internal bool TryGetTextFromId(string id, out string text)
        {
            EnsureLoaded();
            text = ResolveTracked(id);
            return text != null;
        }

        /// <summary>
        /// 按 ID 取当前语言译文；缺译或数据未就绪时返回 ID 原文。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal string GetTextFromId(string id) => GetTextFromId(id, Array.Empty<object>());

        /// <summary>
        /// 按 ID 取当前语言译文并按游戏语言文化格式化；缺译返回 ID 原文，占位符非法时返回未格式化译文。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        /// <param name="args">格式化实参。</param>
        internal string GetTextFromId(string id, params object[] args)
        {
            EnsureLoaded();
            var text = ResolveTracked(id);
            if (text == null) return id;
            if (args == null || args.Length == 0) return text;

            try
            {
                return string.Format(FormatCulture, text, args);
            }
            catch (FormatException)
            {
                if (!_hasLoggedFormatError)
                {
                    _hasLoggedFormatError = true;
                    LogUtility.Error("Localized text '{0}' has invalid placeholders for {1} argument(s): \"{2}\"", id, args.Length, text);
                }

                return text;
            }
        }

        /// <summary>
        /// 不追踪缺译地读一门语言的译文（预览与诊断用，不触发懒装载）。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        /// <param name="language">目标语言；<c>null</c> 或等于当前语言时读当前语言的列。</param>
        /// <returns>译文；数据未就绪、列未装载或词条缺失时为 <c>null</c>。</returns>
        internal string PeekText(string id, Language language)
        {
            if (string.IsNullOrEmpty(id) || !_isHeaderLoaded) return null;

            var index = language == null || language == _currentLanguage ? _currentLanguageIndex : _store.IndexOf(language);
            return _store.Resolve(id, index);
        }

        /// <summary>
        /// 取当前语言的译文并追踪缺译。
        /// </summary>
        private string ResolveTracked(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;

            var text = _store.Resolve(id, _currentLanguageIndex);
            // 只有当前语言已落实才谈得上「缺译」；数据未就绪的漏 key 另有 Error 说明，不按缺译误报
            if (text == null && _currentLanguage != null) WarnMissingOnce(id);

            return text;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// 缺译告警：每个 key 只报一次，追踪规模有上限。
        /// </summary>
        private void WarnMissingOnce(string id)
        {
            if (_warnedMissingKeys.Contains(id)) return;

            if (_warnedMissingKeys.Count >= MAX_TRACKED_MISSING_KEYS)
            {
                if (!_hasLoggedMissingCap)
                {
                    _hasLoggedMissingCap = true;
                    LogUtility.Warning("Missing localization keys exceeded {0}; further misses are no longer reported individually.", MAX_TRACKED_MISSING_KEYS);
                }

                return;
            }

            _warnedMissingKeys.Add(id);
            LogUtility.Warning("Localized text '{0}' is missing for language '{1}'; the key itself is displayed.",
                id, _currentLanguage?.Code ?? "<unresolved>");
        }
#else
        /// <summary>
        /// 缺译告警：发布构建不追踪。
        /// </summary>
        private void WarnMissingOnce(string id)
        {
        }
#endif

        #endregion

        #region 本地化器 [LOCALIZERS]

        /// <summary>
        /// 登记本地化器（去重），语言落实与切换时随批次重注入。
        /// </summary>
        /// <param name="localizer">本地化器。</param>
        internal void RegisterLocalizer(LocalizerBase localizer)
        {
            if (localizer == null || !_localizerSet.Add(localizer)) return;

            _localizers.Add(localizer);
        }

        /// <summary>
        /// 摘除本地化器。
        /// </summary>
        /// <param name="localizer">本地化器。</param>
        internal void UnregisterLocalizer(LocalizerBase localizer)
        {
            if (localizer == null) return;

            _localizerSet.Remove(localizer);
            _localizers.Remove(localizer);
        }

        /// <summary>
        /// 本地化器是否已登记。
        /// </summary>
        /// <param name="localizer">本地化器。</param>
        internal bool IsRegistered(LocalizerBase localizer) => _localizerSet.Contains(localizer);

        #endregion

        #region 预览与诊断 [PREVIEW & DIAGNOSTICS]

        /// <summary>
        /// 为编辑器预览构建全语言列的存储。
        /// </summary>
        /// <returns>任一列取不到时为 <c>null</c>（数据源报了语言却给不出预览）；数据源抛出时异常原样上抛。</returns>
        internal LocalizationTextStore BuildPreviewStore()
        {
            if (!EnsureExported() || _exportedLanguages.Length == 0) return null;

            var store = new LocalizationTextStore();
            store.Begin(_exportedLanguages);
            for (var i = 0; i < _exportedLanguages.Length; i++)
            {
                var column = _source.LoadLanguageColumn(_exportedLanguages[i].Code);
                if (column == null) return null;

                store.ApplyColumn(i, column);
            }

            return store;
        }

        #endregion

        #region 复位与工具 [RESET & UTILITIES]

        /// <summary>
        /// 复位到全新会话：丢弃语言头、词条、当前语言、意图与本地化器登记，并让在途装载作废。
        /// </summary>
        internal void Reset()
        {
            _generation++;
            _store = new LocalizationTextStore();
            _localizers.Clear();
            _localizerSet.Clear();
            _warnedUnavailableLanguages.Clear();
            _exportedLanguages = Array.Empty<Language>();
            _exportedCodes = Array.Empty<string>();
            _currentLanguage = null;
            _formatCulture = null;
            _pendingLanguage = null;
            _pendingLoad = default;
            _currentLanguageIndex = -1;
            _nextRetryTime = 0;
            // 走检测链的读数随会话作废；被钉住的偏好（测试缝、显式交接）跨复位保留，连同它的来路标记
            if (_preferenceDetector != null)
            {
                _preferredRaw = null;
                _preferredSource = null;
                _hasPreference = false;
            }

            _exportedResolved = false;
            _hasLoggedExportError = false;
            _hasLoggedFormatError = false;
            _hasLoggedLoadError = false;
            _hasLoggedNoLanguage = false;
            _hasLoggedReloadError = false;
            _isHeaderLoaded = false;
            _isLoading = false;
            _isSwitching = false;
            LastAcceptedLanguage = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _warnedMissingKeys.Clear();
            _hasLoggedMissingCap = false;
#endif
        }

        /// <summary>
        /// 按语言 Code 解析格式化文化。
        /// </summary>
        private static CultureInfo ResolveFormatCulture(Language language)
        {
            if (language == null) return CultureInfo.InvariantCulture;

            try
            {
                return CultureInfo.GetCultureInfo(language.Code);
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.InvariantCulture;
            }
        }

        #endregion
    }
}
