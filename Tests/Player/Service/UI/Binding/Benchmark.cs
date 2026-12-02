using System;
using System.Diagnostics;
using NUnit.Framework;

namespace Moirai.Atropos.UI.Tests.Player
{
    /// <summary>
    /// 最小基准台：逐次采样取百分位。
    /// </summary>
    internal static class Benchmark
    {
        /// <summary>
        /// 测量动作单次耗时的 P95（毫秒）：预热一次后逐次计时采样。
        /// </summary>
        /// <param name="name">基准名。</param>
        /// <param name="iterations">采样次数。</param>
        /// <param name="action">被测动作。</param>
        /// <returns>P95 毫秒。</returns>
        public static double MeasureP95Ms(string name, int iterations, Action action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            if (iterations < 1)
            {
                iterations = 1;
            }

            action();

            var samples = new double[iterations];
            var clock = new Stopwatch();
            for (var i = 0; i < iterations; i++)
            {
                clock.Restart();
                action();
                clock.Stop();
                samples[i] = clock.Elapsed.TotalMilliseconds;
            }

            Array.Sort(samples);
            var index = Math.Min(iterations - 1, (int)Math.Ceiling(iterations * 0.95) - 1);
            var p95 = samples[index];
            TestContext.WriteLine($"BENCH,{name},{iterations},p95={p95:F6}ms");
            return p95;
        }
    }
}
