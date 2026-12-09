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

        [UnityTest]
        public IEnumerator Tick注入假时间_到期自动消失且不依赖真实时钟() => UniTask.ToCoroutine(() =>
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

        [UnityTest]
        public IEnumerator 同Key合并刷新_结构不变_文案与时长更新() => UniTask.ToCoroutine(() =>
        {
            _service.Toast.Show(new UIToastRequest("第一条", "key-a", duration: 2f));
            _service.Toast.Show(new UIToastRequest("第一条·刷新", "key-a", duration: 5f));

            Assert.AreEqual(1, _service.Toast.ActiveCount, "同 Key 合并不得新增结构。");
            Assert.AreEqual(2, _presenter.ShownCount, "合并以同 Id 刷新展示。");
            Assert.AreEqual("第一条·刷新", _presenter.LastShown.Text);
            Assert.AreEqual(_presenter.ShownIds[0], _presenter.ShownIds[1], "合并必须复用同一句柄。");

            _service.Tick(0f, 4f);
            Assert.AreEqual(1, _service.Toast.ActiveCount, "合并刷新时长必须生效。");
            _service.Tick(0f, 1.5f);
            Assert.AreEqual(0, _service.Toast.ActiveCount);
            return UniTask.CompletedTask;
        });

        [UnityTest]
        public IEnumerator 同屏满时排队_到期后按FIFO提升() => UniTask.ToCoroutine(() =>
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

        [UnityTest]
        public IEnumerator 优先级竞争_同屏满时低优先级被挤占() => UniTask.ToCoroutine(() =>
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

        [UnityTest]
        public IEnumerator DismissAll按作用域_作用域外保留() => UniTask.ToCoroutine(() =>
        {
            var ownerA = new object();
            var ownerB = new object();
            _service.Toast.Show(new UIToastRequest("A", owner: ownerA));
            _service.Toast.Show(new UIToastRequest("B", owner: ownerB));
            _service.Toast.Show(new UIToastRequest("C", layer: EUILayer.System));

            _service.Toast.Dismiss(EUIToastDismissScope.Owner, ownerA);
            Assert.IsNull(_presenter.FindText("A"), "Owner 作用域命中。");
            Assert.IsNotNull(_presenter.FindText("B"), "作用域外保留。");

            _service.Toast.Dismiss(EUIToastDismissScope.Layer, null, EUILayer.System);
            Assert.IsNull(_presenter.FindText("C"), "Layer 作用域命中。");
            Assert.IsNotNull(_presenter.FindText("B"));

            _service.Toast.Dismiss(EUIToastDismissScope.Screen);
            Assert.AreEqual(0, _service.Toast.ActiveCount);
            Assert.IsNull(_presenter.FindText("B"));
            return UniTask.CompletedTask;
        });

        [UnityTest]
        public IEnumerator 主场景切换后_新Toast仍可展示_关停后拒绝() => UniTask.ToCoroutine(() =>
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

        [UnityTest]
        public IEnumerator 应用暂停_计时冻结不漂移() => UniTask.ToCoroutine(() =>
        {
            _service.OnApplicationPause(true);

            _service.Toast.Show(new UIToastRequest("A", duration: 2f));
            _service.Tick(0f, 10f);
            Assert.AreEqual(1, _service.Toast.ActiveCount, "暂停期间计时冻结。");

            _service.OnApplicationPause(false);
            _service.Tick(0f, 2f);
            Assert.AreEqual(0, _service.Toast.ActiveCount, "恢复后按剩余时长结算。");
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
