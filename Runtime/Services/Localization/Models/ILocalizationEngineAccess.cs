namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 引擎访问能力：门面经 <c>is</c> 协商取得处理器的引擎，不强转具体后端类型。
    /// </summary>
    /// <remarks>
    /// 由 <see cref="LocalizationBackend"/> 实现；门面只在预览与诊断路径上取用。 <br />
    /// 缺失本能力的处理器按「无预览、无诊断读数」降级。
    /// </remarks>
    internal interface ILocalizationEngineAccess
    {
        /// <summary>处理器的本地化引擎。</summary>
        LocalizationEngine Engine { get; }
    }
}
