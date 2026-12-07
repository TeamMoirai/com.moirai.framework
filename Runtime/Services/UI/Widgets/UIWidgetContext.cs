using System.Threading;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Widgets
{
    /// <summary>
    /// 子视图上下文：创建时由所属 <see cref="UIWidgetTree"/> 注入，Widget 经其触达 UI 服务、宿主、父级与寿命令牌。
    /// </summary>
    /// <remarks>
    /// 只读不可变。<see cref="LifetimeToken"/> 随所属树销毁而取消，子 Widget 一律以它为异步操作的兜底取消源；
    /// <see cref="UI"/> 在无服务装配（纯逻辑测试）时可为空。
    /// </remarks>
    public sealed class UIWidgetContext
    {
        /// <summary>
        /// 构造子视图上下文。
        /// </summary>
        /// <param name="ui">所属 UI 服务；无服务装配时为空。</param>
        /// <param name="host">后端子视图宿主。</param>
        /// <param name="parent">父子视图；窗口直属子视图为空。</param>
        /// <param name="lifetimeToken">所属树的寿命令牌。</param>
        public UIWidgetContext(IUIService ui, IUIWidgetHost host, UIWidget parent, CancellationToken lifetimeToken)
        {
            UI = ui;
            Host = host;
            Parent = parent;
            LifetimeToken = lifetimeToken;
        }

        /// <summary>获取所属 UI 服务；无服务装配时为空。</summary>
        public IUIService UI { get; }

        /// <summary>获取后端子视图宿主。</summary>
        public IUIWidgetHost Host { get; }

        /// <summary>获取父子视图；窗口直属子视图为空。</summary>
        public UIWidget Parent { get; }

        /// <summary>获取所属树的寿命令牌；树销毁时取消。</summary>
        public CancellationToken LifetimeToken { get; }
    }
}
