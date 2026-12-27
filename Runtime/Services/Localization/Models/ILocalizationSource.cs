using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化数据源接缝：后端把数据源扩展点经本接口交给引擎，引擎只认这一个取数口。
    /// </summary>
    /// <remarks>
    /// 词条按语言列取，一列即一门语言的全部词条。 <br />
    /// 语言头随数据源自报，顺序即语言列序。 <br />
    /// 取数返回 <c>null</c> 表示数据未就绪，引擎保持可重试。
    /// </remarks>
    internal interface ILocalizationSource
    {
        /// <summary>
        /// 取数据源自报的语言码。
        /// </summary>
        /// <returns>语言码序列，顺序即语言列序；没有语言可报时为空。</returns>
        IReadOnlyList<string> LoadLanguageCodes();

        /// <summary>
        /// 同步取一门语言的词条列。
        /// </summary>
        /// <param name="languageCode">自报过的语言码。</param>
        /// <returns>key → 译文；数据未就绪时为 <c>null</c>。</returns>
        Dictionary<string, string> LoadLanguageColumn(string languageCode);

        /// <summary>
        /// 异步取一门语言的词条列。
        /// </summary>
        /// <param name="languageCode">自报过的语言码。</param>
        /// <returns>key → 译文；数据未就绪时为 <c>null</c>。</returns>
        UniTask<Dictionary<string, string>> LoadLanguageColumnAsync(string languageCode);
    }
}
