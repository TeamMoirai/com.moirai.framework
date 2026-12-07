using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Tests.EditorMode.Window
{
    public sealed class UIWindowStateTests
    {
        [Test]
        public void Transition_Destroyed到Opened_拒绝()
        {
            var state = new UIWindowRuntimeState();
            state.TransitionTo(EUIWindowState.Destroyed);
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                state.TransitionTo(EUIWindowState.Opened));
        }

        [Test]
        public void Transition_Loading到Ready_成功()
        {
            var state = new UIWindowRuntimeState();
            state.TransitionTo(EUIWindowState.Ready);
            Assert.AreEqual(EUIWindowState.Ready, state.State);
        }

        [Test]
        public void 初始状态_为Loading()
        {
            Assert.AreEqual(EUIWindowState.Loading, new UIWindowRuntimeState().State);
        }

        [Test]
        public void 运行期元数据_可读写()
        {
            var state = new UIWindowRuntimeState
            {
                Visible = true,
                Interactable = false,
                Depth = 7,
                Generation = 3
            };

            Assert.IsTrue(state.Visible);
            Assert.IsFalse(state.Interactable);
            Assert.AreEqual(7, state.Depth);
            Assert.AreEqual(3, state.Generation);
        }

        public static System.Collections.Generic.IEnumerable<TestCaseData> AllowedEdges()
        {
            // Loading -> Ready / Failed / Cancelled / Destroyed
            yield return new TestCaseData(EUIWindowState.Loading, EUIWindowState.Ready);
            yield return new TestCaseData(EUIWindowState.Loading, EUIWindowState.Failed);
            yield return new TestCaseData(EUIWindowState.Loading, EUIWindowState.Cancelled);
            yield return new TestCaseData(EUIWindowState.Loading, EUIWindowState.Destroyed);
            // Ready -> Opening / Destroyed / Failed / Cancelled
            yield return new TestCaseData(EUIWindowState.Ready, EUIWindowState.Opening);
            yield return new TestCaseData(EUIWindowState.Ready, EUIWindowState.Destroyed);
            yield return new TestCaseData(EUIWindowState.Ready, EUIWindowState.Failed);
            yield return new TestCaseData(EUIWindowState.Ready, EUIWindowState.Cancelled);
            // Opening -> Opened / Closing / Destroyed / Failed / Cancelled
            yield return new TestCaseData(EUIWindowState.Opening, EUIWindowState.Opened);
            yield return new TestCaseData(EUIWindowState.Opening, EUIWindowState.Closing);
            yield return new TestCaseData(EUIWindowState.Opening, EUIWindowState.Destroyed);
            yield return new TestCaseData(EUIWindowState.Opening, EUIWindowState.Failed);
            yield return new TestCaseData(EUIWindowState.Opening, EUIWindowState.Cancelled);
            // Opened -> Closing / Destroyed / Failed / Cancelled
            yield return new TestCaseData(EUIWindowState.Opened, EUIWindowState.Closing);
            yield return new TestCaseData(EUIWindowState.Opened, EUIWindowState.Destroyed);
            yield return new TestCaseData(EUIWindowState.Opened, EUIWindowState.Failed);
            yield return new TestCaseData(EUIWindowState.Opened, EUIWindowState.Cancelled);
            // Closing -> Parked / Destroyed
            yield return new TestCaseData(EUIWindowState.Closing, EUIWindowState.Parked);
            yield return new TestCaseData(EUIWindowState.Closing, EUIWindowState.Destroyed);
            // Parked -> Opening / Destroyed
            yield return new TestCaseData(EUIWindowState.Parked, EUIWindowState.Opening);
            yield return new TestCaseData(EUIWindowState.Parked, EUIWindowState.Destroyed);
        }

        public static System.Collections.Generic.IEnumerable<TestCaseData> RejectedEdges()
        {
            var allowed = new System.Collections.Generic.HashSet<(EUIWindowState Source, EUIWindowState Target)>();
            foreach (var data in AllowedEdges())
            {
                allowed.Add(((EUIWindowState)data.Arguments[0], (EUIWindowState)data.Arguments[1]));
            }

            var states = new[]
            {
                EUIWindowState.Loading, EUIWindowState.Ready, EUIWindowState.Opening, EUIWindowState.Opened,
                EUIWindowState.Closing, EUIWindowState.Parked, EUIWindowState.Failed, EUIWindowState.Cancelled,
                EUIWindowState.Destroyed
            };

            foreach (var source in states)
            {
                foreach (var target in states)
                {
                    if (allowed.Contains((source, target)))
                    {
                        continue;
                    }

                    yield return new TestCaseData(source, target);
                }
            }
        }

        [TestCaseSource(nameof(AllowedEdges))]
        public void Transition_允许边_迁移成功(EUIWindowState source, EUIWindowState target)
        {
            var state = CreateStateAt(source);
            state.TransitionTo(target);
            Assert.AreEqual(target, state.State);
        }

        [TestCaseSource(nameof(RejectedEdges))]
        public void Transition_拒绝边_抛出UIException(EUIWindowState source, EUIWindowState target)
        {
            var state = CreateStateAt(source);
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() => state.TransitionTo(target));
            Assert.AreEqual(source, state.State, "被拒绝的迁移不得改变当前状态。");
        }

        /// <summary>
        /// 构造一个已处于指定状态的运行期状态：按允许边路径逐跳迁移到达。
        /// </summary>
        private static UIWindowRuntimeState CreateStateAt(EUIWindowState source)
        {
            var state = new UIWindowRuntimeState();
            foreach (var step in PathTo(source))
            {
                state.TransitionTo(step);
            }

            return state;
        }

        /// <summary>
        /// 取从 Loading 到指定状态的允许边路径。
        /// </summary>
        /// <param name="source">目标状态。</param>
        /// <returns>迁移步骤序列。</returns>
        private static System.Collections.Generic.IReadOnlyList<EUIWindowState> PathTo(EUIWindowState source)
        {
            switch (source)
            {
                case EUIWindowState.Loading:
                    return System.Array.Empty<EUIWindowState>();
                case EUIWindowState.Ready:
                case EUIWindowState.Failed:
                case EUIWindowState.Cancelled:
                case EUIWindowState.Destroyed:
                    return new[] { source };
                case EUIWindowState.Opening:
                    return new[] { EUIWindowState.Ready, source };
                case EUIWindowState.Opened:
                    return new[] { EUIWindowState.Ready, EUIWindowState.Opening, source };
                case EUIWindowState.Closing:
                    return new[] { EUIWindowState.Ready, EUIWindowState.Opening, EUIWindowState.Opened, source };
                case EUIWindowState.Parked:
                    return new[]
                    {
                        EUIWindowState.Ready, EUIWindowState.Opening, EUIWindowState.Opened,
                        EUIWindowState.Closing, source
                    };
                default:
                    return System.Array.Empty<EUIWindowState>();
            }
        }
    }
}
