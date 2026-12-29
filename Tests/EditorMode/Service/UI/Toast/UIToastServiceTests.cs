using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.Scene;
using Moirai.Atropos.UI.Toast;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Toast
{
    /// <summary>
    /// Toast 服务契约：Tick 假时间到期、合并/同屏上限、优先级挤占、作用域清理、暂停冻结与不进历史。
    /// </summary>
    public sealed class UIToastServiceTests
    {
        private ProbePresenter _presenter;
        private DefaultUIBackend _service;

        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIRouteRegistry.ResetForTests();
            _presenter = new ProbePresenter();
            _service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window)
                .WithToastPresenter(_presenter, maxOnScreen: 2, defaultDuration: 3f).Build();
            ((IServiceLifecycle)_service).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            _service?.ShutdownForTests();
            _service = null;
            UIWindowRegistry.ResetForTests();
            UIRouteRegistry.ResetForTests();
        }

        /// <summary>
        /// 原名：Tick注入假时间_到期自动消失且不依赖真实时钟
        /// </summary>
        [UnityTest]
        public IEnumerator Tick_AdvanceFakeTime_ExpiresWithoutRealClock() => UniTask.ToCoroutine(() =>
        {
            _service.Toast.Show(new UIToastRequest("提示", "key-a", duration: 2f));
            Assert.AreEqual(1, _presenter.ShownCount);
            Assert.AreEqual(1, _service.Toast.ActiveCount);

            _service.Tick(0f, 1f);
            Assert.AreEqual(1, _service.Toast.ActiveCount, "未到期不得消失。");
            Assert.AreEqual(0, _presenter.DismissedIds.Count);

            _service.Tick(0f, 1.5f);
            Assert.AreEqual(0, _service.Toast.ActiveCount, "到期必须消失。");
            CollectionAssert.AreEqual(new[] { 1 }, _presenter.DismissedIds);
            return UniTask.CompletedTask;
        });

        /// <summary>
        /// 原名：同屏满时排队_到期后按FIFO提升
        /// </summary>
        [UnityTest]
        public IEnumerator Show_WhenScreenFull_QueuesAndPromotesFifo() => UniTask.ToCoroutine(() =>
        {
            _service.Toast.Show(new UIToastRequest("一", duration: 10f));
            _service.Toast.Show(new UIToastRequest("二", duration: 10f));
            _service.Toast.Show(new UIToastRequest("三", duration: 10f));

            Assert.AreEqual(2, _service.Toast.ActiveCount, "同屏上限为 2。");
            Assert.AreEqual(0, _presenter.DismissedIds.Count, "低优先级同值不挤占，新 Toast 排队。");

            _service.Tick(0f, 10f);
            Assert.AreEqual(1, _service.Toast.ActiveCount, "到期后等位 Toast 提升补位。");
            Assert.AreEqual(2, _presenter.DismissedIds.Count);
            Assert.IsNotNull(_presenter.FindText("三"), "等位 Toast 提升上屏。");
            return UniTask.CompletedTask;
        });

        /// <summary>
        /// 原名：优先级竞争_同屏满时低优先级被挤占
        /// </summary>
        [UnityTest]
        public IEnumerator Show_PriorityContention_EvictsLowerPriority() => UniTask.ToCoroutine(() =>
        {
            _service.Toast.Show(new UIToastRequest("低", duration: 10f, priority: 1));
            _service.Toast.Show(new UIToastRequest("高", duration: 10f, priority: 5));
            _service.Toast.Show(new UIToastRequest("更高", duration: 10f, priority: 9));

            Assert.AreEqual(2, _service.Toast.ActiveCount);
            Assert.AreEqual(1, _presenter.DismissedIds.Count, "低优先级被挤占。");
            Assert.IsNull(_presenter.FindText("低"), "被挤占者不得仍在屏。");
            Assert.IsNotNull(_presenter.FindText("高"));
            Assert.IsNotNull(_presenter.FindText("更高"));
            return UniTask.CompletedTask;
        });

        /// <summary>
        /// 原名：主场景切换后_新Toast仍可展示_关停后拒绝
        /// </summary>
        [UnityTest]
        public IEnumerator MainSceneChanged_ClearsAndAllowsNew_ShutdownRejects() => UniTask.ToCoroutine(() =>
        {
            _service.Toast.Show(new UIToastRequest("A", duration: 100f));
            _service.Tick(0f, 1f);
            _service.Toast.Show(new UIToastRequest("B", duration: 100f));

            // 主场景切换：经 UISceneEventBridge 投影事件清空，但服务仍可用。
            SceneService.InvokeMainSceneChangedEvent("Main");
            Assert.AreEqual(0, _service.Toast.ActiveCount, "切场景必须清空 Toast。");
            Assert.IsNull(_presenter.FindText("A"));
            Assert.IsNull(_presenter.FindText("B"));

            _service.Toast.Show(new UIToastRequest("C", duration: 100f));
            Assert.AreEqual(1, _service.Toast.ActiveCount, "切场景后必须仍能展示新 Toast。");
            Assert.IsNotNull(_presenter.FindText("C"));

            _service.ShutdownForTests();
            Assert.IsNull(_presenter.FindText("C"), "关停必须清空在屏 Toast。");
            _service.Toast.Show(new UIToastRequest("D", duration: 100f));
            Assert.AreEqual(0, _service.Toast.ActiveCount, "关停后不得再展示新 Toast。");
            return UniTask.CompletedTask;
        });

        /// <summary>
        /// 可控展示器：记录上屏/收起。
        /// </summary>
        private sealed class ProbePresenter : IUIToastPresenter
        {
            /// <summary>获取上屏次数（含同 Id 刷新）。</summary>
            public int ShownCount { get; private set; }

            /// <summary>获取上屏句柄序。</summary>
            public List<int> ShownIds { get; } = new List<int>();

            /// <summary>获取收起句柄序。</summary>
            public List<int> DismissedIds { get; } = new List<int>();

            /// <summary>获取最近一次上屏载荷。</summary>
            public UIToastVisual LastShown { get; private set; }

            /// <summary>获取在屏表（句柄 → 载荷）。</summary>
            public Dictionary<int, UIToastVisual> OnScreen { get; } = new Dictionary<int, UIToastVisual>();

            /// <inheritdoc />
            public void ShowToast(UIToastVisual toast)
            {
                ShownCount++;
                ShownIds.Add(toast.Id);
                LastShown = toast;
                OnScreen[toast.Id] = toast;
            }

            /// <inheritdoc />
            public void DismissToast(int toastId)
            {
                DismissedIds.Add(toastId);
                OnScreen.Remove(toastId);
            }

            /// <summary>
            /// 按文案查在屏载荷。
            /// </summary>
            /// <param name="text">文案。</param>
            /// <returns>在屏载荷；未在屏为 null。</returns>
            public UIToastVisual? FindText(string text)
            {
                foreach (var pair in OnScreen)
                {
                    if (pair.Value.Text == text)
                    {
                        return pair.Value;
                    }
                }

                return null;
            }
        }
    }
}
