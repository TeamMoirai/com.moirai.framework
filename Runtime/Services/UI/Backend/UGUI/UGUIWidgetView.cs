using Moirai.Atropos.UI.Contracts;
using UnityEngine;

namespace Moirai.Atropos.UI.UGUI
{
    /// <summary>
    /// UGUI 子视图：显隐与销毁落到实例根节点；深度、安全区与转场由父窗口负责。
    /// </summary>
    public sealed class UGUIWidgetView : IUIWidgetView
    {
        /// <summary>视图根节点。</summary>
        private readonly GameObject _root;

        /// <summary>所属宿主；销毁时回报移除。独立构造（测试）时为空。</summary>
        private readonly UGUIHost _owner;

        /// <summary>
        /// 构造 UGUI 子视图。
        /// </summary>
        /// <param name="root">视图根节点。</param>
        /// <param name="owner">所属宿主；销毁时回报。</param>
        public UGUIWidgetView(GameObject root, UGUIHost owner)
        {
            _root = root;
            _owner = owner;
        }

        /// <summary>获取视图根节点。</summary>
        public GameObject Root => _root;

        /// <inheritdoc />
        object IUIWidgetView.Root => _root;

        /// <summary>
        /// 设置显隐：激活/停用整棵子树。
        /// </summary>
        /// <param name="active">是否激活。</param>
        public void SetActive(bool active)
        {
            if (_root != null && _root.activeSelf != active)
            {
                _root.SetActive(active);
            }
        }

        /// <summary>
        /// 销毁视图根节点；幂等。
        /// </summary>
        public void Destroy()
        {
            _owner?.OnWidgetDestroyed(this);
            DestroyObject(_root);
        }

        /// <summary>
        /// 按 Editor/Player 上下文销毁视图根节点。
        /// </summary>
        /// <param name="target">目标对象。</param>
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
    }
}
