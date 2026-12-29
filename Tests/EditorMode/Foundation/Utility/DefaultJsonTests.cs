using System;
using System.Collections.Generic;
using System.Linq;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    public class DefaultJsonTests
    {
        #region 辅助类型 [HELPER TYPES]

        private enum TestEnum
        {
            None = 0,
            First = 1,
            Second = 2
        }

        [System.Serializable]
        private class SimpleClass
        {
            public string name;
            public int age;
            public bool active;
        }

        [System.Serializable]
        private class AllPrimitivesClass
        {
            public bool boolVal;
            public byte byteVal;
            public sbyte sbyteVal;
            public short shortVal;
            public ushort ushortVal;
            public int intVal;
            public uint uintVal;
            public long longVal;
            public ulong ulongVal;
            public float floatVal;
            public double doubleVal;
            public decimal decimalVal;
            public char charVal;
            public string stringVal;
        }

        [System.Serializable]
        private class NestedClass
        {
            public string label;
            public SimpleClass child;
        }

        [System.Serializable]
        private class CollectionClass
        {
            public List<int> intList;
            public List<string> stringList;
            public string[] stringArray;
            public int[] intArray;
            public Dictionary<string, int> dictSI;
            public Dictionary<int, string> dictIS;
            public Dictionary<string, SimpleClass> dictSObj;
        }

        [System.Serializable]
        private class EnumClass
        {
            public TestEnum enumVal;
            public TestEnum enumVal2;
        }

        [System.Serializable]
        private class NullableClass
        {
            public int? nullableInt;
            public bool? nullableBool;
        }

        #endregion

        [SetUp]
        public void SetUp()
        {
            MemoryPool.ClearAll();
        }

        [TearDown]
        public void TearDown()
        {
            MemoryPool.ClearAll();
        }

        #region 基础类型测试 [PRIMITIVE TYPES]










        #endregion

        #region 数值类型测试 [NUMERIC TYPES]

        [Test]
        public void AllPrimitives_RoundTrip()
        {
            var obj = new AllPrimitivesClass
            {
                boolVal = true,
                byteVal = 255,
                sbyteVal = -128,
                shortVal = 32767,
                ushortVal = 65535,
                intVal = 2147483647,
                uintVal = 4294967295,
                longVal = 9223372036854775807,
                ulongVal = 18446744073709551615,
                floatVal = 3.14f,
                doubleVal = 2.718281828459045,
                decimalVal = 123.456m,
                charVal = 'A',
                stringVal = "test"
            };

            string json = DefaultJson.ToJson(obj);
            var result = DefaultJson.FromJson<AllPrimitivesClass>(json);

            Assert.AreEqual(true, result.boolVal);
            Assert.AreEqual(255, result.byteVal);
            Assert.AreEqual(-128, result.sbyteVal);
            Assert.AreEqual(32767, result.shortVal);
            Assert.AreEqual(65535, result.ushortVal);
            Assert.AreEqual(2147483647, result.intVal);
            Assert.AreEqual(4294967295, result.uintVal);
            Assert.AreEqual(9223372036854775807, result.longVal);
            Assert.AreEqual(18446744073709551615, result.ulongVal);
            Assert.AreEqual(3.14f, result.floatVal, 0.001f);
            Assert.AreEqual(2.718281828459045, result.doubleVal, 0.000001);
            Assert.AreEqual(123.456m, result.decimalVal);
            Assert.AreEqual('A', result.charVal);
            Assert.AreEqual("test", result.stringVal);
        }






        #endregion

        #region 枚举类型测试 [ENUM TYPES]

        [Test]
        public void Enum_RoundTrip()
        {
            var obj = new EnumClass { enumVal = TestEnum.Second, enumVal2 = TestEnum.None };
            string json = DefaultJson.ToJson(obj);
            var result = DefaultJson.FromJson<EnumClass>(json);
            Assert.AreEqual(TestEnum.Second, result.enumVal);
            Assert.AreEqual(TestEnum.None, result.enumVal2);
        }


        #endregion

        #region 集合类型测试 [COLLECTION TYPES]

        [Test]
        public void List_Int_RoundTrip()
        {
            var obj = new CollectionClass { intList = new List<int> { 1, 2, 3, 4, 5 } };
            string json = DefaultJson.ToJson(obj);
            var result = DefaultJson.FromJson<CollectionClass>(json);
            Assert.IsNotNull(result.intList);
            Assert.AreEqual(5, result.intList.Count);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, result.intList);
        }






        [Test]
        public void Dictionary_StringInt_RoundTrip()
        {
            var obj = new CollectionClass
            {
                dictSI = new Dictionary<string, int> { { "a", 1 }, { "b", 2 }, { "c", 3 } }
            };
            string json = DefaultJson.ToJson(obj);
            var result = DefaultJson.FromJson<CollectionClass>(json);
            Assert.IsNotNull(result.dictSI);
            Assert.AreEqual(3, result.dictSI.Count);
            Assert.AreEqual(1, result.dictSI["a"]);
            Assert.AreEqual(2, result.dictSI["b"]);
            Assert.AreEqual(3, result.dictSI["c"]);
        }




        #endregion

        #region 嵌套对象测试 [NESTED OBJECTS]

        [Test]
        public void NestedObject_RoundTrip()
        {
            var obj = new NestedClass
            {
                label = "parent",
                child = new SimpleClass { name = "child", age = 10, active = false }
            };
            string json = DefaultJson.ToJson(obj);
            var result = DefaultJson.FromJson<NestedClass>(json);
            Assert.AreEqual("parent", result.label);
            Assert.IsNotNull(result.child);
            Assert.AreEqual("child", result.child.name);
            Assert.AreEqual(10, result.child.age);
            Assert.AreEqual(false, result.child.active);
        }



        #endregion

        #region Null 处理测试 [NULL HANDLING]

        [Test]
        public void Null_String_RemovedWhenRemoveNulls()
        {
            var obj = new SimpleClass { name = null, age = 5, active = true };
            string json = DefaultJson.ToJson(obj, removeNulls: true);
            Assert.IsFalse(json.Contains("name"));
            Assert.IsTrue(json.Contains("5"));
        }



        #endregion

        #region FromJSONOverwrite 测试 [OVERWRITE]



        [Test]
        public void Overwrite_PartialFields()
        {
            var obj = new SimpleClass { name = "old", age = 1, active = false };
            DefaultJson.FromJsonOverwrite(obj, "{\"age\":42}");
            Assert.AreEqual("old", obj.name);
            Assert.AreEqual(42, obj.age);
            Assert.AreEqual(false, obj.active);
        }

        #endregion

        #region Readable 模式测试 [READABLE MODE]



        #endregion

        #region MemoryPool 复用测试 [POOL REUSE]

        [Test]
        public void Pool_Reuses_DeserializationObject()
        {
            var obj = new SimpleClass { name = "a", age = 1, active = true };
            string json = DefaultJson.ToJson(obj);

            var r1 = DefaultJson.FromJson<SimpleClass>(json);
            var r2 = DefaultJson.FromJson<SimpleClass>(json);

            Assert.AreEqual("a", r1.name);
            Assert.AreEqual("a", r2.name);
        }



        #endregion

        #region Type 非泛型测试 [NON-GENERIC TYPE]


        #endregion

        #region 商业化加固测试 [COMMERCIAL HARDENING]

        [System.Serializable]
        private class KnownTypesClass
        {
            public DateTime dateTime;
            public Guid guid;
            public TimeSpan timeSpan;
            public DateTimeOffset dateTimeOffset;
        }

        [System.Serializable]
        private class SelfReferenceClass
        {
            public string id;
            public SelfReferenceClass child;
        }

        // ===== 区域设置（序列化/解析两端必须区域性固定） =====


        // ===== 截断/畸形输入（必须显式抛错，绝不静默丢数据） =====

        [Test]
        public void Truncated_List_Throws()
        {
            Assert.Throws<Moirai.Atropos.GameException>(() => DefaultJson.FromJson<List<int>>("[1"));
        }




        // ===== 未知字段（前向/后向兼容，默认忽略） =====


        // ===== 根原始类型（对称支持） =====




        // ===== 已知系统类型（DateTime 等不再静默丢失） =====


        // ===== 非有限浮点（NaN/Infinity 字面量往返） =====


        // ===== 标准字典格式（对象格式输出 + legacy 格式兼容读取） =====


        [Test]
        public void Dictionary_LegacyEntryArrayFormat_StillReadable()
        {
            // 旧版本存档格式：[{"key":..,"value":..}]
            var dict = DefaultJson.FromJson<Dictionary<string, int>>("[{\"key\":\"a\",\"value\":1},{\"key\":\"b\",\"value\":2}]");
            Assert.AreEqual(2, dict.Count);
            Assert.AreEqual(1, dict["a"]);
            Assert.AreEqual(2, dict["b"]);
        }



        // ===== 引用环（对齐 Newtonsoft ReferenceLoopHandling.Ignore：跳过成环成员，不抛错） =====

        [Test]
        public void ReferenceLoop_SelfReference_MemberSkipped()
        {
            var root = new SelfReferenceClass { id = "root" };
            root.child = root; // 自引用
            string json = DefaultJson.ToJson(root);
            Assert.AreEqual("{\"id\":\"root\"}", json, "自引用成员应被跳过而非抛错/递归: " + json);
        }







        /// <summary>
        /// 自定义结构体：含只读计算属性（模拟 Vector3.normalized 假环场景）。
        /// </summary>
        [System.Serializable]
        private struct CustomPoint
        {
            public int X;
            public int Y;
            public string Label;

            public double Length => System.Math.Sqrt(X * X + Y * Y); // 只读计算属性
        }


        // ===== 精度与转义 =====






        // ===== 整数溢出防护（先乘后查回绕漏洞回归） =====

        [Test]
        public void IntegerOverflow_ULongMaxPlusOne_Rejected()
        {
            // 18446744073709551616 = ulong.MaxValue + 1：无符号回绕会变成 0——必须报错而非静默接受
            Assert.Throws<Moirai.Atropos.GameException>(() =>
                DefaultJson.FromJson<ulong>("18446744073709551616"));
            Assert.Throws<Moirai.Atropos.GameException>(() =>
                DefaultJson.FromJson<ulong>(System.Text.Encoding.UTF8.GetBytes("18446744073709551616")));
        }


        [Test]
        public void IntegerOverflow_LongBoundary_ExactValuesAccepted()
        {
            // 边界值本身必须精确通过（修复不得误伤）
            Assert.AreEqual(long.MaxValue, DefaultJson.FromJson<long>("9223372036854775807"));
            Assert.AreEqual(long.MinValue, DefaultJson.FromJson<long>("-9223372036854775808"));
            Assert.AreEqual(ulong.MaxValue, DefaultJson.FromJson<ulong>("18446744073709551615"));

            Assert.AreEqual(long.MaxValue, DefaultJson.FromJson<long>(System.Text.Encoding.UTF8.GetBytes("9223372036854775807")));
            Assert.AreEqual(long.MinValue, DefaultJson.FromJson<long>(System.Text.Encoding.UTF8.GetBytes("-9223372036854775808")));
            Assert.AreEqual(ulong.MaxValue, DefaultJson.FromJson<ulong>(System.Text.Encoding.UTF8.GetBytes("18446744073709551615")));

            // 边界 +1 必须拒绝
            Assert.Throws<Moirai.Atropos.GameException>(() =>
                DefaultJson.FromJson<long>("9223372036854775808"));
            Assert.Throws<Moirai.Atropos.GameException>(() =>
                DefaultJson.FromJson<long>(System.Text.Encoding.UTF8.GetBytes("9223372036854775808")));
        }

        // ===== FromJsonOverwrite 对 legacy 字典格式的支持 =====




        // ===== string 路径类型化数组快路径（B1 回归：消除 List<object> 装箱） =====


        // ===== 枚举数组快路径（B2 回归） =====



        // ===== 枚举数组空白字符边缘用例（复审 #1：验证 ParseEnumArray 循环顶部 SkipWhitespace） =====




        // ===== 枚举字符串路径双重包装回归（复审：ParseValue 已返回枚举实例，不得再 Enum.ToObject） =====

        [System.Flags]
        private enum FlagsEnum { None = 0, Read = 1, Write = 2, Execute = 4 }


        // ===== 空输入精确报错 =====

        [Test]
        public void EmptyInput_ThrowsPreciseError()
        {
            var ex1 = Assert.Throws<Moirai.Atropos.GameException>(() => DefaultJson.FromJson<SimpleClass>(""));
            StringAssert.Contains("empty", ex1.Message);

            var ex2 = Assert.Throws<Moirai.Atropos.GameException>(() => DefaultJson.FromJson<SimpleClass>(new byte[0]));
            StringAssert.Contains("empty", ex2.Message);

            var ex3 = Assert.Throws<Moirai.Atropos.GameException>(() => DefaultJson.FromJson<SimpleClass>(new byte[] { 0xEF, 0xBB, 0xBF }));
            StringAssert.Contains("empty", ex3.Message);
        }

        // ===== List<string> 快路径回归 =====


        // ===== 回调顺序：基类先行（复审：派生类回调可能依赖基类状态就绪） =====

        [System.Serializable]
        private class CallbackBase
        {
            public int baseRanAt = -1;
            public int derivedRanAt = -1;
            [Moirai.Atropos.JsonAfterDeserialization]
            private void OnBaseDeserialized() => Record("base");
            protected virtual void Record(string who) { }
        }

        [System.Serializable]
        private class CallbackDerived : CallbackBase
        {
            private int _counter;
            [Moirai.Atropos.JsonAfterDeserialization]
            private void OnDerivedDeserialized() => Record("derived");
            protected override void Record(string who)
            {
                _counter++;
                if (who == "base") baseRanAt = _counter;
                else derivedRanAt = _counter;
            }
        }



        // ===== 属性序列化契约（对齐原实现：默认读写兼备，往返对称） =====

        [System.Serializable]
        private class ReadOnlyPropsClass
        {
            public int width = 10;
            public int height = 5;

            // 只读计算属性：按契约排除（无 setter 不可往返，且计算属性每次求值可能产生新副本）
            public int Area => width * height;

            // 读写属性：正常序列化
            public string Label { get; set; }
        }

        [Test]
        public void PropertyContract_ReadOnlyExcluded_WritableIncluded()
        {
            var obj = new ReadOnlyPropsClass { Label = "rect" };
            string json = DefaultJson.ToJson(obj);
            Assert.IsFalse(json.Contains("\"Area\""), "get-only 计算属性不得序列化: " + json);
            Assert.IsTrue(json.Contains("\"Label\":\"rect\""), "读写属性必须序列化: " + json);
        }


        #endregion

        #region 字节通路测试 [BYTE PATH]

        [Test]
        public void Bytes_EquivalentToEncodedString()
        {
            var obj = new CollectionClass
            {
                intList = new List<int> { 1, 2, 3 },
                dictSI = new Dictionary<string, int> { { "a", 1 } },
                stringArray = new[] { "x", "y" }
            };
            string jsonStr = DefaultJson.ToJson(obj);
            byte[] jsonBytes = DefaultJson.ToJsonBytes(obj);
            Assert.AreEqual(jsonStr, System.Text.Encoding.UTF8.GetString(jsonBytes), "字节输出必须与 string 输出 UTF8 编码逐字节等价");
        }





        [Test]
        public void Bytes_TypedArrays_RoundTrip()
        {
            var obj = new CollectionClass
            {
                intArray = new[] { int.MinValue, -1, 0, 1, int.MaxValue },
                stringArray = new[] { "a", "你好", null, "" }
            };
            byte[] bytes = DefaultJson.ToJsonBytes(obj, removeNulls: false);
            var result = DefaultJson.FromJson<CollectionClass>(bytes);
            CollectionAssert.AreEqual(new[] { int.MinValue, -1, 0, 1, int.MaxValue }, result.intArray);
            CollectionAssert.AreEqual(new[] { "a", "你好", null, "" }, result.stringArray);
        }












        [Test]
        public void Facade_Bytes_RoundTrip()
        {
            // 外观字节 API：DefaultJsonSerializer 实现了 IJsonBufferCapability（当前默认 handler 即为此）
            var payload = new Dictionary<string, int> { { "gold", 100 }, { "level", 3 } };
            byte[] bytes = Moirai.Atropos.JsonUtility.ToJsonBytes(payload);
            var back = Moirai.Atropos.JsonUtility.ToObject<Dictionary<string, int>>(bytes);
            Assert.AreEqual(100, back["gold"]);
            Assert.AreEqual(3, back["level"]);
        }

        // ===== 值类型结构体与计算属性（Vector3.normalized 假环场景） =====

        [Test]
        public void ValueTypeStruct_Vector3_RoundTrip()
        {
            var v = new UnityEngine.Vector3(1.5f, -2.25f, 3.75f);
            string json = DefaultJson.ToJson(v);
            Assert.AreEqual("{\"x\":1.5,\"y\":-2.25,\"z\":3.75}", json, "结构体按对象序列化且不含计算属性: " + json);
            var back = DefaultJson.FromJson<UnityEngine.Vector3>(json);
            Assert.AreEqual(1.5f, back.x);
            Assert.AreEqual(-2.25f, back.y);
            Assert.AreEqual(3.75f, back.z);
        }


        [System.Serializable]
        private class HolderWithStruct
        {
            public UnityEngine.Vector3 offset;
            public string name;
        }




        [Test]
        public void CustomStruct_ObjectParse_RoundTrip()
        {
            var s = new CustomPoint { X = 7, Y = -8, Label = "pt" };
            string json = DefaultJson.ToJson(s);
            var back = DefaultJson.FromJson<CustomPoint>(json);
            Assert.AreEqual(7, back.X);
            Assert.AreEqual(-8, back.Y);
            Assert.AreEqual("pt", back.Label);
        }


        #endregion

        #region 成员类型允许列表测试 [MEMBER TYPE ALLOW-LIST]

        private delegate void TestSimpleEvent();

        private interface IShapeLike
        {
            int Value { get; set; }
        }

        private sealed class ShapeLike : IShapeLike
        {
            public int Value { get; set; }
        }

        private abstract class AbsLike
        {
            public int a;
        }

        private sealed class AbsChild : AbsLike
        {
            public int b;
        }

        private struct UserPoint
        {
            public int x;
            public int y;
        }

        [System.Serializable]
        private class AllowListClass
        {
            public int marker;
            public TestSimpleEvent onDel;
            public System.Action onAct;
            public UnityEngine.Events.UnityEvent<int> onUnityGeneric;
            public IShapeLike iface;
            public AbsLike abs;
            public System.Text.StringBuilder sb;
            public System.Collections.Generic.LinkedList<string> linked;
            public System.Type typeRef;
        }

        [System.Serializable]
        private class AllowListControls
        {
            public int marker;
            public UserPoint point;
            public UnityEngine.Vector3 pos;
            public System.Collections.Generic.List<int> list;
            public System.Collections.Generic.Dictionary<string, int> dict;
            public System.Collections.Generic.List<UnityEngine.Vector3> listVec;
        }

        [System.Serializable]
        private class MemberlessClass
        {
        }

        [Test]
        public void Delegate_NonNull_SkippedWithoutThrow()
        {
            var obj = new AllowListClass { marker = 7, onDel = () => { }, onAct = () => { } };
            string json = DefaultJson.ToJson(obj);
            Assert.IsFalse(json.Contains("onDel"), "委托成员不得写入 JSON: " + json);
            Assert.IsFalse(json.Contains("onAct"), "委托成员不得写入 JSON: " + json);
            Assert.IsTrue(json.Contains("marker"), "同级数据字段必须照常序列化: " + json);
        }




        [Test]
        public void AllowList_SkippedMembers_RoundTripKeepsData()
        {
            var obj = new AllowListClass { marker = 42, onDel = () => { }, sb = new System.Text.StringBuilder("x") };
            var result = DefaultJson.FromJson<AllowListClass>(DefaultJson.ToJson(obj));
            Assert.AreEqual(42, result.marker, "被排除的成员不得影响其余数据的往返");
            Assert.IsNull(result.onDel, "委托不入库，还原后应为空");
        }


        [System.Serializable]
        private class CollectionHolder
        {
            public int marker;
            public HashSet<int> set;
            public Queue<string> queue;
            public Stack<int> stack;
            public LinkedList<string> linked;
            public ISet<int> ifaceSet;
            public IList<int> ifaceList;
            public IReadOnlyCollection<int> readOnlyView;
        }

        [System.Serializable]
        private class MultiDimensionalHolder
        {
            public int marker;
            public int[,] matrix;
        }



        [Test]
        public void MemberlessType_StillThrows()
        {
            Assert.Throws<Moirai.Atropos.GameException>(() => DefaultJson.ToJson(new MemberlessClass()));
        }

        #endregion
    }
}
