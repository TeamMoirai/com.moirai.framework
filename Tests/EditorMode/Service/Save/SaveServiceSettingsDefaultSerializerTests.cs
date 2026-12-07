using System;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 默认序列化后端用例：设置上直选的引用实例即读写主；引用为 null 时明确失败，不再按类型名解析或回退 JSON。
    /// </summary>
    public class SaveServiceSettingsDefaultSerializerTests
    {
        /// <summary>测试专用后端 ID（框架保留区之外）。</summary>
        private const ushort TestBackend = 1100;

        /// <summary>
        /// 测试专用序列化器（无 <c>[Serializable]</c>，不进 ProviderDropdown 候选）。
        /// </summary>
        private sealed class TestBackendSerializer : ISaveSerializer
        {
            public ushort BackendId => TestBackend;

            public byte[] Serialize<T>(T data)
            {
                return Array.Empty<byte>();
            }

            public T Deserialize<T>(byte[] bytes)
            {
                return default;
            }
        }

        private ISaveSerializer _previous;

        [SetUp]
        public void SetUp()
        {
            _previous = SaveServiceSettings.Instance.m_DefaultSerializer;
        }

        [TearDown]
        public void TearDown()
        {
            SaveServiceSettings.Instance.m_DefaultSerializer = _previous;
            SaveSerializerRegistry.Unregister(TestBackend);
        }

        [Test]
        public void DefaultSerializer_ReturnsTheExactSerializedReferenceInstance()
        {
            var expected = new TestBackendSerializer();
            SaveServiceSettings.Instance.m_DefaultSerializer = expected;

            Assert.AreSame(expected, SaveServiceSettings.DefaultSerializer, "默认后端直接取设置持有的引用，不再解析类型名");
            Assert.AreEqual(TestBackend, SaveServiceSettings.DefaultBackend);
        }

        [Test]
        public void DefaultSerializer_NullReference_FailsFastWithFieldHint()
        {
            SaveServiceSettings.Instance.m_DefaultSerializer = null;

            GameException error = Assert.Throws<GameException>(
                () => SaveServiceSettings.DefaultBackend.ToString());
            StringAssert.Contains("m_DefaultSerializer", error.Message, "异常要指出配置资产与字段路径");
        }

        [Test]
        public void DefaultBackend_RegistryServesConfiguredType()
        {
            ISaveSerializer configured = SaveServiceSettings.DefaultSerializer;
            Assert.IsNotNull(configured, "前置：默认后端引用非 null");

            Assert.IsTrue(SaveSerializerRegistry.TryGet(configured.BackendId, out ISaveSerializer serving),
                "落盘 ID 必须在注册表有主，否则块写得出读不回");
            Assert.AreEqual(configured.GetType(), serving.GetType());
        }

        [Test]
        public void DefaultSerializer_ConfiguredCustomType_BecomesIdOwner()
        {
            SaveSerializerRegistry.Unregister(TestBackend);
            Assert.IsFalse(SaveSerializerRegistry.TryGet(TestBackend, out _), "前置：该 ID 未被登记");

            var serializer = new TestBackendSerializer();
            SaveServiceSettings.Instance.m_DefaultSerializer = serializer;

            Assert.AreSame(serializer, SaveServiceSettings.DefaultSerializer);
            Assert.AreSame(serializer, SaveSerializerRegistry.GetRequired(TestBackend),
                "配置的实例必须自己成为该 ID 的读写主");
        }
    }
}
