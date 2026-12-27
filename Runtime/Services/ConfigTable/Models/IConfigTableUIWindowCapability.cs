namespace Moirai.Atropos.ConfigTable
{
    /// <summary>
    /// 配置表的窗口地址能力：按窗口 ID 解析窗口资产地址。
    /// </summary>
    /// <remarks>UI 服务开窗时经 <see cref="IConfigTableService"/> 协商本能力；后端不提供时窗口回退自身配置的地址。</remarks>
    public interface IConfigTableUIWindowCapability
    {
        /// <summary>
        /// 按 ID 从配置表获取窗口资产地址。
        /// </summary>
        /// <param name="id">窗口 ID。</param>
        /// <param name="location">解析出的窗口资产地址；表内没有该窗口时为 <c>null</c>。</param>
        /// <returns>表内有该窗口时为 <c>true</c>；没有时返回 <c>false</c>，原因由实现自行记录。</returns>
        bool TryGetUIWindowLocation(string id, out string location);
    }
}
