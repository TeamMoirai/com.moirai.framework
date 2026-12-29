using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class BindingContextTests
    {
        /// <summary>
        /// 原名：Dispose_每个订阅恰好退订一次
        /// </summary>
        [Test]
        public void Dispose_EachSubscriptionUnsubscribedOnce()
        {
            var source = new ObservableProperty<int>(1);
            var context = new BindingContext();

            context.Bind(source, new ProbeTarget(), StaticAccessors.Source, StaticAccessors.Target);
            context.Dispose();
            context.Dispose();

            Assert.AreEqual(0, source.SubscriberCount);
        }

        /// <summary>
        /// 原名：Bind_初始值写入目标
        /// </summary>
        [Test]
        public void Bind_InitialValue_WritesTarget()
        {
            var source = new ObservableProperty<int>(5);
            var target = new ProbeTarget();
            using var context = new BindingContext();

            context.Bind(source, target, StaticAccessors.Source, StaticAccessors.Target);

            Assert.AreEqual(5, target.Value);
        }

        /// <summary>
        /// 原名：BindCommand_初始应用与增量通知
        /// </summary>
        [Test]
        public void BindCommand_InitialCanExecute_AppliedToTarget()
        {
            var command = new UICommand(() => { });
            var target = new ProbeTarget();
            using var context = new BindingContext();

            context.BindCommand(target, command, (t, canExecute) => t.Write(canExecute ? 1 : 0));

            Assert.AreEqual(1, target.Value, "绑定即应用初始 CanExecute。");
        }

        /// <summary>
        /// 原名：BindCollection_变更转发与退订
        /// </summary>
        [Test]
        public void BindCollection_ChangeForwardedAndUnsubscribedOnDispose()
        {
            var list = new ObservableList<int>();
            var target = new ProbeTarget();
            using var context = new BindingContext();

            context.BindCollection(target, list, (t, change) => t.Write(t.Value + (change.NewItems?.Count ?? change.OldItems?.Count ?? 0)));

            list.Add(1);
            Assert.AreEqual(1, target.Value);

            context.Dispose();
            list.Add(2);
            Assert.AreEqual(1, target.Value, "退订后不再转发变更。");
        }

        /// <summary>
        /// 原名：Diagnostics_绑定与释放_计数准确
        /// </summary>
        [Test]
        public void Diagnostics_BindAndDispose_CountsAccurate()
        {
            var diagnostics = new UIBindingDiagnostics();
            var source = new ObservableProperty<int>(1);
            var list = new ObservableList<int>();
            var context = new BindingContext(diagnostics);

            context.Bind(source, new ProbeTarget(), StaticAccessors.Source, StaticAccessors.Target);
            context.BindCommand(new ProbeTarget(), new UICommand(() => { }), (target, value) => target.Write(value ? 1 : 0));
            context.BindCollection(new ProbeTarget(), list, (target, change) => target.Write(target.Value + 1));
            list.Add(1);
            Assert.AreEqual(1, diagnostics.PropertyBindCount);
            Assert.AreEqual(1, diagnostics.CommandBindCount);
            Assert.AreEqual(1, diagnostics.CollectionBindCount);
            Assert.AreEqual(1, diagnostics.CollectionChangeCount);

            context.Dispose();
            Assert.AreEqual(3, diagnostics.UnbindCount);
        }

        /// <summary>
        /// 探针目标：记录写入次数与值。
        /// </summary>
        internal sealed class ProbeTarget
        {
            public int Value { get; private set; }

            public int WriteCount { get; private set; }

            public void Write(int value)
            {
                Value = value;
                WriteCount++;
            }
        }

        /// <summary>
        /// 静态访问器夹具。
        /// </summary>
        internal static class StaticAccessors
        {
            /// <summary>源访问器：读属性值。</summary>
            public static readonly BindingAccessor<ObservableProperty<int>, int> Source =
                new BindingAccessor<ObservableProperty<int>, int>(p => p.Value, (p, v) => p.Value = v);

            /// <summary>目标访问器：写探针。</summary>
            public static readonly BindingAccessor<ProbeTarget, int> Target =
                new BindingAccessor<ProbeTarget, int>(t => t.Value, (t, v) => t.Write(v));
        }
    }
}
