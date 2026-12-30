using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    /// <summary>
    /// 值类型绑定矩阵：绑定更新路径（ObservableProperty → 访问器 → 目标 setter）对基元、string 引用、日期、时间跨度与自定义结构都把值送到目标。
    /// </summary>
    /// <remarks>
    /// 分配断言归 Player 口径的 <c>Tests/Player/Service/UI/Binding/BindingAllocationTests</c>；编辑器字节尺恒读 0，不留辅助通道。
    /// </remarks>
    public sealed class BindingBoxingTests
    {
        /// <summary>
        /// 原名：Update_值类型_值经绑定到达目标
        /// </summary>
        [TestCaseSource(nameof(ValueTypeCases))]
        public void Update_ValueType_ValueReachesTarget(Type type)
        {
            var method = typeof(BindingBoxingTests).GetMethod(nameof(RunMatrix),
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
        /// 值类型矩阵（覆盖基元、string 引用、日期、时间跨度与自定义结构）。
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
        /// 单类型矩阵体：绑定后两次翻转，值都应到达目标。
        /// </summary>
        private static void RunMatrix<T>()
        {
            var property = new ObservableProperty<T>(default);
            var sink = new ValueSink<T>();
            using var context = new BindingContext();
            context.Bind(property, sink, ObservableAccessors<T>.Instance,
                new BindingAccessor<ValueSink<T>, T>(static s => s.Value, static (s, v) => s.Value = v));

            // 按类型显式构造第二个值。
            T second;
            if (typeof(T) == typeof(string))
            {
                second = (T)(object)"x";
            }
            else if (typeof(T) == typeof(bool))
            {
                second = (T)(object)true;
            }
            else if (typeof(T) == typeof(char))
            {
                second = (T)(object)'x';
            }
            else if (typeof(T) == typeof(decimal))
            {
                second = (T)(object)1m;
            }
            else if (typeof(T) == typeof(DateTime))
            {
                second = (T)(object)new DateTime(2026, 1, 1);
            }
            else if (typeof(T) == typeof(TimeSpan))
            {
                second = (T)(object)TimeSpan.FromSeconds(1);
            }
            else if (typeof(T) == typeof(SampleStruct))
            {
                second = (T)(object)new SampleStruct(1f, 2f);
            }
            else
            {
                second = (T)Convert.ChangeType(1, typeof(T));
            }

            property.Value = second;
            Assert.AreEqual(second, sink.Value, "第二个值应经绑定到达目标。");

            property.Value = default;
            Assert.AreEqual(default(T), sink.Value, "回到默认值应经绑定到达目标。");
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

        /// <summary>
        /// 自定义结构样例（两 float 无填充，显式声明可按位比较）。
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
    }
}
