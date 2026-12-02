using System;
using UnityEngine.UIElements;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.UITK.Controls
{
    /// <summary>
    /// UITK 列表控件：封装 <see cref="ListView"/>；虚拟化与数据由 DataDisplay V2 承担。
    /// </summary>
    /// <remarks>
    /// 列表增量应用经主包 CollectionChange 契约转发（绑定子项目接入），不在 UITK 桥内全量重建。
    /// </remarks>
    public sealed class UITKListView : IListView
    {
        /// <summary>目标列表元素。</summary>
        private readonly ListView _listView;

        /// <summary>备用源数量（无 DataSource 时的水位口径）。</summary>
        private int _watermark;

        /// <summary>
        /// 构造 UITK 列表控件。
        /// </summary>
        /// <param name="listView">目标列表元素。</param>
        public UITKListView(ListView listView)
        {
            _listView = listView;
        }

        /// <summary>获取目标列表元素。</summary>
        public ListView Target => _listView;

        /// <summary>获取当前项数量（有源取源数，无源取水位）。</summary>
        public int ItemCount
        {
            get
            {
                if (_listView == null)
                {
                    return 0;
                }

                var source = _listView.itemsSource;
                return source is System.Collections.ICollection collection ? collection.Count : _watermark;
            }
        }

        /// <summary>设置无源时的数量水位。</summary>
        /// <param name="count">目标项数量。</param>
        public void SetItemCount(int count)
        {
            _watermark = count;
            if (_listView != null && _listView.itemsSource == null)
            {
                _listView.Rebuild();
            }
        }

        /// <summary>取指定索引的项容器元素（中性出口返回 VisualElement）。</summary>
        /// <param name="index">项索引。</param>
        /// <returns>项容器元素；越界为 <c>null</c>。</returns>
        public object GetItemRoot(int index)
        {
                        // DataDisplay V2 接管虚拟化前，UITK 桥不直接暴露项容器。
            return null;
        }

    }
}
