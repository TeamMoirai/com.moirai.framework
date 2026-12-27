using System.Collections.Generic;

namespace Moirai.Atropos.ConfigTable
{
    /// <summary>
    /// 配置表的多语言能力：语言自报与按语言取词条列。
    /// </summary>
    /// <remarks>
    /// <b>语言必须随表自报</b>：返回空即数据未就绪，本地化侧拒载并保持重试，不存在可回落的全局注册表； <br />
    /// 自报的顺序即语言列序，认不出的语言码按自定义语言直通，列序不被重排。
    /// </remarks>
    public interface IConfigTableLocalizationCapability
    {
        /// <summary>
        /// 自报本表提供哪些语言。
        /// </summary>
        /// <returns>语言码序列，顺序即列序；数据未就绪时返回空序列。</returns>
        IReadOnlyList<string> GetLocalizationLanguageCodes();

        /// <summary>
        /// 取单一语言的词条列：key → 译文。
        /// </summary>
        /// <param name="languageCode"><see cref="GetLocalizationLanguageCodes"/> 自报过的语言码。</param>
        /// <returns>取不到时返回 <c>null</c>（视为数据未就绪，下次访问重试）；空字典是「已装载的空列」，不再重试。</returns>
        /// <remarks>缺译写成空字符串而不要省掉键：留空即缺译，本地化侧直接露 key。</remarks>
        Dictionary<string, string> GetLocalizedStringsByLanguage(string languageCode);
    }
}
