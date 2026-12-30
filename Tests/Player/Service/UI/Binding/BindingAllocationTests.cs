using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Tests.Player
{
    /// <summary>
    /// 值类型零装箱矩阵（IL2CPP Player 口径）：绑定更新稳态 0 个 GC.Alloc 事件。
    /// </summary>
    /// <remarks>
    /// 本夹具自行校准量具（见 <see cref="AllocationCapture.CalibrateKnownAllocation"/>），不依赖测试执行顺序；
    /// 采样失效时默认判红阻断门禁，仅显式 AllowSamplingSkip(true) 才可跳过。
    /// </remarks>
    public sealed class BindingAllocationTests
    {
        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            AllocationCapture.CalibrateKnownAllocation();
        }

        /// <summary>
        /// Update_值类型_稳态零分配
        /// </summary>
        [TestCaseSource(nameof(ValueTypeCases))]
        public void Update_ValueTypes_SteadyStateAllocatesZero(Type type)
        {
            var method = typeof(BindingAllocationTests).GetMethod(nameof(RunMatrix),
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var generic = method.MakeGenericMethod(type);
            try
            {
                generic.Invoke(null, null);
            }
            catch (System.Reflection.TargetInvocationException ex)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            }
        }

        /// <summary>
        /// 值类型矩阵。
        /// </summary>
        public static System.Collections.Generic.IEnumerable<Type> ValueTypeCases()
        {
            yield return typeof(bool);
            yield return typeof(byte);
            yield return typeof(char);
            yield return typeof(double);
            yield return typeof(short);
            yield return typeof(int);
            yield return typeof(long);
            yield return typeof(sbyte);
            yield return typeof(float);
            yield return typeof(string);
            yield return typeof(ushort);
            yield return typeof(uint);
            yield return typeof(ulong);
            yield return typeof(decimal);
            yield return typeof(DateTime);
            yield return typeof(TimeSpan);
            yield return typeof(SampleStruct);
        }

        /// <summary>
        /// 单类型矩阵体：GC.Alloc 事件口径稳态 0 分配。
        /// </summary>
        private static void RunMatrix<T>()
        {
            RequirePlayerDomain();
            var property = new ObservableProperty<T>(default);
            var sink = new ValueSink<T>();
            using var context = new BindingContext();
            context.Bind(property, sink, ObservableAccessors<T>.Instance,
                new BindingAccessor<ValueSink<T>, T>(static s => s.Value, static (s, v) => s.Value = v));

            var second = SecondOf<T>();
            var first = default(T);

            var events = AllocationCapture.MeasureManaged("binding-update-" + typeof(T).Name, 200, () =>
            {
                property.Value = second;
                property.Value = first;
            }, null);

            Assert.AreEqual(0, events, $"绑定更新 {typeof(T).Name} 稳态应为 0 个 GC.Alloc 事件。");
        }

        /// <summary>
        /// 「稳态 0 事件」是 IL2CPP Player 口径：编辑器 Mono 域的解释器/JIT 开销必然产出分配事件，
        /// 断言在该域恒红。权威出口是 L3 Run all in Player，编辑器域跑数时显式跳过（有意分流，非掩盖失败）。
        /// </summary>
        private static void RequirePlayerDomain()
        {
            if (UnityEngine.Application.isEditor)
            {
                Assert.Ignore("IL2CPP Player 口径断言：编辑器 Mono 域不跑，权威出口为 L3 Run all in Player。");
            }
        }

        /// <summary>
        /// 按类型构造第二个值（分配发生在测量窗之外）。
        /// </summary>
        /// <typeparam name="T">值类型。</typeparam>
        /// <returns>第二个值。</returns>
        private static T SecondOf<T>()
        {
            if (typeof(T) == typeof(string)) return (T)(object)"x";
            if (typeof(T) == typeof(bool)) return (T)(object)true;
            if (typeof(T) == typeof(char)) return (T)(object)'x';
            if (typeof(T) == typeof(decimal)) return (T)(object)1m;
            if (typeof(T) == typeof(DateTime)) return (T)(object)new DateTime(2026, 1, 1);
            if (typeof(T) == typeof(TimeSpan)) return (T)(object)TimeSpan.FromSeconds(1);
            if (typeof(T) == typeof(SampleStruct)) return (T)(object)new SampleStruct(1f, 2f);
            return (T)Convert.ChangeType(1, typeof(T));
        }

        /// <summary>
        /// 自定义结构样例（两 float 无填充，显式声明可按位比较以保持绑定零装箱基准）。
        /// </summary>
        [BlittableEquatable]
        private readonly struct SampleStruct
        {
            /// <summary>X 分量。</summary>
            public readonly float X;

            /// <summary>Y 分量。</summary>
            public readonly float Y;

            /// <summary>
            /// 构造样例结构。
            /// </summary>
            /// <param name="x">X 分量。</param>
            /// <param name="y">Y 分量。</param>
            public SampleStruct(float x, float y)
            {
                X = x;
                Y = y;
            }
        }

        /// <summary>
        /// 值接收器。
        /// </summary>
        /// <typeparam name="T">值类型。</typeparam>
        private sealed class ValueSink<T>
        {
            /// <summary>当前值。</summary>
            public T Value;
        }
    }
}
