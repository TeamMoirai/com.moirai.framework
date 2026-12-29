using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Tests.EditorMode.Window
{
    public sealed class UIWindowLedgerTests
    {
        private UIWindowLedger _ledger;

        [SetUp]
        public void SetUp()
        {
            _ledger = new UIWindowLedger();
        }

        /// <summary>
        /// 原名：PushPop_栈变化_同步视图深度与交互
        /// </summary>
        [Test]
        public void PushPop_StackChanges_SyncViewDepthAndInteractable()
        {
            var bottom = new ProbeWindow("bottom", false);
            var modal = new ProbeWindow("modal", true);
            var bottomView = new RecordingView();
            var modalView = new RecordingView();
            bottom.SetView(bottomView);
            modal.SetView(modalView);

            _ledger.Push(bottom);
            _ledger.Push(modal);

            // 深度按 UIDepth 合成口径：同层（ProbeWindow 默认 UI=1）按栈序递增一档 WINDOW_DEEP。
            Assert.AreEqual(UIDepth.Compose((int)EUILayer.UI, 0), bottomView.Depth);
            Assert.AreEqual(UIDepth.Compose((int)EUILayer.UI, 1), modalView.Depth);
            Assert.IsFalse(bottomView.Interactable);
            Assert.IsTrue(modalView.Interactable);

            _ledger.Pop(modal.Handle);

            Assert.IsTrue(bottomView.Interactable);
        }

        /// <summary>
        /// 原名：Park_移入停放表并恢复下层交互
        /// </summary>
        [Test]
        public void Park_MovesToParkedAndRestoresLowerInteractable()
        {
            var bottom = new ProbeWindow("bottom", false);
            var modal = new ProbeWindow("modal", true);
            _ledger.Push(bottom);
            _ledger.Push(modal);
            Assert.IsFalse(bottom.Runtime.Interactable);

            _ledger.Park(modal.Handle);

            Assert.IsTrue(bottom.Runtime.Interactable);
            Assert.IsFalse(_ledger.TryGet("modal", out _));
            var parked = _ledger.TakeParked("modal");
            Assert.AreSame(modal, parked);
        }

        /// <summary>
        /// 原名：Push_已停放窗口_移出停放表重新压栈
        /// </summary>
        [Test]
        public void Push_ParkedWindow_RemovesFromParkedAndRepushes()
        {
            var window = new ProbeWindow("probe", false);
            _ledger.Push(window);
            _ledger.Park(window.Handle);
            Assert.IsFalse(_ledger.TryGet("probe", out _));

            _ledger.Push(window);

            Assert.IsTrue(_ledger.TryGet("probe", out var got));
            Assert.AreSame(window, got);
            Assert.IsNull(_ledger.TakeParked("probe"));
        }

        private sealed class RecordingView : IUIView
        {
            public int Depth { get; private set; }
            public bool Interactable { get; private set; }

            public void SetVisible(bool visible)
            {
            }

            public void SetDepth(int depth)
            {
                Depth = depth;
            }

            public void SetInteractable(bool interactable)
            {
                Interactable = interactable;
            }

            public void ApplySafeArea(float left, float top, float right, float bottom)
            {
            }

            public void Park()
            {
            }

            public void Destroy()
            {
            }

            public void SnapTransition()
            {
            }
        }
    }
}
