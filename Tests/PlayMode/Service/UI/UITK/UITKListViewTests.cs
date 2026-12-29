using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Lists;
using Moirai.Atropos.UI.UITK.Controls;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.Tests.PlayMode.UITK
{
    /// <summary>
    /// UITK 列表桥：原生 ListView 虚拟化、多模板、网格行分组、状态视图与增量落地。
    /// </summary>
    /// <remarks>ListView 的物化依赖面板布局，用例统一住 PlayMode；断言紧跟一次布局帧。</remarks>
    public sealed class UITKListViewTests
    {
        private PanelSettings _panelSettings;
        private GameObject _documentObject;
        private UIDocument _document;

        [SetUp]
        public void SetUp()
        {
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _documentObject = new GameObject("UITKList", typeof(UIDocument));
            _document = _documentObject.GetComponent<UIDocument>();
            _document.panelSettings = _panelSettings;
        }

        [TearDown]
        public void TearDown()
        {
            if (_documentObject != null)
            {
                UObject.Destroy(_documentObject);
                _documentObject = null;
                _document = null;
            }

            if (_panelSettings != null)
            {
                UObject.Destroy(_panelSettings);
                _panelSettings = null;
            }
        }

        /// <summary>
        /// 虚拟化_只物化可见区间_扩容后实例有界
        /// </summary>
        [UnityTest]
        public IEnumerator Virtualization_MaterializesVisibleRange_InstancesBoundedAfterGrowth() => UniTask.ToCoroutine(async () =>
        {
            var list = await CreateList();
            var adapter = new UITKListView(list) { Virtualize = true, ItemHeight = 50f };
            var created = 0;
            var binds = 0;
            adapter.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, () =>
            {
                created++;
                return NewCell("Cell");
            });
            adapter.ItemBinder = (index, cell) => binds++;

            adapter.SetItemCount(1000);
            await Layout();

            Assert.AreEqual(1000, adapter.ItemCount);
            Assert.Greater(adapter.ActiveItemCount, 0, "可见条目必须物化。");
            Assert.LessOrEqual(adapter.ActiveItemCount, 12, "只物化可见区间与缓冲。");
            Assert.LessOrEqual(created, 12, "实例数必须与条目数解耦。");
            Assert.IsNull(adapter.GetItemRoot(999), "未进入视口的条目不得物化。");
            Assert.IsNotNull(adapter.GetItemRoot(0), "首条必须物化。");

            adapter.SetItemCount(5000);
            await Layout();

            Assert.AreEqual(5000, adapter.ItemCount);
            Assert.LessOrEqual(adapter.ActiveItemCount, 12, "扩容后物化数仍有界。");
            Assert.LessOrEqual(created, 12, "扩容复用既有实例，不按条目数增长。");

            binds = 0;
            adapter.RefreshVisible(true);
            await Layout();

            Assert.Greater(binds, 0, "强制刷新必须重绑可见项。");
        });

        /// <summary>
        /// 增量_追加替换清空_条目数与物化同步
        /// </summary>
        [UnityTest]
        public IEnumerator Incremental_AddReplaceClear_ItemCountAndMaterializationSync() => UniTask.ToCoroutine(async () =>
        {
            var list = await CreateList();
            var adapter = new UITKListView(list) { Virtualize = true, ItemHeight = 50f };
            var binds = 0;
            adapter.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, () => NewCell("Cell"));
            adapter.ItemBinder = (index, cell) => binds++;
            adapter.SetItemCount(4);
            await Layout();
            Assert.Greater(binds, 0);

            adapter.ApplyIncremental(ECollectionChangeType.Add, 4, 5);
            await Layout();
            Assert.AreEqual(5, adapter.ItemCount);

            binds = 0;
            adapter.ApplyIncremental(ECollectionChangeType.Replace, 2, 5);
            await Layout();
            Assert.Greater(binds, 0, "替换必须触发可见项重绑。");

            adapter.ApplyIncremental(ECollectionChangeType.Clear, 0, 0);
            await Layout();
            Assert.AreEqual(0, adapter.ItemCount);
            Assert.AreEqual(0, adapter.ActiveItemCount, "清空必须释放全部物化条目。");
        });

        /// <summary>
        /// 在文档根下建一个固定高度的列表。
        /// </summary>
        /// <returns>列表元素。</returns>
        private async UniTask<ListView> CreateList()
        {
            await UniTask.Yield();
            var host = new VisualElement { name = "Host" };
            host.style.width = 200f;
            host.style.height = 200f;
            host.style.flexGrow = 0f;
            _document.rootVisualElement.Add(host);

            var list = new ListView { name = "List" };
            list.style.height = 200f;
            host.Add(list);
            await Layout();
            return list;
        }

        /// <summary>
        /// 等两帧，让面板完成布局与虚拟化计算。
        /// </summary>
        /// <returns>任务。</returns>
        private static async UniTask Layout()
        {
            await UniTask.Yield();
            await UniTask.Yield();
        }

        /// <summary>
        /// 创建一个带名字的模板实例。
        /// </summary>
        /// <param name="name">实例名。</param>
        /// <returns>元素。</returns>
        private static VisualElement NewCell(string name)
        {
            var cell = new VisualElement { name = name };
            cell.style.flexGrow = 1f;
            return cell;
        }
    }
}
