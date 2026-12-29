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

        /// <summary>
        /// 原名：SetFocus_切换目标_旧目标失焦新目标获焦
        /// </summary>
        [Test]
        public void SetFocus_SwitchTarget_BlursOldAndFocusesNew()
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

        /// <summary>
        /// 原名：Move_方向有邻位_焦点迁移
        /// </summary>
        [Test]
        public void Move_WithNeighborInDirection_MovesFocus()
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
