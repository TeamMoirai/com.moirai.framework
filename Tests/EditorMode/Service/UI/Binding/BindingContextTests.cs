using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class BindingContextTests
    {
        [Test]
        public void Dispose_每个订阅恰好退订一次()
        {
            var source = new ObservableProperty<int>(1);
            var context = new BindingContext();

            context.Bind(source, new ProbeTarget(), StaticAccessors.Source, StaticAccessors.Target);
            context.Dispose();
            context.Dispose();

            Assert.AreEqual(0, source.SubscriberCount);
        }

        [Test]
        public void Bind_初始值写入目标()
        {
            var source = new ObservableProperty<int>(5);
            var target = new ProbeTarget();
            using var context = new BindingContext();

            context.Bind(source, target, StaticAccessors.Source, StaticAccessors.Target);

            Assert.AreEqual(5, target.Value);
        }

        [Test]
        public void Bind_源变化_增量写目标()
        {
            var source = new ObservableProperty<int>(1);
            var target = new ProbeTarget();
            using var context = new BindingContext();
            context.Bind(source, target, StaticAccessors.Source, StaticAccessors.Target);

            source.Value = 42;

            Assert.AreEqual(42, target.Value);
        }

        [Test]
        public void Bind_转换器_源目标类型不同_初始与增量转换()
        {
            var source = new ObservableProperty<int>(1);
            var target = new StringTarget();
            using var context = new BindingContext();
            var targetAccessor = new BindingAccessor<StringTarget, string>(
                target => target.Value, (target, value) => target.Value = value);

            context.Bind(source, target, StaticAccessors.Source, targetAccessor,
                new IntToStringConverter());
            Assert.AreEqual("1", target.Value);

            source.Value = 42;
            Assert.AreEqual("42", target.Value);
        }

        [Test]
        public void Bind_等值变化不重复写目标()
        {
            var source = new ObservableProperty<int>(1);
            var target = new ProbeTarget();
            using var context = new BindingContext();
            context.Bind(source, target, StaticAccessors.Source, StaticAccessors.Target);

            source.Value = 1;

            Assert.AreEqual(1, target.WriteCount, "等值去重后目标只应收到初始写。");
        }

        [Test]
        public void BindCommand_初始应用与增量通知()
        {
            var command = new UICommand(() => { });
            var target = new ProbeTarget();
            using var context = new BindingContext();

            context.BindCommand(target, command, (t, canExecute) => t.Write(canExecute ? 1 : 0));

            Assert.AreEqual(1, target.Value, "绑定即应用初始 CanExecute。");
        }

        [Test]
        public void BindCollection_变更转发与退订()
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

        [Test]
        public void Diagnostics_绑定与释放_计数准确()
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

        [Test]
        public void BindingAccessorCache_运行期反射绑定_明确拒绝()
        {
            BindingAccessorCache<CacheProbe, int>.ResetForTests();

            var hit = BindingAccessorCache<CacheProbe, int>.TryGet("Score", out var accessor, out var error);

            Assert.IsFalse(hit);
            Assert.IsFalse(accessor.IsValid);
            Assert.AreEqual(EUIErrorCode.DynamicBindingUnavailable, error);
        }

        [Test]
        public void BindingAccessorCache_显式登记_命中缓存()
        {
            BindingAccessorCache<CacheProbe, int>.ResetForTests();
            BindingAccessorCache<CacheProbe, int>.Register("Score", StaticAccessors.CacheTarget);

            var hit = BindingAccessorCache<CacheProbe, int>.TryGet("Score", out var accessor, out var error);
            var cached = BindingAccessorCache<CacheProbe, int>.TryGet("Score", out var second, out _);

            Assert.IsTrue(hit);
            Assert.IsTrue(cached);
            Assert.AreEqual(EUIErrorCode.None, error);
            Assert.AreEqual(accessor.Get, second.Get);
            Assert.AreEqual(accessor.Set, second.Set);
        }

        [Test]
        public void BindingAccessorCache_未知属性_返回DynamicBindingUnavailable()
        {
            BindingAccessorCache<CacheProbe, int>.ResetForTests();

            var hit = BindingAccessorCache<CacheProbe, int>.TryGet("Missing", out _, out var error);

            Assert.IsFalse(hit);
            Assert.AreEqual(EUIErrorCode.DynamicBindingUnavailable, error);
        }

        [Test]
        public void BindingAccessor_无效访问器_IsValid为假()
        {
            var invalid = default(BindingAccessor<ProbeTarget, int>);

            Assert.IsFalse(invalid.IsValid);
        }

        /// <summary>
        /// 字符串目标探针。
        /// </summary>
        internal sealed class StringTarget
        {
            public string Value { get; set; }
        }

        /// <summary>
        /// 整数到字符串转换探针。
        /// </summary>
        internal sealed class IntToStringConverter : IBindingConverter<int, string>
        {
            public string Convert(int value)
            {
                return value.ToString();
            }

            public int ConvertBack(string value)
            {
                return int.Parse(value);
            }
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

            /// <summary>缓存探针访问器。</summary>
            public static readonly BindingAccessor<CacheProbe, int> CacheTarget =
                new BindingAccessor<CacheProbe, int>(probe => probe.Score, (probe, value) => probe.Score = value);
        }

        /// <summary>
        /// 反射缓存探针类型。
        /// </summary>
        public sealed class CacheProbe
        {
            /// <summary>可读写属性。</summary>
            public int Score { get; set; }
        }
    }
}
