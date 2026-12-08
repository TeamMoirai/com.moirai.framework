using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.UGUI
{
    /// <summary>
    /// UGUI 窗口视图：IUIView 状态落地到视图根的 Canvas/Raycaster/CanvasGroup。
    /// </summary>
    public sealed class UGUIView : IUIView, IUIViewHitTesting
    {
        /// <summary>视图根节点。</summary>
        private readonly GameObject _root;

        /// <summary>视图自持 Canvas。</summary>
        private readonly Canvas _viewCanvas;

        /// <summary>视图自持 Raycaster。</summary>
        private readonly GraphicRaycaster _viewRaycaster;

        /// <summary>视图自持 CanvasGroup。</summary>
        private readonly CanvasGroup _viewCanvasGroup;

        /// <summary>所属宿主；销毁时回报移除。独立构造（测试）时为空。</summary>
        private readonly UGUIHost _owner;

        /// <summary>
        /// 构造 UGUI 视图。
        /// </summary>
        /// <param name="root">视图根节点。</param>
        /// <param name="viewCanvas">视图自持 Canvas。</param>
        /// <param name="viewRaycaster">视图自持 Raycaster。</param>
        /// <param name="viewCanvasGroup">视图自持 CanvasGroup。</param>
        public UGUIView(GameObject root, Canvas viewCanvas, GraphicRaycaster viewRaycaster, CanvasGroup viewCanvasGroup)
            : this(root, viewCanvas, viewRaycaster, viewCanvasGroup, null)
        {
        }

        /// <summary>
        /// 构造 UGUI 视图并登记所属宿主。
        /// </summary>
        /// <param name="root">视图根节点。</param>
        /// <param name="viewCanvas">视图自持 Canvas。</param>
        /// <param name="viewRaycaster">视图自持 Raycaster。</param>
        /// <param name="viewCanvasGroup">视图自持 CanvasGroup。</param>
        /// <param name="owner">所属宿主；销毁时回报。</param>
        public UGUIView(GameObject root, Canvas viewCanvas, GraphicRaycaster viewRaycaster, CanvasGroup viewCanvasGroup,
            UGUIHost owner)
        {
            _root = root;
            _viewCanvas = viewCanvas;
            _viewRaycaster = viewRaycaster;
            _viewCanvasGroup = viewCanvasGroup;
            _owner = owner;
        }

        /// <summary>获取视图根节点。</summary>
        public GameObject Root => _root;

        /// <inheritdoc />
        public bool ContainsViewObject(GameObject uiObject)
        {
            return Root != null && uiObject != null
                && (ReferenceEquals(Root, uiObject) || uiObject.IsChildOf(Root));
        }

        /// <summary>获取视图自持 Canvas。</summary>
        public Canvas ViewCanvas => _viewCanvas;

        /// <summary>获取视图自持 Raycaster。</summary>
        public GraphicRaycaster ViewRaycaster => _viewRaycaster;

        /// <summary>获取视图自持 CanvasGroup。</summary>
        public CanvasGroup ViewCanvasGroup => _viewCanvasGroup;

        /// <summary>
        /// 设置可见性：落地为视图 Canvas 的启用态。
        /// </summary>
        /// <param name="visible">是否可见。</param>
        public void SetVisible(bool visible)
        {
            if (visible && _root != null && !_root.activeSelf)
            {
                _root.SetActive(true);
            }

            if (_viewCanvas != null)
            {
                _viewCanvas.enabled = visible;
            }
        }

        /// <summary>
        /// 设置逻辑深度：落地为视图 Canvas 的 sortingOrder。
        /// </summary>
        /// <param name="depth">逻辑深度。</param>
        public void SetDepth(int depth)
        {
            if (_viewCanvas != null)
            {
                _viewCanvas.overrideSorting = true;
                _viewCanvas.sortingOrder = depth;
            }
        }

        /// <summary>
        /// 设置可交互：落地为视图 Raycaster 与 CanvasGroup 的启用/交互态。
        /// </summary>
        /// <param name="interactable">是否可交互。</param>
        public void SetInteractable(bool interactable)
        {
            if (_viewRaycaster != null)
            {
                _viewRaycaster.enabled = interactable;
            }

            if (_viewCanvasGroup != null)
            {
                _viewCanvasGroup.interactable = interactable;
                _viewCanvasGroup.blocksRaycasts = interactable;
            }
        }

        /// <summary>
        /// 应用视图级安全区边距：以偏移内缩视图根。
        /// </summary>
        /// <param name="left">左侧安全边距。</param>
        /// <param name="top">顶部安全边距。</param>
        /// <param name="right">右侧安全边距。</param>
        /// <param name="bottom">底部安全边距。</param>
        public void ApplySafeArea(float left, float top, float right, float bottom)
        {
            if (_root != null && _root.transform is RectTransform rect)
            {
                rect.offsetMin = new Vector2(left, bottom);
                rect.offsetMax = new Vector2(-right, -top);
            }
        }

        /// <summary>
        /// 停放视图：禁用根节点保留实例（池化归还随关窗协调器接入）。
        /// </summary>
        public void Park()
        {
            if (_root != null)
            {
                _root.SetActive(false);
            }
        }

        /// <summary>
        /// 销毁视图根节点；幂等。
        /// </summary>
        public void Destroy()
        {
            _owner?.OnViewDestroyed(this);
            DestroyObject(_root);
        }

        /// <summary>
        /// 按 Editor/Player 上下文销毁视图根节点。
        /// </summary>
        private static void DestroyObject(Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(target);
            }
            else
            {
                Object.DestroyImmediate(target);
            }
        }

        /// <summary>
        /// 跳过转场动画直接落到目标状态：确保根节点激活、Canvas 启用、alpha 归 1。
        /// </summary>
        public void SnapTransition()
        {
            if (_root != null && !_root.activeSelf)
            {
                _root.SetActive(true);
            }

            if (_viewCanvas != null)
            {
                _viewCanvas.enabled = true;
            }

            if (_viewCanvasGroup != null)
            {
                _viewCanvasGroup.alpha = 1f;
            }
        }
    }
}
