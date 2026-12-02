using System;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.UGUI.Controls
{
    /// <summary>
    /// UGUI 列表控件：数量水位 + 项容器占位；虚拟化与数据由 DataDisplay 承担。
    /// </summary>
    /// <remarks>
    /// 挂载在容器节点上；<see cref="SetItemCount"/> 以激活子节点数实现水位（占位子节点按需补建）。
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class UGUIListView : MonoBehaviour, IListView
    {
        /// <summary>按需补建占位项的池。</summary>
        private readonly System.Collections.Generic.List<Transform> _items = new System.Collections.Generic.List<Transform>(16);

        /// <summary>
        /// 项容器工厂：由资源模块注入以装载预制项；空值时回退到内置占位 GameObject。
        /// </summary>
        public Func<int, RectTransform> ItemFactory { get; set; }

        /// <summary>
        /// 项转场钩子：由组合根注入以播放增删/移动动画；入参为项索引与变更类型。
        /// </summary>
        public Action<int, ECollectionChangeType> ItemTransition { get; set; }

        /// <summary>获取当前激活项数量。</summary>
        public int ItemCount
        {
            get
            {
                var count = 0;
                for (var i = 0; i < _items.Count; i++)
                {
                    if (_items[i] != null && _items[i].gameObject.activeSelf)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>设置项数量水位：按需补建占位项并激活至目标数。</summary>
        /// <param name="count">目标项数量。</param>
        public void SetItemCount(int count)
        {
            if (count < 0)
            {
                count = 0;
            }

            while (_items.Count < count)
            {
                var index = _items.Count;
                var item = ItemFactory != null ? ItemFactory(index) : CreatePlaceholder(index);
                if (item == null)
                {
                    item = CreatePlaceholder(index);
                }

                item.SetParent(transform, false);
                _items.Add(item);
            }

            for (var i = 0; i < _items.Count; i++)
            {
                if (_items[i] != null)
                {
                    _items[i].gameObject.SetActive(i < count);
                }
            }
        }

        /// <summary>
        /// 增量落地一次集合变更：由 <c>UGUICollectionBindDispatcher</c> 调用，避免每次全量重设水位。
        /// </summary>
        /// <param name="changeType">变更类型。</param>
        /// <param name="index">变更索引（Add/Move 的目标索引）。</param>
        /// <param name="newCount">变更后项数量。</param>
        internal void ApplyIncremental(ECollectionChangeType changeType, int index, int newCount)
        {
            switch (changeType)
            {
                case ECollectionChangeType.Clear:
                    SetItemCount(0);
                    break;
                case ECollectionChangeType.Add:
                    SetItemCount(newCount);
                    if (index >= 0 && index < _items.Count)
                    {
                        ItemTransition?.Invoke(index, changeType);
                    }
                    break;
                case ECollectionChangeType.Remove:
                    if (index >= 0 && index < _items.Count)
                    {
                        ItemTransition?.Invoke(index, changeType);
                    }
                    SetItemCount(newCount);
                    break;
                case ECollectionChangeType.Replace:
                case ECollectionChangeType.Move:
                    // 重用既有项容器，只播转场不重建；数量不变时 SetItemCount 早退无副作用。
                    SetItemCount(newCount);
                    if (index >= 0 && index < _items.Count)
                    {
                        ItemTransition?.Invoke(index, changeType);
                    }
                    break;
            }
        }

        /// <summary>构造内置占位项。</summary>
        private static RectTransform CreatePlaceholder(int index)
        {
            var placeholder = new GameObject("Item" + index, typeof(RectTransform));
            return (RectTransform)placeholder.transform;
        }

        /// <summary>取指定索引的项容器变换（中性出口为 Transform）。</summary>
        /// <param name="index">项索引。</param>
        /// <returns>项容器变换；越界为 <c>null</c>。</returns>
        public object GetItemRoot(int index)
        {
            if (index < 0 || index >= _items.Count || _items[index] == null)
            {
                return null;
            }

            return _items[index];
        }
    }
}
