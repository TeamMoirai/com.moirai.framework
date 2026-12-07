using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 窗口上下文：Core 在开窗时注入，窗口经其触达 UI 服务与自身句柄（§6.3）。
    /// </summary>
    /// <remarks>
    /// 只读不可变；LifetimeToken/Descriptor/OpenToken 随 R4 Widget/页签的消费者引入，不预留无消费者字段。
    /// </remarks>
    public sealed class UIWindowContext
    {
        /// <summary>
        /// 构造窗口上下文。
        /// </summary>
        /// <param name="ui">所属 UI 服务。</param>
        /// <param name="handle">窗口句柄。</param>
        public UIWindowContext(IUIService ui, UIWindowHandle handle)
        {
            UI = ui;
            Handle = handle;
        }

        /// <summary>获取所属 UI 服务。</summary>
        public IUIService UI { get; }

        /// <summary>获取窗口句柄。</summary>
        public UIWindowHandle Handle { get; }
    }
}
