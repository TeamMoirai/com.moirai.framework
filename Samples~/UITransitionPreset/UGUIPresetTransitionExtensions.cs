using UnityEngine;

namespace Moirai.Samples.UITransition
{
    /// <summary>
    /// 预设过渡的取用辅助：窗口在 <c>OnViewReady</c> 里从视图根取过渡组件。
    /// </summary>
    /// <remarks>
    /// 不直接吃 <see cref="Moirai.Atropos.UI.Contracts.IUIView"/>：根节点的取法随后端而异
    /// （UGUI 用 <c>UGUIView.Root</c>、FairyGUI 走自己的容器），由窗口把自己那一支的根传进来即可，
    /// 过渡域不必反向依赖任何具体后端。
    /// </remarks>
    public static class UGUIPresetTransitionExtensions
    {
        /// <summary>
        /// 取 UGUI 视图根上的预设过渡组件。
        /// </summary>
        /// <param name="viewRoot">窗口视图根节点（可为 null）。</param>
        /// <returns>过渡组件；根为空或未挂载时返回 null（协调器按瞬时档处理）。</returns>
        public static UGUIPresetTransitionBehaviour GetUGUIPresetTransition(this GameObject viewRoot)
        {
            return viewRoot != null ? viewRoot.GetComponent<UGUIPresetTransitionBehaviour>() : null;
        }
    }
}
