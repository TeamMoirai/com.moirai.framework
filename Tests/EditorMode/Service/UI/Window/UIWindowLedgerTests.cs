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

        [Test]
        public void PushPop_栈变化_同步视图深度与交互()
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

        [Test]
        public void Pop_中间模态窗_恢复下层交互()
        {
            var bottom = new ProbeWindow("bottom", false);
            var middle = new ProbeWindow("middle", true);
            var top = new ProbeWindow("top", true);
            _ledger.Push(bottom);
            _ledger.Push(middle);
            _ledger.Push(top);
            Assert.IsFalse(bottom.Runtime.Interactable);
            _ledger.Pop(top.Handle);
            Assert.IsFalse(bottom.Runtime.Interactable);
            _ledger.Pop(middle.Handle);
            Assert.IsTrue(bottom.Runtime.Interactable);
        }

        [Test]
        public void Push_高层级插入到低层级之上()
        {
            var bottom = new ProbeWindow("bottom", false, (int)EUILayer.Bottom);
            var popup = new ProbeWindow("popup", true, (int)EUILayer.Popup);
            var ui = new ProbeWindow("ui", false, (int)EUILayer.UI);

            _ledger.Push(bottom);
            _ledger.Push(popup);
            _ledger.Push(ui);

            // UI 层不得盖住已开启的 Popup 层：栈序 bottom → ui → popup，栈顶是 popup。
            Assert.AreEqual("popup", _ledger.GetTopWindow().WindowId);
        }

        [Test]
        public void Push_同层新窗在旧窗之上()
        {
            var first = new ProbeWindow("first", false);
            var second = new ProbeWindow("second", false);
            _ledger.Push(first);
            _ledger.Push(second);

            Assert.AreSame(second, _ledger.GetTopWindow());
        }

        [Test]
        public void TryGet_按窗口Id命中栈内窗口()
        {
            var window = new ProbeWindow("probe", false);
            _ledger.Push(window);

            var found = _ledger.TryGet("probe", out var got);

            Assert.IsTrue(found);
            Assert.AreSame(window, got);
        }

        [Test]
        public void TryGet_未命中_返回假()
        {
            Assert.IsFalse(_ledger.TryGet("missing", out var window));
            Assert.IsNull(window);
        }

        [Test]
        public void Park_移入停放表并恢复下层交互()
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

        [Test]
        public void Push_已停放窗口_移出停放表重新压栈()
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

        [Test]
        public void Pop_未知句柄_返回假()
        {
            Assert.IsFalse(_ledger.Pop(new UIWindowHandle(999, 9)));
        }

        [Test]
        public void Pop_栈顶窗口_成功出栈()
        {
            var window = new ProbeWindow("probe", false);
            _ledger.Push(window);

            Assert.IsTrue(_ledger.Pop(window.Handle));
            Assert.IsFalse(_ledger.TryGet("probe", out _));
        }

        [Test]
        public void CurrentModal_返回最上层模态窗()
        {
            var bottom = new ProbeWindow("bottom", false);
            var firstModal = new ProbeWindow("firstModal", true);
            var secondModal = new ProbeWindow("secondModal", true);
            _ledger.Push(bottom);
            _ledger.Push(firstModal);
            _ledger.Push(secondModal);

            Assert.AreSame(secondModal, _ledger.CurrentModal);

            _ledger.Pop(secondModal.Handle);
            Assert.AreSame(firstModal, _ledger.CurrentModal);
        }

        [Test]
        public void CurrentModal_无模态_返回空()
        {
            _ledger.Push(new ProbeWindow("bottom", false));

            Assert.IsNull(_ledger.CurrentModal);
        }

        [Test]
        public void Push_非模态窗不压制下层()
        {
            var bottom = new ProbeWindow("bottom", false);
            var above = new ProbeWindow("above", false);
            _ledger.Push(bottom);
            _ledger.Push(above);

            Assert.IsTrue(bottom.Runtime.Interactable);
        }

        [Test]
        public void Push_模态窗压制下层()
        {
            var bottom = new ProbeWindow("bottom", false);
            var modal = new ProbeWindow("modal", true);
            _ledger.Push(bottom);
            _ledger.Push(modal);

            Assert.IsFalse(bottom.Runtime.Interactable);
            Assert.IsTrue(modal.Runtime.Interactable);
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
