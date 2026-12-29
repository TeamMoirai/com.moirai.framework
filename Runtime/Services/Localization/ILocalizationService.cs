using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化服务契约：当前语言、语言切换、词条查询与本地化器登记。
    /// </summary>
    /// <remarks>
    /// 默认实现为 <see cref="ConfigTableLocalizationBackend"/>，可在 <see cref="LocalizationServiceSettings"/> 中替换。 <br />
    /// 实现须继承 <see cref="LocalizationBackend"/>（家族基座）：装载管线、语言状态机与重注入在基座的引擎里， <br />
    /// 数据源只覆写三个取数口。门面只面向本契约；预览与诊断读数经 <c>ILocalizationEngineAccess</c> 能力协商，不进契约。
    /// </remarks>
    public interface ILocalizationService
    {
        /// <summary>当前使用的语言；语言尚未解析时按检测链给的语言身份解析。</summary>
        Language CurrentLanguage { get; }

        /// <summary>兜底语言：认不出的语言设置、未随数据源发行的语言都落到它。</summary>
        Language DefaultLanguage => Language.English;

        /// <summary>当前语言在语言头内的列下标；数据未就绪或语言未落实时为 -1。</summary>
        int CurrentLanguageIndex { get; }

        /// <summary>语言头内收录的语言，列序即语言列下标顺序；未就绪时为空。</summary>
        IReadOnlyList<Language> LoadedLanguages { get; }

        /// <summary>数据是否可用（当前语言的列已落实；只读快照，不触发懒装载）。</summary>
        /// <remarks>语言头就位但列取不到、或异步装载在途时都为 <c>false</c>：那两种状态下「查不到」不等于缺译。</remarks>
        bool IsDataLoaded { get; }

        /// <summary>当前语言是否从右向左书写（未就绪为 <c>false</c>）。</summary>
        bool IsCurrentLanguageRightToLeft { get; }

        /// <summary>当语言改变时调用；在全部本地化器重注入<em>之后</em>触发，回调内查询文本即已是新语言。</summary>
        event Action<Language> onLanguageChanged;

        /// <summary>
        /// 切换到指定语言。
        /// </summary>
        /// <param name="language">目标语言，例如 <see cref="Language.ChineseSimplified"/>。</param>
        /// <param name="logSource">是否在日志里标注检测链来路。</param>
        void ChangeLanguage(Language language, bool logSource = false);

        /// <summary>
        /// 切换到指定语言（按 Name 或 Code；认不出时落默认语言）。
        /// </summary>
        /// <param name="language">要切换的语言 Name 或 Code。</param>
        void ChangeLanguage(string language);

        /// <summary>
        /// 切换到语言头内指定下标的语言。
        /// </summary>
        /// <param name="index">语言列下标。</param>
        void ChangeLanguage(int index);

        /// <summary>
        /// 强制重载词条（配置表热更、远程词库下发后调用；重载失败保留上一份可用快照）。
        /// </summary>
        void ReloadTexts();

        /// <summary>
        /// 异步装载语言头与首启语言的列（在途去重；已就绪时立即完成）。
        /// </summary>
        UniTask LoadAsync();

        /// <summary>
        /// 词条是否存在于任一已装载的语言列（留空的词条也算存在；未就绪时为 <c>false</c>）。
        /// </summary>
        /// <param name="id">词条 ID。</param>
        bool Has(string id);

        /// <summary>
        /// 单趟按 ID 取当前语言译文，缺译按口径追踪一次，不返回 ID 原文。
        /// </summary>
        /// <param name="id">词条 ID。</param>
        /// <param name="text">命中的译文；缺失、留空或数据未就绪时为 <c>null</c>。</param>
        /// <returns>取到译文时为 <c>true</c>；缺译或数据未就绪时为 <c>false</c>。</returns>
        bool TryGetTextFromId(string id, out string text);

        /// <summary>
        /// 按 ID 取当前语言译文（无格式化参数路径：不经 params 数组，零分配）。
        /// </summary>
        /// <param name="id">词条 ID。</param>
        /// <returns>译文；缺译或数据未就绪时返回 ID 原文——保证 UI 可见键名而非空白。</returns>
        string GetTextFromId(string id);

        /// <summary>
        /// 按 ID 取当前语言译文并按游戏语言文化格式化；缺译返回 ID 原文，占位符非法时返回未格式化译文。
        /// </summary>
        /// <param name="id">词条 ID。</param>
        /// <param name="args">格式化实参。</param>
        string GetTextFromId(string id, params object[] args);

        /// <summary>
        /// 登记本地化器（去重），语言落实与切换时随批次重注入。
        /// </summary>
        /// <param name="localizer">本地化器。</param>
        void AddLocalizer(LocalizerBase localizer);

        /// <summary>
        /// 摘除本地化器。
        /// </summary>
        /// <param name="localizer">本地化器。</param>
        void RemoveLocalizer(LocalizerBase localizer);
    }
}
