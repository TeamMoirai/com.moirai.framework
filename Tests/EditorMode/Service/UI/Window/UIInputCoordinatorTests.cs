using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Tests.EditorMode.Window
{
    public sealed class UIInputCoordinatorTests
    {
        [SetUp]
        public void SetUp()
        {
            _focus = new UIFocusCoordinator();
            _target = new ProbeFocusTarget();
        }

        private UIFocusCoordinator _focus;

        private UIInputCoordinatorTests.ProbeFocusTarget _target;

        /// <summary>
        /// 原名：Dispatch_顶层可交互_投递到当前焦点目标
        /// </summary>
        [Test]
        public void Dispatch_TopInteractable_DeliversToFocusedTarget()
        {
            var top = new ProbeWindow("top", false);
            top.Runtime.Interactable = true;
            _target.OwnerHandle = top.Handle;
            _focus.SetFocus(_target);
            var coordinator = new UIInputCoordinator(_focus, () => top);

            coordinator.Dispatch(new UIInputEvent(EUIInputKind.Navigate, UIInputDirection.Up));

            Assert.AreEqual(1, _target.Received.Count);
            Assert.AreEqual(UIInputDirection.Up, _target.Received[0].Direction);
        }

        /// <summary>
        /// 原名：Dispatch_顶层不可交互_不投递
        /// </summary>
        [Test]
        public void Dispatch_TopNotInteractable_DoesNotDeliver()
        {
            var top = new ProbeWindow("top", false);
            top.Runtime.Interactable = false;
            _focus.SetFocus(_target);
            var coordinator = new UIInputCoordinator(_focus, () => top);

            coordinator.Dispatch(new UIInputEvent(EUIInputKind.Submit, UIInputDirection.None));

            Assert.AreEqual(0, _target.Received.Count);
        }

        /// <summary>
        /// 探针焦点目标：记录收到的输入事件。
        /// </summary>
        internal sealed class ProbeFocusTarget : IUIFocusTarget
        {
            public UIWindowHandle OwnerHandle { get; set; }
            public bool IsFocusable => true;

            public List<UIInputEvent> Received { get; } = new List<UIInputEvent>();

            public void OnFocus()
            {
            }

            public void OnBlur()
            {
            }

            public IUIFocusTarget GetNext(UIInputDirection direction) => null;

            public void HandleInput(UIInputEvent input)
            {
                Received.Add(input);
            }
        }
    }
}
