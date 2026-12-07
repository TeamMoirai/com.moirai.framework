namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 绑定本地化提供器：将字符串键解析为当前语言的显示文本。
    /// </summary>
    public interface ILocalizationProvider
    {
        /// <summary>
        /// 解析本地化键；无对应键时返回原值。
        /// </summary>
        string Get(string key);
    }
}
