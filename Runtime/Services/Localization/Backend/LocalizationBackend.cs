using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Debugger;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化后端家族基座：把三个数据源取数口接到内置引擎，对外即 <see cref="ILocalizationService"/>。
    /// </summary>
    /// <remarks>
    /// 引擎（<see cref="LocalizationEngine"/>）持有语言头、词条列、当前语言与本地化器登记，随会话惰性创建。 <br />
    /// 派生类只决定「数据从哪来」：覆写 <see cref="LoadLanguageCodes"/> 与 <see cref="LoadLanguageColumn"/>， <br />
    /// 取数本身是异步的资源再覆写 <see cref="LoadLanguageColumnAsync"/>。 <br />
    /// 返回 <c>null</c>（或空语言自报）表示数据未就绪：引擎按节流重试，并只报一次。
    /// </remarks>
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos.Localization", "Moirai.Atropos", "LocalizationServiceHandler")]
    public abstract class LocalizationBackend : ServiceBase, ILocalizationService, IAsyncShutdownService, ILocalizationSource, ILocalizationEngineAccess, IServiceDebuggerPanels
    {
        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        // 引擎不进序列化数据：本类被 Settings 以 SerializeReference 还原，构造器不保证执行，状态不得寄生在序列化对象里
        [NonSerialized] private LocalizationEngine _engine;

        /// <summary>内置引擎；惰性创建。派生类与门面经 <see cref="ILocalizationEngineAccess"/> 取用。</summary>
        internal LocalizationEngine Engine => _engine ??= new LocalizationEngine(this);

        LocalizationEngine ILocalizationEngineAccess.Engine => Engine;

        /// <summary>当语言改变时调用。</summary>
        /// <remarks>在全部本地化器重注入<em>之后</em>触发，回调内查询文本即已是新语言。</remarks>
        public event Action<Language> onLanguageChanged;

        #region 生命周期 [LIFECYCLE]

        /// <summary>
        /// 初始化：引擎广播接到本实例的事件上，并经门面完成语言事件订阅、挂起本地化器回灌与调试面板注册。
        /// </summary>
        /// <remarks>容器外直驱（测试沙盒）只走后端自身初始化。</remarks>
        protected override void OnInit()
        {
            // 同一实例可能被重复驱动初始化（引导重置、复活）：先摘再挂，广播只中继一次
            Engine.Reset();
            Engine.LanguageChanged -= RaiseLanguageChanged;
            Engine.LanguageChanged += RaiseLanguageChanged;
            if (Context != null)
            {
                LocalizationService.Internal_NotifyHandlerInitialized(this);
            }
        }

        /// <summary>
        /// 关闭：失效槽位（仅真实容器拆除）、经门面收尾编排，并复位引擎。
        /// </summary>
        protected override void OnShutdown()
        {
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                LocalizationService.InvalidateBackend(this);
            }

            // 编排收尾以「装配过」为闸（就绪判据在关停体内恒假）：世界销毁兜底会对未 OnInit 的服务也驱动 OnShutdown
            if (WasInitialized && Context != null)
            {
                LocalizationService.Internal_NotifyHandlerShuttingDown(this);
            }

            if (_engine == null) return;

            _engine.LanguageChanged -= RaiseLanguageChanged;
            _engine.Reset();
        }

        #region 调试面板 [DEBUGGER PANELS]

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.RegisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.RegisterDebuggerWindow("Profiler/Localization", new LocalizationInformationWindow());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.UnregisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.UnregisterDebuggerWindow("Profiler/Localization");
        }

        #endregion

        /// <summary>
        /// 异步关闭：预算内等待在途装载收尾，再放行同步兜底。
        /// </summary>
        /// <remarks>
        /// 在途装载经 <c>Preserve</c> 共享（可重复等待）；未在途时立即完成。 <br />
        /// 预算令牌取消时停止等待：在途装载本身由世代校验与复位收尾，这里只放弃监视。
        /// </remarks>
        public async UniTask OnShutdownAsync(CancellationToken cancellationToken)
        {
            if (_engine == null) return;

            await _engine.WaitLoadingAsync(cancellationToken);
        }

        /// <summary>
        /// 把引擎广播中继到本实例的语言变更事件，逐订阅者隔离。
        /// </summary>
        /// <remarks>直接挂在本事件上的订阅者与门面中继排在同一张订阅表上：一个抛出不得让后面的错过这次变更。</remarks>
        private void RaiseLanguageChanged(Language language)
        {
            var handlers = onLanguageChanged;
            if (handlers == null) return;

            var invocationList = handlers.GetInvocationList();
            for (var i = 0; i < invocationList.Length; i++)
            {
                try
                {
                    ((Action<Language>)invocationList[i]).Invoke(language);
                }
                catch (Exception ex)
                {
                    LogUtility.Error(ex);
                }
            }
        }

        #endregion

        #region 数据源扩展点 [DATA SOURCE]

        /// <summary>
        /// 数据源的语言自报：本数据源提供哪几门语言。
        /// </summary>
        /// <returns>语言码序列，顺序即语言头的列序；数据未就绪时返回空序列。</returns>
        protected abstract IReadOnlyList<string> LoadLanguageCodes();

        /// <summary>
        /// 按语言取一列词条。
        /// </summary>
        /// <param name="languageCode">语言自报里出现过的语言码。</param>
        /// <returns>key → 译文；数据未就绪时返回 <c>null</c>。</returns>
        protected abstract Dictionary<string, string> LoadLanguageColumn(string languageCode);

        /// <summary>
        /// 按语言异步取一列词条；默认让出一帧后走同步口，取数本身是异步的资源覆写本方法。
        /// </summary>
        /// <param name="languageCode">语言自报里出现过的语言码。</param>
        /// <returns>key → 译文；数据未就绪时返回 <c>null</c>。</returns>
        protected virtual async UniTask<Dictionary<string, string>> LoadLanguageColumnAsync(string languageCode)
        {
            await UniTask.Yield();
            return LoadLanguageColumn(languageCode);
        }

        /// <inheritdoc cref="LoadLanguageCodes"/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        IReadOnlyList<string> ILocalizationSource.LoadLanguageCodes() => LoadLanguageCodes();

        /// <inheritdoc cref="LoadLanguageColumn"/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        Dictionary<string, string> ILocalizationSource.LoadLanguageColumn(string languageCode) => LoadLanguageColumn(languageCode);

        /// <inheritdoc cref="LoadLanguageColumnAsync"/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        UniTask<Dictionary<string, string>> ILocalizationSource.LoadLanguageColumnAsync(string languageCode) => LoadLanguageColumnAsync(languageCode);

        #endregion

        #region 契约转发 [CONTRACT FORWARDING]

        /// <inheritdoc />
        public Language CurrentLanguage => Engine.CurrentLanguage;

        /// <inheritdoc />
        public int CurrentLanguageIndex => Engine.CurrentLanguageIndex;

        /// <inheritdoc />
        public IReadOnlyList<Language> LoadedLanguages => Engine.LoadedLanguages;

        /// <inheritdoc />
        public bool IsDataLoaded => Engine.IsDataLoaded;

        /// <inheritdoc />
        public bool IsCurrentLanguageRightToLeft => Engine.IsCurrentLanguageRightToLeft;

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ChangeLanguage(Language language, bool logSource = false)
        {
            Engine.ChangeLanguage(language, logSource);
            LocalizationService.PersistAcceptedLanguage();
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ChangeLanguage(string language)
        {
            Engine.ChangeLanguage(language);
            LocalizationService.PersistAcceptedLanguage();
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ChangeLanguage(int index)
        {
            Engine.ChangeLanguage(index);
            LocalizationService.PersistAcceptedLanguage();
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ReloadTexts() => Engine.ReloadTexts();

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public UniTask LoadAsync() => Engine.LoadAsync();

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Has(string id) => Engine.Has(id);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetTextFromId(string id, out string text) => Engine.TryGetTextFromId(id, out text);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public string GetTextFromId(string id) => Engine.GetTextFromId(id);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public string GetTextFromId(string id, params object[] args) => Engine.GetTextFromId(id, args);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddLocalizer(LocalizerBase localizer) => Engine.RegisterLocalizer(localizer);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void RemoveLocalizer(LocalizerBase localizer) => Engine.UnregisterLocalizer(localizer);

        #endregion

        #region 诊断读数 [DIAGNOSTICS]

        /// <summary>已装载列中最大的词条数（查询会触发懒装载）。</summary>
        public int EntryCount => Engine.EntryCount;

        /// <summary>语言头内的语言数（查询会触发懒装载）。</summary>
        public int LanguageCount => Engine.LanguageCount;

        /// <summary>常驻译文总字符数（UTF-16 每字符 2 字节，不含字符串对象头；查询会触发懒装载）。</summary>
        public long ResidentChars => Engine.ResidentChars;

        #endregion
    }
}
