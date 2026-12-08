using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.UGUI.Binding
{
    /// <summary>
    /// UGUI 集合绑定落地器：沿用后端无关的 <see cref="UIListViewBindDispatcher"/>，保留 UGUI 侧类型名。
    /// </summary>
    /// <remarks>行为与基类一致；具体增量由列表控件实现 <c>IUIListViewVirtualization</c> 决定。</remarks>
    public sealed class UGUICollectionBindDispatcher : UIListViewBindDispatcher
    {
    }
}
