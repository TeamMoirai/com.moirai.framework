using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 子视图（Widget）宿主契约：按模板资产创建实例并落到挂载槽位，销毁时释放后端资源。
    /// </summary>
    /// <remarks>
    /// 由后端实现（UGUI 为 <c>UGUIHost</c>）；Core 只经本契约建视图，不引用任何后端类型。 <br />
    /// 实现须在主线程执行，并在 <paramref name="ct"/> 取消后放弃创建或立即销毁已建实例。
    /// </remarks>
    public interface IUIWidgetHost
    {
        /// <summary>
        /// 创建子视图实例并挂到请求指定的槽位。
        /// </summary>
        /// <param name="request">装载请求。</param>
        /// <param name="ct">取消令牌；取消后不得把实例挂到可见树。</param>
        /// <returns>创建完成的子视图句柄。</returns>
        UniTask<IUIWidgetView> CreateWidgetAsync(UIWidgetLoadRequest request, CancellationToken ct);

        /// <summary>
        /// 销毁子视图实例；幂等。
        /// </summary>
        /// <param name="view">子视图句柄。</param>
        void DestroyWidget(IUIWidgetView view);
    }
}
