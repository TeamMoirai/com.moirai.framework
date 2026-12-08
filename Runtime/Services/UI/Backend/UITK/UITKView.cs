using Moirai.Atropos.UI.Contracts;
using UnityEngine;
using UnityEngine.UIElements;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// UITK 窗口视图：独立文档壳承载显隐、深度、停放与销毁生命周期。
    /// </summary>
    public sealed class UITKView : IUIView
    {
        /// <summary>当前窗口文档壳。</summary>
        private GameObject _shell;

        /// <summary>视图根 VisualElement。</summary>
        private readonly VisualElement _root;

        /// <summary>拾取拦截层：交互关闭时拦截底层，开启时放行内容。</summary>
        private readonly VisualElement _pickingElement;

        /// <summary>当前窗口独立文档。</summary>
        private UIDocument _document;

        /// <summary>是否已销毁。</summary>
        private bool _isDestroyed;

        /// <summary>
        /// 构造 UITK 视图。
        /// </summary>
        /// <param name="shell">当前窗口文档壳。</param>
        /// <param name="root">视图根。</param>
        /// <param name="pickingElement">拾取拦截层。</param>
        /// <param name="document">当前窗口独立文档。</param>
        public UITKView(GameObject shell, VisualElement root, VisualElement pickingElement,
            UIDocument document)
        {
            _shell = shell;
            _root = root;
            _pickingElement = pickingElement;
            _document = document;
        }

        /// <summary>获取视图根 VisualElement。</summary>
        public VisualElement Root => _root;

        /// <summary>获取拾取拦截层。</summary>
        public VisualElement PickingElement => _pickingElement;

        /// <summary>获取当前窗口独立文档；销毁后为 <c>null</c>。</summary>
        public UIDocument Document => _document;

        /// <summary>
        /// 设置可见性：显隐内容根，恢复时重新启用当前文档壳。
        /// </summary>
        /// <param name="visible">是否可见。</param>
        public void SetVisible(bool visible)
        {
            if (_root != null)
            {
                _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!visible)
            {
                return;
            }

            if (_shell != null && !_shell.activeSelf)
            {
                _shell.SetActive(true);
            }

            if (_document != null)
            {
                _document.enabled = true;
            }

            ReattachRoot();
        }

        /// <summary>
        /// UIDocument 禁用后重启用会重建根元素，把视图根重新挂回当前文档根。
        /// </summary>
        private void ReattachRoot()
        {
            if (_root == null || _document == null)
            {
                return;
            }

            var documentRoot = _document.rootVisualElement;
            if (documentRoot == null || _root.parent == documentRoot)
            {
                return;
            }

            _root.RemoveFromHierarchy();
            documentRoot.Add(_root);
        }

        /// <summary>
        /// 设置逻辑深度：写入当前窗口独立文档的 sortingOrder。
        /// </summary>
        /// <param name="depth">逻辑深度。</param>
        public void SetDepth(int depth)
        {
            if (_document != null)
            {
                _document.sortingOrder = depth;
            }
        }

        /// <summary>
        /// 设置可交互：关闭时遮挡底层拾取，开启时放行内容控件。
        /// </summary>
        /// <param name="interactable">是否可交互。</param>
        public void SetInteractable(bool interactable)
        {
            if (_pickingElement != null)
            {
                _pickingElement.style.display = DisplayStyle.Flex;
                _pickingElement.pickingMode = interactable ? PickingMode.Ignore : PickingMode.Position;
            }
        }

        /// <summary>
        /// 应用视图级安全区边距。
        /// </summary>
        /// <param name="left">左侧安全边距。</param>
        /// <param name="top">顶部安全边距。</param>
        /// <param name="right">右侧安全边距。</param>
        /// <param name="bottom">底部安全边距。</param>
        public void ApplySafeArea(float left, float top, float right, float bottom)
        {
            if (_root != null)
            {
                _root.style.marginLeft = left;
                _root.style.marginTop = top;
                _root.style.marginRight = right;
                _root.style.marginBottom = bottom;
            }
        }

        /// <summary>
        /// 停放视图：仅禁用当前窗口文档壳，保留内容缓存。
        /// </summary>
        public void Park()
        {
            if (_shell != null)
            {
                _shell.SetActive(false);
            }

            if (_document != null)
            {
                _document.enabled = false;
            }
        }

        /// <summary>
        /// 销毁视图：摘除内容并销毁当前窗口文档壳；幂等。
        /// </summary>
        public void Destroy()
        {
            if (_isDestroyed)
            {
                return;
            }

            _isDestroyed = true;
            if (_root != null)
            {
                _root.RemoveFromHierarchy();
            }

            if (_document != null)
            {
                _document.enabled = false;
            }

            if (_shell != null)
            {
                DestroyObject(_shell);
            }

            _document = null;
            _shell = null;
        }

        /// <summary>
        /// 跳过转场动画直接落到目标状态；转场协调随组合根接入，当前为空实现。
        /// </summary>
        public void SnapTransition()
        {
        }

        /// <summary>
        /// 按 Editor/Player 上下文销毁文档壳。
        /// </summary>
        /// <param name="target">目标对象。</param>
        private static void DestroyObject(UObject target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UObject.Destroy(target);
            }
            else
            {
                UObject.DestroyImmediate(target);
            }
        }
    }
}
