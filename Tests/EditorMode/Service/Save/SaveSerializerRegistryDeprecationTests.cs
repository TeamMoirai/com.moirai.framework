using System;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 序列化后端废弃验收（方案 W6.5）：废弃后端保留读取工厂（历史块可读）；新写入 fail-fast；框架占号/KEY_VALUE 不可废弃；跨后端读取能力默认语义。
    /// </summary>
    public class SaveSerializerRegistryDeprecationTests
    {
        /// <summary>废弃语义用自定义后端桩（1002，避开既有用例的 1000/1001）。</summary>
        /// <remarks>非 <c>[Serializable]</c>：避免被 ProviderDropdown 的类型扫描收进生产资产的候选。</remarks>
        private sealed class DeprecateStub : ISaveSerializer
        {
            public ushort BackendId => 1002;
            public byte[] Serialize<T>(T data) => Array.Empty<byte>();
            public T Deserialize<T>(byte[] bytes) => default;
        }

        [TearDown]
        public void TearDown()
        {
            SaveSerializerRegistry.Unregister(1002);
        }

        [Test]
        public void MarkDeprecated_Registered_KeepsSerializerReadable()
        {
            SaveSerializerRegistry.Register(new DeprecateStub());

            SaveSerializerRegistry.MarkDeprecated(1002);

            Assert.IsTrue(SaveSerializerRegistry.IsDeprecated(1002), "废弃状态应生效");
            Assert.IsTrue(SaveSerializerRegistry.TryGet(1002, out _), "废弃后端保留序列化器——历史块仍可读");
        }

        [Test]
        public void MarkDeprecated_NotRegistered_Throws()
        {
            Assert.Throws<GameException>(() => SaveSerializerRegistry.MarkDeprecated(1002));
        }

        [Test]
        public void MarkDeprecated_FrameworkOwned_Throws()
        {
            Assert.Throws<GameException>(() => SaveSerializerRegistry.MarkDeprecated(SaveBackendIds.JSON));
            Assert.Throws<GameException>(() => SaveSerializerRegistry.MarkDeprecated(SaveBackendIds.MESSAGE_PACK));
        }

        [Test]
        public void MarkDeprecated_KeyValue_Throws()
        {
            Assert.Throws<GameException>(() => SaveSerializerRegistry.MarkDeprecated(SaveBackendIds.KEY_VALUE));
        }

        [Test]
        public void Unregister_DeprecatedBackend_ClearsDeprecation()
        {
            SaveSerializerRegistry.Register(new DeprecateStub());
            SaveSerializerRegistry.MarkDeprecated(1002);

            SaveSerializerRegistry.Unregister(1002);

            Assert.IsFalse(SaveSerializerRegistry.IsDeprecated(1002), "注销应连废弃状态一并清除");
        }

        [Test]
        public void EnsureNotDeprecated_LiveBackend_Passes()
        {
            SaveSerializerRegistry.Register(new DeprecateStub());
            Assert.DoesNotThrow(() => SaveSerializerRegistry.EnsureNotDeprecated(1002, "SaveBlockCore"));
        }

        [Test]
        public void EnsureNotDeprecated_DeprecatedBackend_Throws()
        {
            SaveSerializerRegistry.Register(new DeprecateStub());
            SaveSerializerRegistry.MarkDeprecated(1002);

            Assert.Throws<GameException>(() => SaveSerializerRegistry.EnsureNotDeprecated(1002, "SaveBlockCore"));
        }

        [Test]
        public void CanRead_DefaultSerializer_OwnsOnlyItsBackend()
        {
            ISaveSerializer stub = new DeprecateStub();
            Assert.IsTrue(stub.CanRead(1002), "默认实现只认自身后端");
            Assert.IsFalse(stub.CanRead(1001), "默认实现不认其它后端");
        }
    }
}
