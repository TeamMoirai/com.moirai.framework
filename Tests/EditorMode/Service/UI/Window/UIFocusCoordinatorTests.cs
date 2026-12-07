using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Tests.EditorMode.Window
{
    public sealed class UIFocusCoordinatorTests
    {
        [SetUp]
        public void SetUp()
        {
            _coordinator = new UIFocusCoordinator();
        }

        private UIFocusCoordinator _coordinator;

        [Test]
        public void SetFocus_切换目标_旧目标失焦新目标获焦()
        {
            var first = new ProbeFocusTarget();
            var second = new ProbeFocusTarget();

            _coordinator.SetFocus(first);
            _coordinator.SetFocus(second);

            Assert.AreEqual(1, first.BlurCount);
            Assert.AreEqual(1, first.FocusCount);
            Assert.AreEqual(1, second.FocusCount);
            Assert.AreSame(second, _coordinator.CurrentFocus);
        }

        [Test]
        public void SetFocus_同一目标_不重复回调()
        {
            var target = new ProbeFocusTarget();

            _coordinator.SetFocus(target);
            _coordinator.SetFocus(target);

            Assert.AreEqual(1, target.FocusCount);
            Assert.AreEqual(0, target.BlurCount);
        }

        [Test]
        public void ClearFocus_当前目标失焦()
        {
            var target = new ProbeFocusTarget();
            _coordinator.SetFocus(target);

            _coordinator.ClearFocus();

            Assert.AreEqual(1, target.BlurCount);
            Assert.IsNull(_coordinator.CurrentFocus);
        }

        [Test]
        public void Move_方向有邻位_焦点迁移()
        {
            var left = new ProbeFocusTarget();
            var right = new ProbeFocusTarget();
            left.SetNext(UIInputDirection.Right, right);
            _coordinator.SetFocus(left);

            _coordinator.Move(UIInputDirection.Right);

            Assert.AreSame(right, _coordinator.CurrentFocus);
            Assert.AreEqual(1, left.BlurCount);
            Assert.AreEqual(1, right.FocusCount);
        }

        [Test]
        public void Move_无邻位_保持焦点()
        {
            var target = new ProbeFocusTarget();
            _coordinator.SetFocus(target);

            _coordinator.Move(UIInputDirection.Right);

            Assert.AreSame(target, _coordinator.CurrentFocus);
        }

        [Test]
        public void Move_无焦点_空操作()
        {
            _coordinator.Move(UIInputDirection.Up);

            Assert.IsNull(_coordinator.CurrentFocus);
        }

        [Test]
        public void Move_不可获焦邻位_保持焦点()
        {
            var left = new ProbeFocusTarget();
            var right = new ProbeFocusTarget { IsFocusable = false };
            left.SetNext(UIInputDirection.Right, right);
            _coordinator.SetFocus(left);

            _coordinator.Move(UIInputDirection.Right);

            Assert.AreSame(left, _coordinator.CurrentFocus);
        }

        /// <summary>
        /// 探针焦点目标：记录获焦/失焦次数，方向邻位由用例注入。
        /// </summary>
        private sealed class ProbeFocusTarget : IUIFocusTarget
        {
            private readonly Dictionary<UIInputDirection, IUIFocusTarget> _nexts =
                new Dictionary<UIInputDirection, IUIFocusTarget>();

            public UIWindowHandle OwnerHandle { get; set; }
            public bool IsFocusable { get; set; } = true;

            public int FocusCount { get; private set; }

            public int BlurCount { get; private set; }

            public void OnFocus() => FocusCount++;

            public void OnBlur() => BlurCount++;

            public IUIFocusTarget GetNext(UIInputDirection direction)
            {
                return _nexts.TryGetValue(direction, out var next) ? next : null;
            }

            public void HandleInput(UIInputEvent input)
            {
            }

            public void SetNext(UIInputDirection direction, IUIFocusTarget target)
            {
                _nexts[direction] = target;
            }
        }
    }
}
