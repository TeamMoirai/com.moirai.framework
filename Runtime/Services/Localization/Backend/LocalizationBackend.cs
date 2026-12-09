using UnityEngine.Scripting.APIUpdating;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Debugger;
using UnityEngine;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Diagnostics.CodeAnalysis;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化处理器抽象基类（策略模式抽象策略）：承载语言管理、语言切换、运行时覆盖与文本查询。
    /// </summary>
    /// <remarks>
    /// 词条存储与取值解析落在 <see cref="LocalizationStore"/>，与编辑器预览共用同一套解析路径。 <br />
    /// 默认整批加载、全语言常驻；数据源自报支持按语言取列时转为列模式，常驻与取值都只有当前语言列。
    /// </remarks>
    [Serializable]
    [ServiceDependency(typeof(IDebuggerService), typeof(IConfigTableService))]
    [MovedFrom(true, "Moirai.Atropos.Localization", "Moirai.Atropos", "LocalizationServiceHandler")]
    public abstract class LocalizationBackend : ServiceBase, ILocalizationService, IAsyncShutdownService
    {
        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        /// <summary>
        /// 处理器初始化。由容器在拓扑位驱动：容器编排（偏好已在懒链交接）随行——语言事件订阅、挂起本地化器回灌、调试面板。
        /// </summary>
        /// <remarks>容器外直驱（测试沙盒）只走后端自身初始化——与旧 <c>Internal_Init</c> 语义对齐。</remarks>
        protected override void OnInit()
        {
            _loadGeneration++;
            if (Context != null)
            {
                LocalizationService.OnHandlerInitialized(this, Context.GetRequiredService<IDebuggerService>());
            }
        }
        // 本地化器列表
        [NonSerialized] internal readonly List<LocalizerBase> _localizers = new List<LocalizerBase>();
        // 注册去重集合：与 _localizers 同进退——万级本地化器场景加载期注册 List.Contains 是 O(N²)，
        // HashSet 把判定收成 O(1)（列表保留注册序，重注入按序执行）
        [NonSerialized] private HashSet<LocalizerBase> _localizerSet;
        // 句柄式订阅表——静态事件那条路上"忘了注销"是唯一没人收口的泄漏，这里在关服时统一作废
        [NonSerialized] private readonly List<LanguageChangeSubscription> _subscriptions = new List<LanguageChangeSubscription>();
        [NonSerialized] private LocalizationStore _store;
        [NonSerialized] private Language _currentLanguage;
        // 装配侧交接进来的语言原值与来路；_preferredRaw 为 null 表示「没人交接过」，与空串（选了但未指定）是两种状态
        [NonSerialized] private string _preferredRaw;
        [NonSerialized] private string _preferredSource;
        // 本地化数据是否已加载（懒式初始化标记）
        [NonSerialized] private bool _dataLoaded;
        // 数据未就绪期间记录的切换意图（首次加载成功时优先应用，避免启动早期切语言被静默吞掉）
        [NonSerialized] private Language _pendingLanguage;
        // 数据加载失败日志只打一次（数据未就绪时每次查询都会重试加载，避免刷屏）
        [NonSerialized] private bool _hasLoggedLoadError;
        // "无可用语言"日志只打一次（ChangeLanguage 与 Activate 系列共一个闸门，成功加载后复位）
        [NonSerialized] private bool _hasLoggedNoLanguage;
        // 格式化失败日志只打一次（占位符与参数不匹配属表内缺陷，逐条刷屏会淹没日志）
        [NonSerialized] private bool _hasLoggedFormatError;
        // 当前语言在批内的列下标：查询热路径用，省去每次线性扫语言表
        [NonSerialized] private int _currentLanguageIndex = -1;
        // 切换中标记：本地化器注入回调里再切语言会打乱快照与事件顺序，直接拦下
        [NonSerialized] private bool _isSwitching;
        // 不存在的语言只在切换时警告一次
        [NonSerialized] private HashSet<Language> _warnedUnavailableLanguages;
        // 缺译追踪：覆盖层与当前语言都给不出译文的 key，去重记录，供 QA 巡检与调试面板展示
        [NonSerialized] private HashSet<string> _missingKeys;
        // 缺译事件总数（含同一 key 的重复命中）——与去重集合对照可分辨「大面积漏翻」与「高频单点漏翻」
        [NonSerialized] private int _missingKeyEvents;
        // 追踪集合饱和告警只打一次（饱和后计数照走，逐 key 记录与告警停摆，防异常配置刷爆内存与日志）
        [NonSerialized] private bool _hasLoggedMissingCap;
        // 格式化文化：跟随当前游戏语言（数字/日期分隔符与文案语言一致），语言切换时重解析；解析失败回落不变文化
        [NonSerialized] private CultureInfo _formatCulture;
        // 异步预加载在途标记：在途期间同步懒加载按未就绪降级（查询返回 ID 原文），并发 LoadAsync 共享同一任务
        [NonSerialized] private bool _isAsyncLoading;
        [NonSerialized] private UniTask _pendingLoadAsync;
        // 加载代际：每次 OnInit 递增；await 续体据此丢弃上一会话的迟到结果，不写回新 Store
        [NonSerialized] private int _loadGeneration;
        // 自报缓存：只在解析那趟问后端一次——候选面被 Inspector 逐拍重绘读到，
        // 逐拍问后端在未转表（装了兜底后端，每次查询都打 Error）时会把面板与日志一起淹掉
        [NonSerialized] private bool _exportedResolved;
        [NonSerialized] private string[] _exportedCodes = Array.Empty<string>();
        [NonSerialized] private Language[] _exportedLanguages = Array.Empty<Language>();
        // 自报读取抛出的日志只打一次（成功后复位）
        [NonSerialized] private bool _hasLoggedSelfReportError;

        /// <summary>缺译追踪集合的最大容量。</summary>
        private const int MAX_TRACKED_MISSING_KEYS = 256;

        /// <summary>当前使用的本地化语言；没交接过偏好时为 <see cref="Language.Unspecified"/>。</summary>
        /// <remarks>交接过但解析不出来时落 <see cref="LocalizationService.DefaultLanguage"/>，连它也没发行时才由首启兜底落到语言表首项。</remarks>
        public Language CurrentLanguage
            => _currentLanguage ?? (_preferredRaw == null ? Language.Unspecified : ResolvePreference(_preferredRaw));

        /// <summary>本轮切换受理到的语言：立即生效时为切换后的当前语言，数据未就绪时为新记下的待应用意图；未被受理时为 null。</summary>
        /// <remarks>
        /// 每进入一次切换内部实现先复位，服务外观读到的因此必然是<strong>它刚发起的那次</strong>请求的结果，不是上一轮的残留。
        /// 要不要把用户的选择记进存档由服务决定（见 <see cref="LocalizationService"/> 的切换入口），后端只出这一个读数。
        /// </remarks>
        internal Language LastAcceptedLanguage { get; private set; }

        /// <summary>
        /// 交接语言偏好：原值与来路都由装配侧算好交进来，本处理器不再向外询问。
        /// </summary>
        /// <remarks>
        /// 「没交接过」与「交接过空串」是两种状态：前者算未选（<see cref="CurrentLanguage"/> 给 <see cref="Language.Unspecified"/>），
        /// 后者仍走身份解析落默认语言。交接点集中在 <see cref="LocalizationService"/> 的偏好交接处——服务要在处理器被查询之前先走一遍检测链，
        /// 否则首启会兜到语言表首项而不是用户要的语言。
        /// </remarks>
        /// <param name="rawValue">检测链给出的语言原值（Name 或 Code）。</param>
        /// <param name="source">该原值来自哪一路（诊断用：CommandLine / EditorSetting / SavedSetting / ChannelBake / SystemLanguage）。</param>
        internal void ApplyPreference(string rawValue, string source)
        {
            _preferredRaw = rawValue;
            _preferredSource = source;
        }

        /// <summary>最近一次交接进来的偏好来路（诊断与切换日志用；没交接过时为 null）。</summary>
        internal string AppliedPreferenceSource => _preferredSource;

        /// <summary>
        /// 语言偏好原值的解析入口（唯一实现）：身份按内置语言表解析，可用性按<b>本处理器</b>已装载的语言批判。
        /// </summary>
        /// <remarks>
        /// 认不出、或批已就绪但本批没有该语言时落 <see cref="LocalizationService.DefaultLanguage"/>；批未就绪时退化为身份解析。
        /// 外观的 <see cref="LocalizationService.ToLanguage(string,bool)"/> 在 onlySupported 档委派到这里，
        /// 判定实现因此只有一份——独立实例（Settings 里那份预览用的、测试直建的探针）不该被「已注册的另一个处理器」的批态改写答案。
        /// </remarks>
        internal Language ResolvePreference(string rawValue)
        {
            if (string.IsNullOrEmpty(rawValue)) return LocalizationService.DefaultLanguage;
            if (!LocalizationService.TryGetBuiltInLanguage(rawValue, out var language)) return LocalizationService.DefaultLanguage;

            return _dataLoaded && !IsLanguageAvailable(language) ? LocalizationService.DefaultLanguage : language;
        }

        /// <summary>当前语言索引（数据未就绪或语言未解析时为 -1）。</summary>
        public int CurrentLanguageIndex
        {
            get
            {
                EnsureLocalizedStringsLoaded();
                return _currentLanguageIndex;
            }
        }

        /// <summary>数据是否已加载完成（<c>ToLanguage</c> 的「支持性」判定在未加载时退化为身份解析）。</summary>
        public bool IsDataLoaded => _dataLoaded;

        /// <summary>当前语言是否从右向左书写（未就绪为 <c>false</c>）。</summary>
        public bool IsCurrentLanguageRightToLeft => _currentLanguage?.IsRightToLeft ?? false;

        /// <summary>
        /// 语言是否在当前批内（调用方须已确认数据加载完成，见 <see cref="IsDataLoaded"/>）。
        /// </summary>
        internal bool IsLanguageAvailable(Language language) => language != null && Store.IndexOf(language) >= 0;

        /// <summary>当前批内收录的语言，列序即批内列下标顺序；数据未就绪时为空。</summary>
        /// <remarks>语言真相源唯一：语言头随批自报，不存在第二份全局注册表。</remarks>
        public IReadOnlyList<Language> LoadedLanguages
        {
            get
            {
                EnsureLocalizedStringsLoaded();
                return Store.Batch.Languages;
            }
        }

        /// <summary>
        /// 覆写点：本数据源自报的语言代码序列，顺序即批内列序；默认不自报。
        /// </summary>
        /// <remarks>
        /// 只在解析那趟被问一次：结果连同解析出的语言一起缓存（见 <see cref="ExportedLanguageCodes"/> 与 <see cref="ExportedLanguages"/>），
        /// 所以候选面每次重绘不会再打后端——未转表时装了兜底后端的场景，逐拍打 Error 会把 Inspector 与日志一起淹掉。 <br />
        /// 自报集合发生变化（换后端、热更下发）时调 <see cref="InvalidateExportedLanguages"/>；成功换批与整批重载已自动作废缓存。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected virtual IReadOnlyList<string> SelfReportedLanguageCodes() => Array.Empty<string>();

        /// <summary>本数据源自报的语言代码，顺序即批内列序；没有语言可报的后端为空。</summary>
        /// <remarks>
        /// 与 <see cref="LoadedLanguages"/> 的分工：本成员答「数据源有哪几门语言」，<b>不触发装载</b>，非播放态与服务未注册时都能读；
        /// 那份答「当前批内收录了哪几门」，读它会懒加载。语言真相源只有「数据源自报」这一条，框架不回落任何全局注册表。 <br />
        /// 要列语言选项目标请优先用 <see cref="ExportedLanguages"/>：本成员是后端交出的原样序列，可能含空码与重码。
        /// </remarks>
        public IReadOnlyList<string> ExportedLanguageCodes
        {
            get
            {
                EnsureExportedLanguages();
                return _exportedCodes;
            }
        }

        /// <summary>自报代码解析成的语言，已去空码与去重码——认不出的码按自定义语言直通；不自报时为空。</summary>
        /// <remarks>
        /// 解析只走 <see cref="LocalizationService.ResolveLanguages"/> 这一个入口，与装批、编辑器预览同一套语言口径。
        /// 因去空去重，本序列可能比 <see cref="ExportedLanguageCodes"/> 短，两者的下标不保证互相指向同一门语言。
        /// </remarks>
        public IReadOnlyList<Language> ExportedLanguages
        {
            get
            {
                EnsureExportedLanguages();
                return _exportedLanguages;
            }
        }

        /// <summary>
        /// 作废自报缓存，下次访问重新问后端。
        /// </summary>
        /// <remarks>换批与整批重载会自动调用；只有「后端自己换了集合」才需要外部显式调用。</remarks>
        internal void InvalidateExportedLanguages()
        {
            _exportedResolved = false;
        }

        private void EnsureExportedLanguages()
        {
            if (_exportedResolved) return;

            IReadOnlyList<string> reported;
            try
            {
                reported = SelfReportedLanguageCodes();
                _hasLoggedSelfReportError = false;
            }
            catch (Exception ex)
            {
                // 自报面会被 Inspector 的重绘路径读到：后端抛出不能打断绘制，也不能每拍刷一条
                reported = Array.Empty<string>();
                if (!_hasLoggedSelfReportError)
                {
                    _hasLoggedSelfReportError = true;
                    LogUtility.Error("Failed to read the language self-report from {0}: {1}", GetType().Name, ex);
                }
            }

            if (reported == null) reported = Array.Empty<string>();

            // 留住一份自己的副本：后端返回可增删的列表时，原地改写不该悄悄改变已解析的结果
            var codes = new string[reported.Count];
            for (var i = 0; i < codes.Length; i++) codes[i] = reported[i];

            _exportedCodes = codes;
            _exportedLanguages = codes.Length == 0
                ? Array.Empty<Language>()
                : LocalizationService.ResolveLanguages(codes).ToArray();
            _exportedResolved = true;
        }

        /// <summary>已加载的词条数（数据未就绪时为 0）。</summary>
        public int EntryCount
        {
            get
            {
                EnsureLocalizedStringsLoaded();
                return Store.EntryCount;
            }
        }

        /// <summary>已加载的语言数（数据未就绪时为 0）。</summary>
        public int LanguageCount
        {
            get
            {
                EnsureLocalizedStringsLoaded();
                return Store.LanguageCount;
            }
        }

        /// <summary>全部语言列的译文总字符数。</summary>
        /// <remarks>UTF-16 下每字符 2 字节，是常驻译文的<b>下限</b>估算（不含字符串对象头与字典开销），
        /// 用于判断是否到了必须按语言拆包加载的量级。</remarks>
        public long ResidentChars
        {
            get
            {
                EnsureLocalizedStringsLoaded();
                return Store.ResidentChars;
            }
        }

        /// <summary>已记录的去重缺译 key 数（纯诊断读取，不触发数据加载）。</summary>
        public int MissingKeyCount => _missingKeys?.Count ?? 0;

        /// <summary>缺译事件总数，含同一 key 的重复命中（纯诊断读取，不触发数据加载）。</summary>
        public int MissingKeyEventCount => _missingKeyEvents;

        /// <summary>
        /// 取已记录缺译 key 的有序快照（诊断用；不触发数据加载）。
        /// </summary>
        public string[] GetMissingKeys()
        {
            if (_missingKeys == null || _missingKeys.Count == 0) return Array.Empty<string>();

            var keys = new string[_missingKeys.Count];
            _missingKeys.CopyTo(keys);
            Array.Sort(keys, StringComparer.Ordinal);
            return keys;
        }

        /// <summary>
        /// 清空缺译记录（QA 巡检回合之间重置）。
        /// </summary>
        public void ClearMissingKeys()
        {
            _missingKeys?.Clear();
            _missingKeyEvents = 0;
            _hasLoggedMissingCap = false;
        }

        /// <summary>当语言改变时调用。</summary>
        /// <remarks>在全部本地化器重注入<em>之后</em>触发，回调内查询文本即已是新语言。
        /// 需要「关服自动摘除」的订阅请用 <see cref="SubscribeLanguageChanged"/>。</remarks>
        public event Action<Language> onLanguageChanged;

        /// <summary>存储与解析引擎。延迟创建：处理器会被 Settings 以 SerializeReference 还原，构造器不一定跑。</summary>
        private LocalizationStore Store => _store ??= new LocalizationStore();

        protected override void OnShutdown()
        {
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                LocalizationService.InvalidateHandler(this);
            }
            // 编排收尾以「装配过」为闸（就绪判据在关停体内恒假）：世界销毁兜底会对未 OnInit 的服务也驱动 OnShutdown
            if (WasInitialized && Context != null)
            {
                LocalizationService.OnHandlerShuttingDown(this);
            }

            _currentLanguage = null;
            _preferredRaw = null;
            _preferredSource = null;
            _dataLoaded = false;
            _pendingLanguage = null;
            LastAcceptedLanguage = null;
            _hasLoggedLoadError = false;
            _hasLoggedSelfReportError = false;
            // 自报缓存随会话作废：下一次取数重新问后端（换后端、换批都在这一趟之后）
            _exportedResolved = false;
            _hasLoggedNoLanguage = false;
            _hasLoggedFormatError = false;
            _currentLanguageIndex = -1;
            _isSwitching = false;
            _warnedUnavailableLanguages = null;
            _missingKeys = null;
            _missingKeyEvents = 0;
            _hasLoggedMissingCap = false;
            _formatCulture = null;
            _isAsyncLoading = false;
            _pendingLoadAsync = default;
            _localizers.Clear();
            _localizerSet?.Clear();
            _localizerSet = null;

            if (_subscriptions.Count > 0)
            {
                var snapshot = _subscriptions.ToArray();
                _subscriptions.Clear();
                foreach (var subscription in snapshot)
                {
                    subscription?.Invalidate();
                }
            }

            // 存储连同覆盖层一起丢弃——覆盖层不跨关服存活，否则热改文案会串进下一次会话
            _store?.Clear();
            _store = null;
        }

        #region 数据源 [DATA SOURCE]

        /// <summary>
        /// 编辑器预览用的一批词条（基类不提供）。
        /// </summary>
        /// <remarks>
        /// 预览要同时看到所有语言列，且必须在没有服务世界时成立，因此取数由每个数据源自己实现。
        /// 返回 <c>null</c> 即「本后端不给预览」，调用侧按不可用降级（组件显示 ID），基类不代取也不回落任何全局表。
        /// </remarks>
        internal virtual LocalizationTextBatch LoadEditorPreviewBatch() => null;

        /// <summary>
        /// 加载一批本地化词条（推荐扩展点）。
        /// </summary>
        /// <remarks>
        /// 批自带语言头，列下标顺序即 <see cref="LocalizationTextBatch.Languages"/> 的顺序，接收方只需校验二者等长。
        /// </remarks>
        internal virtual LocalizationTextBatch LoadLocalizedTextBatch()
        {
            var (languages, strings) = LoadLocalizedData();
            return new LocalizationTextBatch(languages, strings, "legacy");
        }

        /// <summary>
        /// 加载本地化数据源（兼容扩展点；新实现应改用 <see cref="LoadLocalizedTextBatch"/>）。
        /// </summary>
        /// <returns>语言列表与本地化字符串字典。</returns>
        protected virtual (List<Language> languages, Dictionary<string, List<string>> strings) LoadLocalizedData()
            => (new List<Language>(), new Dictionary<string, List<string>>());

        /// <summary>
        /// 异步加载本地化词条（异步扩展点；默认包装同步 <see cref="LoadLocalizedTextBatch"/>）。
        /// </summary>
        /// <remarks>大数据源（远程词库、分通道流式表）应覆写为真正的异步实现。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal virtual UniTask<LocalizationTextBatch> LoadLocalizedTextBatchAsync()
            => UniTask.FromResult(LoadLocalizedTextBatch());

        /// <summary>
        /// 异步确保本地化数据已加载（启动期预热的推荐入口）。
        /// </summary>
        /// <remarks>
        /// 幂等且在途去重：并发调用共享同一任务，已加载时立即完成。 <br />
        /// 完成后与同步首载走同一条语言解析 + 重注入 + 广播路径。
        /// </remarks>
        public UniTask LoadAsync()
        {
            if (_dataLoaded) return UniTask.CompletedTask;
            if (_isAsyncLoading) return _pendingLoadAsync;

            _isAsyncLoading = true;
            // Preserve 语义：并发调用方共享并各自等待同一任务——UniTask 默认禁止二次等待
            _pendingLoadAsync = LoadAsyncCore().Preserve();
            return _pendingLoadAsync;
        }

        /// <summary>异步加载期间是否仍在途（诊断用，不触发任何加载）。</summary>
        internal bool IsLoading => _isAsyncLoading;

        /// <summary>
        /// 异步关闭：预算内等待在途本地化加载任务收尾，再放行同步兑底。
        /// </summary>
        /// <remarks>
        /// 在途任务经 <c>Preserve</c> 共享（可重复等待）；已加载或未在途时立即完成。 <br />
        /// 不在此置位任何关停门：加载结果的换入/重注入路径自带幂等判据，同步 <c>OnShutdown</c> 行为不变。
        /// </remarks>
        public async UniTask OnShutdownAsync(CancellationToken cancellationToken)
        {
            if (!_isAsyncLoading)
            {
                return;
            }

            // 预算令牌取消时停止等待：在途加载本身由代际校验与服务令牌收尾，这里只放弃监视
            await _pendingLoadAsync.AttachExternalCancellation(cancellationToken);
        }

        /// <summary>
        /// 异步加载核心：取批、换入、语言解析与首启切换。
        /// </summary>
        private async UniTask LoadAsyncCore()
        {
            int generation = _loadGeneration;
            // 会话失效：关停中、已关闭，或 await 期间发生复活（代际变化）。三种情况的迟到结果一律不写回。
            bool IsCurrent() => generation == _loadGeneration && State < EServiceState.ShuttingDown;

            try
            {
                if (SupportsPerLanguageLoad)
                {
                    // 列模式无"整批"可取：让出一帧后装语言头，列按需装载
                    await UniTask.Yield();
                    if (!IsCurrent()) return;
                    EnsurePerLanguageHeaderLoaded();
                }
                else
                {
                    LocalizationTextBatch batch;
                    Exception sourceError = null;
                    try
                    {
                        batch = await LoadLocalizedTextBatchAsync();
                    }
                    catch (Exception ex)
                    {
                        // 与同步路径同一约定：异常不外抛，交统一出口只报一次
                        batch = null;
                        sourceError = ex;
                    }

                    // 加载在途时处理器已开始关停或已复活：结果一律丢弃，不得把批写进下一次会话的新存储
                    if (!IsCurrent()) return;

                    ApplyLoadedBatch(batch, sourceError);
                }
            }
            finally
            {
                // 旧会话续体不得清掉新会话的在途标记
                if (generation == _loadGeneration)
                {
                    _isAsyncLoading = false;
                    _pendingLoadAsync = default;
                }
            }

            if (!IsCurrent() || Store.LanguageCount == 0) return;

            CompleteLoad();
        }

        /// <summary>声明本处理器支持按语言列加载（可选契约；默认 <c>false</c>，即整批加载、全语言常驻）。</summary>
        /// <remarks>
        /// 覆写为 <c>true</c> 必须同时实现 <see cref="LoadLanguageHeader"/> 与 <see cref="LoadLanguageColumn"/>； <br />
        /// 启用后常驻降为「语言头 + 当前语言列」，是否值得按 <see cref="ResidentChars"/> 量级判断。
        /// </remarks>
        protected virtual bool SupportsPerLanguageLoad => false;

        /// <summary>
        /// 取语言头（可用语言与其列序；<b>按语言列模式必须实现</b>）。
        /// </summary>
        /// <returns>可用语言列表；<c>null</c>/空表示未就绪（保持重试，与整批空批同语义）。</returns>
        protected virtual IReadOnlyList<Language> LoadLanguageHeader() => null;

        /// <summary>
        /// 取单一语言列：<b>按语言列模式必须实现</b>。
        /// </summary>
        /// <param name="language">目标语言（来自语言头）。</param>
        /// <returns>key → 译文；返回 <c>null</c> 视为加载失败（下次访问重试），
        /// 空字典视为「已加载的空列」（语言在头内但暂无词条，不再重试）。</returns>
        protected virtual Dictionary<string, string> LoadLanguageColumn(Language language) => null;

        /// <summary>
        /// 懒式加载本地化数据源并解析当前语言。
        /// </summary>
        /// <remarks>
        /// 数据加载依赖资源服务，注册期资源尚未就绪，故推迟到首次访问多语言 API 时执行。 <br />
        /// 批为空或列数失配都视为数据未就绪，不置成功标记，下次访问自动重试； <br />
        /// 异步预加载在途期间查询按未就绪降级（返回 ID 原文），不并发加载。
        /// </remarks>
        private void EnsureLocalizedStringsLoaded()
        {
            if (_dataLoaded || _isAsyncLoading) return;

            if (SupportsPerLanguageLoad)
            {
                EnsurePerLanguageHeaderLoaded();
            }
            else
            {
                LoadLocalizedStrings();
            }

            if (Store.LanguageCount == 0) return;

            CompleteLoad();
        }

        /// <summary>
        /// 数据就绪后的统一收口：置已载标记并落实语言切换意图或首启检测。
        /// </summary>
        /// <remarks>同步懒加载、异步预加载与按语言列模式共用，保证三条路径的语言解析与持久化语义一致。</remarks>
        private void CompleteLoad()
        {
            _dataLoaded = true;
            // 未就绪期间记录的切换意图优先于首启检测链（那份意图是用户的显式选择，服务发起时就把语言记进了存档）；
            // 没有意图时走首启检测，检测出来的语言不落存档——要不要记住用户的选择从来不由后端决定
            var pending = _pendingLanguage;
            _pendingLanguage = null;
            ApplyLanguage(pending ?? ResolveInitialLanguage(), true);
        }

        /// <summary>
        /// 装载按语言列模式的语言头（幂等；头为空保持重试，错误只报一次）。
        /// </summary>
        private void EnsurePerLanguageHeaderLoaded()
        {
            if (Store.LanguageCount > 0) return;

            IReadOnlyList<Language> header = null;
            Exception error = null;
            try
            {
                header = LoadLanguageHeader();
            }
            catch (Exception ex)
            {
                error = ex;
            }

            if (header == null || header.Count == 0)
            {
                if (!_hasLoggedLoadError)
                {
                    _hasLoggedLoadError = true;
                    if (error != null)
                    {
                        LogUtility.Error("Failed to load localization language header from {0}: {1}", GetType().Name, error);
                    }
                    else
                    {
                        LogUtility.Error("Failed to load localization language header, generate config first!");
                    }
                }

                return;
            }

            _hasLoggedLoadError = false;
            _hasLoggedNoLanguage = false;

            // 头去重（重复语言只留首个——列下标按首现序）
            var languages = new List<Language>(header.Count);
            for (var i = 0; i < header.Count; i++)
            {
                if (header[i] != null && !languages.Contains(header[i])) languages.Add(header[i]);
            }

            Store.BeginSparse(languages.ToArray());
            LogUtility.Info("Localization language header loaded ({0} languages, per-language mode).", languages.Count);
        }

        /// <summary>
        /// 从数据源取一批词条并换入存储。
        /// </summary>
        private void LoadLocalizedStrings()
        {
            LocalizationTextBatch batch;
            Exception sourceError = null;
            try
            {
                batch = LoadLocalizedTextBatch();
            }
            catch (Exception ex)
            {
                // 异常留住不外抛（否则每次查询都抛一遍），交给下面的统一出口只报一次
                batch = null;
                sourceError = ex;
            }

            ApplyLoadedBatch(batch, sourceError);
        }

        /// <summary>
        /// 把取到的批（或取数异常）换入存储。
        /// </summary>
        /// <remarks>
        /// 同步懒加载与异步预加载共用的统一出口：异常只报一次、成功复位闸门、列数失调整批拒载并保留旧快照。
        /// </remarks>
        private void ApplyLoadedBatch(LocalizationTextBatch batch, Exception sourceError)
        {
            if (batch == null || batch.Languages.Length == 0)
            {
                // 数据未就绪时每次查询都会重试进入此处，错误日志只打一次
                if (_hasLoggedLoadError) return;
                _hasLoggedLoadError = true;

                // 取数抛了异常时不得念"先生成配置"：那会把一次读表失败说成配表缺失，
                // 真因反倒无人看。异常连堆栈一并落进这条日志
                if (sourceError != null)
                {
                    LogUtility.Error("Failed to load localized text from {0}: {1}", GetType().Name, sourceError);
                    return;
                }

                LogUtility.Error("Failed to load localized text, generate config first!");
                return;
            }

            if (Store.TryApply(batch, out var rejectedKey))
            {
                // 成功即复位闸门：之后再次失败（热更包损坏等）仍应能上报，而不是永久哑火
                _hasLoggedLoadError = false;
                _hasLoggedNoLanguage = false;
                // 换批即换数据形态：自报缓存跟着作废，热更后语言集合变化才能立刻反映到候选面
                InvalidateExportedLanguages();
                LogUtility.Info("Load Localized Text Success! [{0}] {1} entries x {2} languages",
                    batch.SourceId, batch.Strings.Count, batch.Languages.Length);
                return;
            }

            // 语言列数与语言数失配会表现为"显示错误语言"而非报错，必须在加载期整批拦下；
            // 拒载时保留上一份可用快照——换批失败不该把本来能显示的文案一起抹掉
            if (!_hasLoggedLoadError)
            {
                _hasLoggedLoadError = true;
                LogUtility.Error("Localized strings '{0}' from source '{1}' has a column count that mismatches the {2} declared languages; the whole batch is rejected.",
                    rejectedKey, batch.SourceId, batch.Languages.Length);
            }
        }

        /// <summary>
        /// 强制重载本地化词条：换入新词条快照，并按当前语言重注入、广播。
        /// </summary>
        /// <remarks>
        /// 配置表热更、远程词库下发后调用。 <br />
        /// 未换入新快照时一切保持不动（旧快照、当前语言、已显示文案）。 <br />
        /// 换入后当前语言仍在批内则强制重注入并广播（语言未变但词条可能已更新），
        /// 不在批内则按检测链、再按语言表首项兜底重选；覆盖层不被换批清空。
        /// </remarks>
        public void ReloadTexts()
        {
            if (_isSwitching)
            {
                // 与嵌套 ChangeLanguage 同理：注入回调里重载会打乱快照与事件顺序
                LogUtility.Error("ReloadTexts is ignored: a language switch is already in progress.");
                return;
            }

            if (SupportsPerLanguageLoad)
            {
                ReloadPerLanguageTexts();
                return;
            }

            var previousGeneration = Store.Generation;
            LoadLocalizedStrings();
            if (Store.LanguageCount == 0)
            {
                // 从未成功加载过：维持未就绪，后续查询继续走懒加载重试
                _dataLoaded = false;
                return;
            }

            _dataLoaded = true;
            if (Store.Generation == previousGeneration) return;

            ReapplyCurrentLanguageAfterReload();
        }

        /// <summary>
        /// 换批后落实当前语言：仍在批内则强制重注入并广播，不在批内则按检测链、再按语言表首项兜底重选。
        /// </summary>
        /// <remarks>当前语言未变时词条也可能已更新，故仍走重注入与广播。</remarks>
        private void ReapplyCurrentLanguageAfterReload()
        {
            var currentIndex = Store.IndexOf(_currentLanguage);
            if (currentIndex < 0)
            {
                ApplyLanguage(ResolveInitialLanguage(), true);
                return;
            }

            _currentLanguageIndex = currentIndex;
            ReinjectLocalizers();
            RaiseLanguageChanged(_currentLanguage);
        }

        /// <summary>
        /// 按语言列模式热重载：重取语言头与列缓存。
        /// </summary>
        /// <remarks>
        /// 头取不到时保留旧快照（与整批拒载同语义）；头变更后当前语言不在新头内则按兜底重选；覆盖层不被重载清空。
        /// </remarks>
        private void ReloadPerLanguageTexts()
        {
            IReadOnlyList<Language> header = null;
            Exception error = null;
            try
            {
                header = LoadLanguageHeader();
            }
            catch (Exception ex)
            {
                error = ex;
            }

            if (header == null || header.Count == 0)
            {
                // 头坏了不把旧文案一起抹掉；错误只报一次
                if (!_hasLoggedLoadError)
                {
                    _hasLoggedLoadError = true;
                    LogUtility.Error("Failed to reload localization language header{0}; keeping the previous snapshot.", error != null ? ": " + error : " (source returned no data)");
                }

                return;
            }

            Store.ClearData();

            var languages = new List<Language>(header.Count);
            for (var i = 0; i < header.Count; i++)
            {
                if (header[i] != null && !languages.Contains(header[i])) languages.Add(header[i]);
            }

            Store.BeginSparse(languages.ToArray());

            _dataLoaded = true;

            var currentIndex = Store.IndexOf(_currentLanguage);
            if (currentIndex < 0)
            {
                // 当前语言被热更砍掉：走完整切换流程重选（列装载含在其中）
                ApplyLanguage(ResolveInitialLanguage(), true);
                return;
            }

            _currentLanguageIndex = currentIndex;
            // 目标列必须先装上再重注入：列装载失败宁可不切广播也不能让界面整屏露 key
            if (!EnsureColumnLoaded(currentIndex, true)) return;

            ReinjectLocalizers();
            RaiseLanguageChanged(_currentLanguage);
        }

        /// <summary>
        /// 解析首启语言：检测链结果优先，该语言未随本批词条发行时按语言表首项兜底。
        /// </summary>
        /// <remarks>
        /// 检测链给出的语言可能未随包发行，早退会让 <see cref="_currentLanguage"/> 停在 <c>null</c>，使每条查询都露出 ID。
        /// </remarks>
        private Language ResolveInitialLanguage()
        {
            var detectedIndex = Store.IndexOf(CurrentLanguage);
            return detectedIndex >= 0 ? Store.LanguageAt(detectedIndex) : Store.LanguageAt(0);
        }

        #endregion

        #region 语言切换 [LANGUAGE SWITCH]

        /// <summary>
        /// 更改当前语言。
        /// </summary>
        /// <param name="language">例如：<see cref="Language.ChineseSimplified"/>。</param>
        /// <param name="logSource">是否打印设置来源。</param>
        /// <remarks>要不要把这次选择记进存档由 <see cref="LocalizationService"/> 的切换入口决定；直接调处理器的代码因此不写存档。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ChangeLanguage(Language language, bool logSource = false) => ApplyLanguage(language, logSource);

        /// <summary>
        /// 更改当前语言的内部实现，并把本轮受理结果记进 <see cref="LastAcceptedLanguage"/>。
        /// </summary>
        /// <param name="language">目标语言。</param>
        /// <param name="logSource">是否打印设置来源。</param>
        private void ApplyLanguage(Language language, bool logSource)
        {
            if (_isSwitching)
            {
                // 注入回调内嵌套切换会让快照与事件顺序失效，且极易造成无限递归
                // 拒收的一趟不动受理标记，否则会抹掉外层那次的结果
                LogUtility.Error("ChangeLanguage({0}) is ignored: another language switch is already in progress.", language);
                return;
            }

            LastAcceptedLanguage = null;
            EnsureLocalizedStringsLoaded();

            if (Store.LanguageCount == 0)
            {
                // 数据未就绪（配置表未生成/包未下载完）：记录切换意图，首次加载成功时优先应用，
                // 用户在启动早期改语言不该被静默吞掉后落回检测链默认
                _pendingLanguage = language;
                // 意图就是用户点的那门语言：受理即回报，服务据此落存档（等它真的装上才写会把早上的选择留在窗外）
                LastAcceptedLanguage = language;
                LogNoLanguageOnce();
                return;
            }

            if (_currentLanguage == language) return;

            var languageIndex = Store.IndexOf(language);
            if (languageIndex == -1)
            {
                WarnLanguageUnavailable(language);
                return;
            }

            if (SupportsPerLanguageLoad && !EnsureColumnLoaded(languageIndex, true)) return;

            _isSwitching = true;
            try
            {
                _currentLanguage = Store.LanguageAt(languageIndex);
                _currentLanguageIndex = languageIndex;
                _formatCulture = ResolveFormatCulture(_currentLanguage);

                ReinjectLocalizers();
                RaiseLanguageChanged(_currentLanguage);

                LastAcceptedLanguage = _currentLanguage;
                LogUtility.Info($"Change the language: {_currentLanguage}{(logSource ? $"(by {_preferredSource})" : "")}");
            }
            finally
            {
                _isSwitching = false;
            }
        }

        /// <summary>
        /// 幂等装载一种语言的列。
        /// </summary>
        /// <param name="index">语言头内列下标。</param>
        /// <param name="required"><c>true</c> 表示这次装载是前置条件（失败拒绝切换）；
        /// <c>false</c> 表示补齐（失败跳过，下次再试）。</param>
        private bool EnsureColumnLoaded(int index, bool required)
        {
            if (Store.IsColumnLoaded(index)) return true;

            var language = Store.LanguageAt(index);
            Dictionary<string, string> column = null;
            Exception error = null;
            try
            {
                column = LoadLanguageColumn(language);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            if (column == null)
            {
                // 加载失败不标记——下次访问自然重试；错误日志只报一次（与整批同源）
                if (!_hasLoggedLoadError)
                {
                    _hasLoggedLoadError = true;
                    if (error != null)
                    {
                        LogUtility.Error("Failed to load localized column for {0}: {1}", language, error);
                    }
                    else
                    {
                        LogUtility.Error("Failed to load localized column for {0} (source returned no data).", language);
                    }
                }

                return !required;
            }

            _hasLoggedLoadError = false;
            Store.ApplyColumn(index, column);
            return true;
        }

        /// <summary>
        /// 重注入全部本地化器，然后抛出语言变更事件。
        /// </summary>
        /// <remarks>
        /// 先重注入再抛事件：订阅者在 onLanguageChanged 回调里取文本必须已拿到新语言。 <br />
        /// 以 <see cref="ArrayPool{T}"/> 租用快照遍历并逐项异常隔离，单个本地化器失败不影响其余，也不受注入期间集合变更影响。
        /// </remarks>
        private void ReinjectLocalizers()
        {
            var count = _localizers.Count;
            if (count == 0) return;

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
                        localizer.Localize();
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

        private void LogNoLanguageOnce()
        {
            if (_hasLoggedNoLanguage) return;

            _hasLoggedNoLanguage = true;
            LogUtility.Error("No language available!");
        }

        private void RaiseLanguageChanged(Language language)
        {
            onLanguageChanged?.Invoke(language);

            var count = _subscriptions.Count;
            if (count == 0) return;

            // 与本地化器同等待遇：池化快照遍历 + 单个订阅者抛异常不牵连同一次派发的其余订阅者
            var snapshot = ArrayPool<LanguageChangeSubscription>.Shared.Rent(count);
            try
            {
                _subscriptions.CopyTo(snapshot);
                for (var i = 0; i < count; i++)
                {
                    var callback = snapshot[i]?.Callback;
                    if (callback == null) continue;

                    try
                    {
                        callback(language);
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
                ArrayPool<LanguageChangeSubscription>.Shared.Return(snapshot);
            }
        }

        /// <summary>
        /// 更改当前语言。
        /// </summary>
        /// <param name="language">要切换的语言Name或Code。</param>
        /// <remarks>不区分大小写。例如简体中文 => "ChineseSimplified" "zh-Hans" "chineseSimplified"均可。
        /// 只做身份解析（无法识别的输入回落默认语言）；语言是否随包发行由批内可用性校验判定并告警，。 <br />
        /// 不再依赖任何全局注册表，未加载时也不会被静默回落默认语言。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ChangeLanguage(string language) => ChangeLanguage(LocalizationService.ToLanguage(language, false));

        /// <summary>
        /// 更改当前语言。
        /// </summary>
        /// <param name="index">要切换已加载的语言索引。</param>
        public void ChangeLanguage(int index)
        {
            EnsureLocalizedStringsLoaded();
            var count = Store.LanguageCount;
            if (index < 0 || index >= count)
            {
                LogUtility.Error("Language index {0} out of range [0, {1}).", index, count);
                return;
            }

            ChangeLanguage(Store.LanguageAt(index));
        }

        /// <summary>
        /// 激活上一个语言。
        /// </summary>
        /// <returns>激活的语言名称。</returns>
        public string ActivatePreviousLanguage()
        {
            EnsureLocalizedStringsLoaded();
            var count = Store.LanguageCount;
            if (count == 0)
            {
                LogNoLanguageOnce();
                return null;
            }

            var prevIndex = (int)Mathf.Repeat(CurrentLanguageIndex - 1, count);
            ChangeLanguage(Store.LanguageAt(prevIndex));
            return Store.LanguageAt(prevIndex).Name;
        }

        /// <summary>
        /// 激活下一个语言。
        /// </summary>
        /// <returns>激活的语言名称。</returns>
        public string ActivateNextLanguage()
        {
            EnsureLocalizedStringsLoaded();
            var count = Store.LanguageCount;
            if (count == 0)
            {
                LogNoLanguageOnce();
                return null;
            }

            var nextIndex = (int)Mathf.Repeat(CurrentLanguageIndex + 1, count);
            ChangeLanguage(Store.LanguageAt(nextIndex));
            return Store.LanguageAt(nextIndex).Name;
        }

        private void WarnLanguageUnavailable(Language language)
        {
            _warnedUnavailableLanguages ??= new HashSet<Language>();
            if (!_warnedUnavailableLanguages.Add(language)) return;

            LogUtility.Warning("Language {0} is not available.", language);
        }

        /// <summary>当前语言的格式化文化（数字/日期等随游戏语言而非设备系统文化）。</summary>
        /// <remarks>SerializeReference 还原的处理器不保证跑过构造器，读取侧做不变文化兜底。</remarks>
        internal CultureInfo FormatCulture => _formatCulture ?? CultureInfo.InvariantCulture;

        /// <summary>
        /// 按语言 Code 解析格式化文化；未知/自定义语言 Code 回落 <see cref="CultureInfo.InvariantCulture"/>。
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

        #region 订阅与本地化器 [SUBSCRIPTIONS & LOCALIZERS]

        /// <summary>
        /// 以句柄订阅语言变更，<c>Dispose</c> 即摘除订阅。
        /// </summary>
        /// <remarks>
        /// 与 <see cref="onLanguageChanged"/> 在同一次派发里触发、时序契约一致（重注入之后）。 <br />
        /// 关服时框架统一作废全部句柄订阅。
        /// </remarks>
        public IDisposable SubscribeLanguageChanged(Action<Language> callback)
        {
            if (callback == null) return LanguageChangeSubscription.Completed;

            var subscription = new LanguageChangeSubscription(this, callback);
            _subscriptions.Add(subscription);
            return subscription;
        }

        internal void Unsubscribe(LanguageChangeSubscription subscription)
        {
            var index = _subscriptions.IndexOf(subscription);
            if (index >= 0) _subscriptions.RemoveAt(index);
        }

        /// <summary>
        /// 添加本地化器（幂等去重：重复注册同一实例不得产生第二次重注入）。
        /// </summary>
        public void AddLocalizer(LocalizerBase localizer)
        {
            if (localizer == null) return;

            _localizerSet ??= new HashSet<LocalizerBase>();
            if (!_localizerSet.Add(localizer)) return;

            _localizers.Add(localizer);
        }

        /// <summary>
        /// 移除本地化器。
        /// </summary>
        public void RemoveLocalizer(LocalizerBase localizer)
        {
            if (localizer == null) return;

            _localizerSet?.Remove(localizer);
            _localizers.Remove(localizer);
        }

        #endregion

        #region 文本查询 [TEXT QUERIES]

        /// <summary>
        /// 检查当前数据库是否有指定的文本 ID。
        /// </summary>
        /// <remarks>只断言词条存在，不代表当前语言已有译文（该格留空时命中覆盖层或直接返回 ID）。</remarks>
        public bool Has(string id)
        {
            EnsureLocalizedStringsLoaded();
            return Store.HasKey(id);
        }

        /// <summary>
        /// 单趟按 ID 取当前语言译文：命中与否用返回值区分，不把缺译伪装成译文原文。
        /// </summary>
        /// <remarks>与 <see cref="GetTextFromId(string,object[])"/> 同一条解析路径（覆盖层 → 当前语言，
        /// 缺译按既有口径追踪一次），但只查一趟字典——本地化器注入前的「有则注、无则报」判断。 <br />
        /// 不该比取值本身多花一倍查询；需要原文回显的调用方仍用 <c>GetTextFromId</c> 族。</remarks>
        /// <param name="id">文本 ID。</param>
        /// <param name="text">命中的译文；词条缺失或当前语言留空时为 <c>null</c>。</param>
        /// <returns>取到译文时为 <c>true</c>；缺译或数据未就绪时为 <c>false</c>。</returns>
        public bool TryGetTextFromId(string id, out string text)
        {
            EnsureLocalizedStringsLoaded();

            text = ResolveRaw(id, _currentLanguage);
            return text != null;
        }

        /// <summary>
        /// 根据文本 ID 获取当前语言的本地化字符串（无格式化参数：零分配，不经 params 数组）。
        /// </summary>
        /// <remarks>零参调用固定绑定本重载，规避调用点为 <see cref="GetTextFromId(string,object[])"/> 构造参数数组的隐患；语义与其零参分支一致。</remarks>
        /// <param name="id">文本 ID。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public string GetTextFromId(string id)
        {
            return GetTextFromId(id, Array.Empty<object>());
        }

        /// <summary>
        /// 根据文本 ID 获取当前语言的本地化字符串。
        /// </summary>
        /// <remarks>格式化文化跟随当前游戏语言（<see cref="FormatCulture"/>），不随设备系统文化漂移——
        /// 德语设备跑英语包时数字仍显示为「1.5」而非「1,5」。</remarks>
        /// <param name="id">文本 ID。</param>
        /// <param name="p">Format。</param>
        public string GetTextFromId(string id, params object[] p)
        {
            EnsureLocalizedStringsLoaded();

            var text = ResolveRaw(id, _currentLanguage);
            if (text == null) return id;
            if (p is not { Length: > 0 }) return text;

            try
            {
                return string.Format(FormatCulture, text, p);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, p.Length);
                return text;
            }
        }

        /// <summary>
        /// 根据文本 ID 获取带一个格式化参数的本地化字符串。
        /// </summary>
        /// <remarks>走 <see cref="StringUtility.Format{T1}(string,T1)"/>：装了 ZString 时不装箱、不建参数数组；
        /// 未装 ZString 时退化到 <c>StringBuilder.AppendFormat</c>，那条路径仍会装箱。 <br />
        /// 文化边界：ZString 快路径下基元数字按不变规则格式化（不随文化漂移），自定义 <see cref="IFormattable"/> 实参按其默认文化； <br />
        /// 需要严格跟随游戏语言文化（日期/货币/小数分隔符）时改用 <see cref="GetTextFromId(string,object[])"/>。 <br />
        /// 参数超过 4 个的文案请改用 <see cref="GetTextFromId(string,object[])"/>，并考虑把它拆成两条 ID。</remarks>
        public string GetTextFromId<T1>(string id, T1 arg1)
        {
            EnsureLocalizedStringsLoaded();

            var text = ResolveRaw(id, _currentLanguage);
            if (text == null) return id;

            try
            {
                return StringUtility.Format(text, arg1);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, 1);
                return text;
            }
        }

        /// <summary>
        /// 根据文本 ID 获取带两个格式化参数的本地化字符串（装箱边界说明见 <see cref="GetTextFromId{T1}(string,T1)"/>）。
        /// </summary>
        public string GetTextFromId<T1, T2>(string id, T1 arg1, T2 arg2)
        {
            EnsureLocalizedStringsLoaded();

            var text = ResolveRaw(id, _currentLanguage);
            if (text == null) return id;

            try
            {
                return StringUtility.Format(text, arg1, arg2);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, 2);
                return text;
            }
        }

        /// <summary>
        /// 根据文本 ID 获取带三个格式化参数的本地化字符串（装箱边界说明见 <see cref="GetTextFromId{T1}(string,T1)"/>）。
        /// </summary>
        public string GetTextFromId<T1, T2, T3>(string id, T1 arg1, T2 arg2, T3 arg3)
        {
            EnsureLocalizedStringsLoaded();

            var text = ResolveRaw(id, _currentLanguage);
            if (text == null) return id;

            try
            {
                return StringUtility.Format(text, arg1, arg2, arg3);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, 3);
                return text;
            }
        }

        /// <summary>
        /// 根据文本 ID 获取带四个格式化参数的本地化字符串（装箱边界说明见 <see cref="GetTextFromId{T1}(string,T1)"/>）。
        /// </summary>
        public string GetTextFromId<T1, T2, T3, T4>(string id, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
        {
            EnsureLocalizedStringsLoaded();

            var text = ResolveRaw(id, _currentLanguage);
            if (text == null) return id;

            try
            {
                return StringUtility.Format(text, arg1, arg2, arg3, arg4);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, 4);
                return text;
            }
        }

        /// <summary>
        /// 根据文本 ID 和指定语言获取本地化字符串。
        /// </summary>
        /// <remarks>格式化文化跟随<em>被查询的语言</em>（而非当前语言），与译文语义一致。</remarks>
        /// <param name="id">文本 ID。</param>
        /// <param name="language">要获取的语言；<c>null</c> 表示当前语言。</param>
        /// <param name="p">Format。</param>
        public string GetTextFromIdLanguage(string id, Language language, params object[] p)
        {
            EnsureLocalizedStringsLoaded();

            var effectiveLanguage = language ?? _currentLanguage;
            var text = ResolveRaw(id, effectiveLanguage);
            if (text == null) return id;
            if (p is not { Length: > 0 }) return text;

            var culture = effectiveLanguage == _currentLanguage ? FormatCulture : ResolveFormatCulture(effectiveLanguage);
            try
            {
                return string.Format(culture, text, p);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, p.Length);
                return text;
            }
        }

        /// <summary>
        /// 根据文本 ID 和指定语言获取本地化字符串（无格式化参数：零分配，不经 params 数组）。
        /// </summary>
        /// <remarks>零参调用固定绑定本重载，规避调用点为 <see cref="GetTextFromIdLanguage(string,Language,object[])"/> 构造参数数组的隐患； <br />
        /// 语义与其零参分支一致。</remarks>
        /// <param name="id">文本 ID。</param>
        /// <param name="language">要获取的语言；<c>null</c> 表示当前语言。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public string GetTextFromIdLanguage(string id, Language language)
        {
            return GetTextFromIdLanguage(id, language, Array.Empty<object>());
        }

        /// <summary>
        /// 取复数词条：按当前语言的 CLDR 规则选中 <c>id#类别</c>，全链缺失时按缺译处理并返回 ID 原文。
        /// </summary>
        /// <remarks>
        /// 回落顺序 <c>id#类别 → id#other → id</c> 裸 key；缺译时追踪并只告警一次。 <br />
        /// 占位符：<c>{0}</c> = 数量，<c>{1..}</c> = 调用方参数；格式化文化跟随当前语言。
        /// </remarks>
        /// <param name="id">复数词条基础 ID。</param>
        /// <param name="count">数量（决定 CLDR 类别，同时作为 <c>{0}</c>）。</param>
        /// <param name="p">附加格式化参数（对应 <c>{1}</c> 起的占位符）。</param>
        public string GetPluralTextFromId(string id, long count, params object[] p)
        {
            var text = ResolvePluralText(id, count);
            if (text == null) return id;

            if (p is not { Length: > 0 })
            {
                try
                {
                    return StringUtility.Format(text, count);
                }
                catch (FormatException)
                {
                    return text;
                }
            }

            // {0} = 数量，调用方参数整体后移一位（params 签名本身即装箱边界，见泛型重载）
            var args = new object[p.Length + 1];
            args[0] = count;
            Array.Copy(p, 0, args, 1, p.Length);

            try
            {
                return string.Format(FormatCulture, text, args);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, args.Length);
                return text;
            }
        }

        /// <summary>取复数文本（单参强类型重载，走 ZString 零装箱快路径）。</summary>
        /// <remarks>装箱与文化边界见 <see cref="GetTextFromId{T1}(string,T1)"/>。</remarks>
        public string GetPluralTextFromId<T1>(string id, long count, T1 arg1)
        {
            var text = ResolvePluralText(id, count);
            if (text == null) return id;

            try
            {
                return StringUtility.Format(text, count, arg1);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, 2);
                return text;
            }
        }

        /// <summary>取复数文本（双参强类型重载，走 ZString 零装箱快路径）。</summary>
        public string GetPluralTextFromId<T1, T2>(string id, long count, T1 arg1, T2 arg2)
        {
            var text = ResolvePluralText(id, count);
            if (text == null) return id;

            try
            {
                return StringUtility.Format(text, count, arg1, arg2);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, 3);
                return text;
            }
        }

        /// <summary>取复数文本（三参强类型重载，走 ZString 零装箱快路径）。</summary>
        public string GetPluralTextFromId<T1, T2, T3>(string id, long count, T1 arg1, T2 arg2, T3 arg3)
        {
            var text = ResolvePluralText(id, count);
            if (text == null) return id;

            try
            {
                return StringUtility.Format(text, count, arg1, arg2, arg3);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, 4);
                return text;
            }
        }

        /// <summary>取复数文本（四参强类型重载，走 ZString 零装箱快路径）。</summary>
        public string GetPluralTextFromId<T1, T2, T3, T4>(string id, long count, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
        {
            var text = ResolvePluralText(id, count);
            if (text == null) return id;

            try
            {
                return StringUtility.Format(text, count, arg1, arg2, arg3, arg4);
            }
            catch (FormatException)
            {
                LogFormatError(id, text, 5);
                return text;
            }
        }

        /// <summary>
        /// 复数词条解析：按 CLDR 类别回落取文，全链落空按基础 key 计一次缺译。
        /// </summary>
        private string ResolvePluralText(string id, long count)
        {
            EnsureLocalizedStringsLoaded();

            if (string.IsNullOrEmpty(id)) return null;

            var category = LocalizationPluralRules.ResolveCategory(_currentLanguage?.Code, count);
            // 复数回落链的分支候选不算缺译——只有全链（类别→other→裸 key）都落空才计一次
            var text = ResolveRawUntracked(StringUtility.Concat(id, "#", category), _currentLanguage)
                       ?? (category == "other" ? null : ResolveRawUntracked(StringUtility.Concat(id, "#", "other"), _currentLanguage))
                       ?? ResolveRawUntracked(id, _currentLanguage);

            if (text == null && _dataLoaded) TrackMissingKey(id, _currentLanguage);
            return text;
        }

        /// <summary>
        /// 按「覆盖层 → 指定语言」取原始译文，两处都给不出时返回 <c>null</c>。调用方须已确保数据加载完成。
        /// </summary>
        private string ResolveRaw(string id, Language language)
        {
            // ID 为空、或词条根本不存在时无从取值，一律由调用方露出 ID
            if (string.IsNullOrEmpty(id)) return null;

            var text = ResolveRawUntracked(id, language);
            // 数据未加载时整库为空，「查不到」不等于「缺译」，不记录
            if (text == null && _dataLoaded) TrackMissingKey(id, language);
            return text;
        }

        /// <summary>
        /// 只读解析一条译文：不计缺译、不告警。
        /// </summary>
        /// <remarks>Inspector 预览在重绘路径上，每次重绘都查一遍同一条 key；
        /// 走 <see cref="GetTextFromId(string,object[])"/> 会把编辑器自身的重复查询算进 QA 的缺译计数与事件数。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal string PeekText(string id, Language language) => ResolveRawUntracked(id, language);

        /// <summary>
        /// 与 <see cref="ResolveRaw"/> 同一条解析路径，但不计缺译——复数回落链的分支候选不命中不算缺译。
        /// </summary>
        private string ResolveRawUntracked(string id, Language language)
        {
            // 当前语言的列下标已在切换时缓存——查询热路径不再每次线性扫语言表
            var index = language == _currentLanguage ? _currentLanguageIndex : Store.IndexOf(language);
            return Store.Resolve(id, language, index);
        }

        /// <summary>
        /// 记录一次缺译：去重进集合、逐 key 告警一次；超容量后仅保留计数。
        /// </summary>
        private void TrackMissingKey(string id, Language language)
        {
            _missingKeyEvents++;
            _missingKeys ??= new HashSet<string>();

            if (!_missingKeys.Contains(id) && _missingKeys.Count >= MAX_TRACKED_MISSING_KEYS)
            {
                if (!_hasLoggedMissingCap)
                {
                    _hasLoggedMissingCap = true;
                    LogUtility.Warning("Missing localization keys exceeded {0}; further misses are counted but no longer tracked individually.", MAX_TRACKED_MISSING_KEYS);
                }

                return;
            }

            if (_missingKeys.Add(id))
            {
                LogUtility.Warning("Localized text '{0}' is missing for language '{1}'; the key itself is displayed.",
                    id, language != null ? language.Code : "<unresolved>");
            }
        }

        private void LogFormatError(string id, string text, int argCount)
        {
            // 一条文案写坏占位符不该把整块界面的查询抛出去，日志同样只打一次
            if (_hasLoggedFormatError) return;

            _hasLoggedFormatError = true;
            LogUtility.Error("Localized text '{0}' has invalid placeholders for {1} argument(s): \"{2}\"", id, argCount, text);
        }

        /// <summary>
        /// 获取包含指定 ID 的所有语言的字符串字典（键为语言 Name；同名语言重复时后者覆盖前者，不再抛异常）。
        /// </summary>
        /// <remarks>按语言列模式下会先按需装载全部语言列——这是「全语言」语义的必要代价，热路径请勿使用。</remarks>
        public Dictionary<string, string> GetDictionaryFromId(string id)
        {
            EnsureLocalizedStringsLoaded();

            if (SupportsPerLanguageLoad)
            {
                for (var i = 0; i < Store.LanguageCount; i++)
                {
                    EnsureColumnLoaded(i, required: false);
                }
            }

            var dict = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(id) || !Store.HasKey(id)) return dict;

            for (var i = 0; i < Store.LanguageCount; i++)
            {
                var language = Store.LanguageAt(i);
                var text = ResolveRaw(id, language) ?? id;
                dict[language.Name] = text;
            }

            return dict;
        }

        /// <summary>
        /// 获取所有多语言索引。
        /// </summary>
        public List<string> GetAllIds()
        {
            EnsureLocalizedStringsLoaded();
            return Store.GetAllKeys();
        }

        #endregion

        #region 运行时覆盖 [RUNTIME OVERLAY]

        /// <summary>
        /// 覆盖指定语言下的一批词条（运营热改文案、QA 强改、远程补丁走同一条路）。
        /// </summary>
        /// <remarks>
        /// 叠加语义：未覆盖的词条仍取批内译文，值为空或仅空白等同于不覆盖；同名来源即同一层，按 key 合并。 <br />
        /// 覆盖层不随换批清空，也不跨关服存活。
        /// </remarks>
        /// <param name="sourceId">来源标识（诊断用，如 remote-ops / qa-force）。</param>
        /// <param name="language">被覆盖的语言；不在当前批内时忽略。</param>
        /// <param name="entries">key → 新译文。</param>
        /// <returns>该来源层累计的覆盖条数；参数不合法或语言未收录时为 -1。</returns>
        public int SetStringOverlay(string sourceId, Language language, IEnumerable<KeyValuePair<string, string>> entries)
        {
            EnsureLocalizedStringsLoaded();

            if (string.IsNullOrEmpty(sourceId) || entries == null || Store.IndexOf(language) == -1) return -1;

            return Store.SetOverlay(sourceId, language, entries);
        }

        /// <summary>
        /// 撤掉某个来源的全部覆盖；返回是否确实存在该层。
        /// </summary>
        public bool ClearStringOverlay(string sourceId) => !string.IsNullOrEmpty(sourceId) && Store.ClearOverlay(sourceId);

        /// <summary>
        /// 撤掉全部覆盖层。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ClearAllStringOverlays() => Store.ClearAllOverlays();

        /// <summary>已登记的覆盖层数量。</summary>
        public int StringOverlayLayerCount
        {
            get
            {
                EnsureLocalizedStringsLoaded();
                return Store.OverlayLayerCount;
            }
        }

        #endregion
    }

    /// <summary>
    /// <see cref="LocalizationBackend.SubscribeLanguageChanged"/> 的订阅句柄。
    /// </summary>
    /// <remarks><c>Dispose</c> 幂等；处理器关服时由框架统一作废，此后 <c>Dispose</c> 为空操作。</remarks>
    public sealed class LanguageChangeSubscription : IDisposable
    {
        internal static readonly LanguageChangeSubscription Completed = new LanguageChangeSubscription();

        private LocalizationBackend _handler;
        private Action<Language> _callback;

        internal Action<Language> Callback => _callback;

        private LanguageChangeSubscription()
        {
        }

        internal LanguageChangeSubscription(LocalizationBackend handler, Action<Language> callback)
        {
            _handler = handler;
            _callback = callback;
        }

        /// <summary>是否仍在订阅表中（未 Dispose 且处理器未关服）。</summary>
        public bool IsSubscribed => _handler != null;

        internal void Invalidate()
        {
            _handler = null;
            _callback = null;
        }

        public void Dispose()
        {
            var handler = _handler;
            if (handler == null) return;

            Invalidate();
            handler.Unsubscribe(this);
        }
    }
}
