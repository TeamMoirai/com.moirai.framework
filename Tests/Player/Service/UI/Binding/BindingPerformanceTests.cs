using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.Tests.Player
{
    /// <summary>
    /// 绑定更新相对直接 setter 的性能门禁：IL2CPP Player 下 P95 不超过 1.25 倍。
    /// </summary>
    public sealed class BindingPerformanceTests
    {
        /// <summary>性能门禁倍率。</summary>
        private const double RATIO_LIMIT = 1.25;

        /// <summary>采样次数。</summary>
        private const int ITERATIONS = 100000;

        /// <summary>
        /// 绑定更新相对直接写_P95不超过门禁
        /// </summary>
        [Test]
        public void BindingUpdateRelativeToDirectWrite_P95WithinGate()
        {
            var property = new ObservableProperty<string>("a");
            var sink = new ValueSink();
            using var context = new BindingContext();
            context.Bind(property, sink, ObservableAccessors<string>.Instance,
                new BindingAccessor<ValueSink, string>(static s => s.Value, static (s, v) => s.Value = v));

            var value = "b";

            var direct = Benchmark.MeasureP95Ms("direct-setter", ITERATIONS, () => sink.Value = value);
            var bound = Benchmark.MeasureP95Ms("binding-update", ITERATIONS, () => property.Value = value);

            Assert.LessOrEqual(bound, direct * RATIO_LIMIT,
                $"绑定更新 P95 {bound:F6}ms 超过直接写 {direct:F6}ms 的 {RATIO_LIMIT} 倍门禁。");
        }

        /// <summary>
        /// 字符串接收器。
        /// </summary>
        private sealed class ValueSink
        {
            /// <summary>当前值。</summary>
            public string Value;
        }
    }
}
