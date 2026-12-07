using System;
using System.Collections.Generic;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// <see cref="SaveDataBackendPolicy"/> 判据单元测试：后端在册与二进制后端的类型标注要求。
    /// </summary>
    /// <remarks>
    /// 样本不挂真实 <see cref="SaveDataAttribute"/>（真实标注的类型会进快照导出器的 TypeCache 扫描面），声明以类型 + 后端直接给出； <br />
    /// 标注探针另以 <see cref="SerializableAttribute"/> 标注验证。
    /// </remarks>
    public class SaveDataBackendBuildValidatorTests
    {
        private const ushort CUSTOM_BACKEND = 1000;
        private const string MESSAGE_PACK_OBJECT = "MessagePack.MessagePackObjectAttribute";
        private const string SERIALIZABLE = "System.SerializableAttribute";

        [Serializable]
        private sealed class MarkedBlock
        {
        }

        private sealed class PlainBlock
        {
        }

        private static SaveDataBackendDeclaration Declares<TBlock>(ushort backendId)
        {
            return new SaveDataBackendDeclaration(typeof(TBlock), backendId);
        }

        private static Func<ushort, bool> Served(params ushort[] backendIds)
        {
            return backendId => Array.IndexOf(backendIds, backendId) >= 0;
        }

        private static Func<Type, string, bool> Annotated(params string[] attributeNames)
        {
            return (type, attributeName) => Array.IndexOf(attributeNames, attributeName) >= 0;
        }

        [Test]
        public void CollectProblems_后端未在册_报出类型与后端且不再追查标注()
        {
            List<string> problems = SaveDataBackendPolicy.CollectProblems(
                new[] { Declares<PlainBlock>(SaveBackendIds.MESSAGE_PACK) }, Served(SaveBackendIds.JSON), Annotated());

            Assert.AreEqual(1, problems.Count, "未在册只报一条");
            StringAssert.Contains(nameof(PlainBlock), problems[0]);
            StringAssert.Contains(SaveBackendIds.DisplayName(SaveBackendIds.MESSAGE_PACK), problems[0]);
        }

        [Test]
        public void CollectProblems_二进制后端在册但缺标注_报缺的标注()
        {
            List<string> problems = SaveDataBackendPolicy.CollectProblems(
                new[] { Declares<PlainBlock>(SaveBackendIds.MESSAGE_PACK) }, Served(SaveBackendIds.MESSAGE_PACK), Annotated());

            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains(MESSAGE_PACK_OBJECT, problems[0]);
        }

        [Test]
        public void CollectProblems_二进制后端在册且带标注_无问题()
        {
            List<string> problems = SaveDataBackendPolicy.CollectProblems(
                new[] { Declares<PlainBlock>(SaveBackendIds.MESSAGE_PACK) }, Served(SaveBackendIds.MESSAGE_PACK), Annotated(MESSAGE_PACK_OBJECT));

            Assert.IsEmpty(problems);
        }

        [Test]
        public void CollectProblems_无标注要求的后端_只查在册()
        {
            ushort[] annotationFreeBackends = { SaveBackendIds.JSON, CUSTOM_BACKEND };

            foreach (ushort backendId in annotationFreeBackends)
            {
                string backendName = SaveBackendIds.DisplayName(backendId);
                Assert.IsEmpty(
                    SaveDataBackendPolicy.CollectProblems(new[] { Declares<PlainBlock>(backendId) }, Served(backendId), Annotated()),
                    backendName + " 在册即通过");
                Assert.AreEqual(
                    1,
                    SaveDataBackendPolicy.CollectProblems(new[] { Declares<PlainBlock>(backendId) }, Served(), Annotated()).Count,
                    backendName + " 未在册照报");
            }
        }

        [Test]
        public void GetRequiredTypeAttribute_三个二进制后端_标注全名对齐各自序列化库()
        {
            Assert.AreEqual("MessagePack.MessagePackObjectAttribute", SaveDataBackendPolicy.GetRequiredTypeAttribute(SaveBackendIds.MESSAGE_PACK));
            Assert.AreEqual("MemoryPack.MemoryPackableAttribute", SaveDataBackendPolicy.GetRequiredTypeAttribute(SaveBackendIds.MEMORY_PACK));
            Assert.AreEqual("ProtoBuf.ProtoContractAttribute", SaveDataBackendPolicy.GetRequiredTypeAttribute(SaveBackendIds.PROTOBUF));
            Assert.IsNull(SaveDataBackendPolicy.GetRequiredTypeAttribute(SaveBackendIds.JSON));
            Assert.IsNull(SaveDataBackendPolicy.GetRequiredTypeAttribute(CUSTOM_BACKEND));
        }

        [Test]
        public void IsTypeAttributeDefined_按全名比对类型自身的标注()
        {
            Assert.IsTrue(SaveDataBackendPolicy.IsTypeAttributeDefined(typeof(MarkedBlock), SERIALIZABLE));
            Assert.IsFalse(SaveDataBackendPolicy.IsTypeAttributeDefined(typeof(PlainBlock), SERIALIZABLE));
            Assert.IsFalse(SaveDataBackendPolicy.IsTypeAttributeDefined(typeof(MarkedBlock), "System.ObsoleteAttribute"));
        }

        [Test]
        public void CollectDeclarations_无标注类型_不出声明()
        {
            Assert.IsEmpty(SaveDataBackendPolicy.CollectDeclarations(new[] { typeof(PlainBlock) }));
        }
    }
}
