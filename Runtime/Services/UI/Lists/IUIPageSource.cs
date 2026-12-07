using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 列表分页数据源契约：由业务实现（本地缓存 / 网络 / 配置表），框架只负责请求时序与去重。
    /// </summary>
    /// <typeparam name="TItem">条目类型。</typeparam>
    /// <remarks>
    /// 首屏请求 <c>cursor</c> 为 <c>null</c>；结果 <see cref="UIPageResult{TItem}.HasMore"/> 为假后不再请求。 <br />
    /// 实现须在主线程回包；取消后不得再写共享状态（框架按版本丢弃迟到结果）。
    /// </remarks>
    public interface IUIPageSource<TItem>
    {
        /// <summary>
        /// 装载一页数据。
        /// </summary>
        /// <param name="cursor">游标；首屏为 <c>null</c>。</param>
        /// <param name="pageSize">期望页大小。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>本页结果。</returns>
        UniTask<UIPageResult<TItem>> LoadPageAsync(string cursor, int pageSize, CancellationToken ct);
    }
}
