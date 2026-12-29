using System;
using System.Collections.Generic;
using System.Text;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 序列化后端契约套件：以 <see cref="BackendContractScanner"/> 遍历框架内全部 <see cref="ISaveSerializer"/> 实现，逐实现跑同一组契约用例。
    /// </summary>
    /// <remarks>
    /// 契约数据形状 = Unity 序列化兼容面的 <c>[Serializable]</c> POCO（框架默认后端能力面）；byte[]/字典等超出该面数据形状的语义由各后端专项自测。 <br />
    /// 新插件后端接入：实现 <see cref="ISaveSerializer"/> 落在 <c>Moirai.</c> 命名空间即被扫描收入，无需改本套件。
    /// </remarks>
    public class SaveSerializerContractTests
    {
        /// <summary>
        /// 契约往返用数据块（JsonUtility 兼容面）。
        /// </summary>
        [Serializable]
        internal class ContractPoco
        {
            public int IntValue;
            public float FloatValue;
            public bool BoolValue;
            public string StringValue;
            public List<string> Tags;
            public Nested Inner;

            [Serializable]
            internal class Nested
            {
                public string Name;
                public int Depth;
            }
        }

        private static IEnumerable<TestCaseData> SerializerCases()
        {
            foreach (ISaveSerializer serializer in BackendContractScanner.ScanSerializers())
            {
                yield return new TestCaseData(serializer).SetName($"SerializerContract_{serializer.GetType().Name}");
            }
        }

        /// <summary>
        /// 往返_基础POCO_字段一致
        /// </summary>
        [Test, TestCaseSource(nameof(SerializerCases))]
        public void RoundTrip_BasicPoco_FieldsPreserved(ISaveSerializer serializer)
        {
            var poco = new ContractPoco
            {
                IntValue = 42,
                FloatValue = 3.5f,
                BoolValue = true,
                StringValue = "gold",
                Tags = new List<string> { "a", "b" },
                Inner = new ContractPoco.Nested { Name = "root", Depth = 2 },
            };

            ContractPoco loaded = serializer.Deserialize<ContractPoco>(serializer.Serialize(poco));

            Assert.AreEqual(42, loaded.IntValue);
            Assert.AreEqual(3.5f, loaded.FloatValue);
            Assert.IsTrue(loaded.BoolValue);
            Assert.AreEqual("gold", loaded.StringValue);
            Assert.AreEqual(2, loaded.Tags.Count);
            Assert.AreEqual("root", loaded.Inner.Name);
            Assert.AreEqual(2, loaded.Inner.Depth);
        }
        /// <summary>
        /// 往返_边界字符串_空串与64KB
        /// </summary>
        [Test, TestCaseSource(nameof(SerializerCases))]
        public void RoundTrip_BoundaryStrings_EmptyAnd64KB(ISaveSerializer serializer)
        {
            var empty = new ContractPoco { StringValue = string.Empty };
            Assert.AreEqual(string.Empty, serializer.Deserialize<ContractPoco>(serializer.Serialize(empty)).StringValue,
                "空串必须无损往返（不得折叠为 null 或默认值）");

            var large = new ContractPoco { StringValue = new string('x', 64 * 1024) };
            Assert.AreEqual(64 * 1024, serializer.Deserialize<ContractPoco>(serializer.Serialize(large)).StringValue.Length,
                "64KB 边界长度必须无损往返");
        }
        /// <summary>
        /// 反序列化_垃圾字节_明确失败不静默
        /// </summary>
        [Test, TestCaseSource(nameof(SerializerCases))]
        public void Deserialize_GarbageBytes_FailsExplicitlyNeverSilent(ISaveSerializer serializer)
        {
            byte[] garbage = Encoding.UTF8.GetBytes("\u0001\u0002not-a-payload\u0003");

            Assert.Catch(() => serializer.Deserialize<ContractPoco>(garbage),
                "垃圾字节必须抛出明确异常（不得静默返回损坏数据）");
        }

        /// <summary>
        /// BackendId_框架保留区_经注册表可取回
        /// </summary>
        [Test, TestCaseSource(nameof(SerializerCases))]
        public void BackendId_FrameworkReservedRange_ResolvableFromRegistry(ISaveSerializer serializer)
        {
            Assert.LessOrEqual(serializer.BackendId, SaveBackendIds.RESERVED_MAX,
                "后端标识必须落在框架保留区（0..255，一经发行不得重排）内");

            bool found = SaveSerializerRegistry.TryGet(serializer.BackendId, out ISaveSerializer registered);
            Assert.IsTrue(found, "内建/插件实现经 [RegisterSerializer] 注册后必须可经注册表取回");
            Assert.IsInstanceOf(serializer.GetType(), registered, "注册表取回实例须与本实现同类型");
        }
    }
}
