using System;
using System.Collections.Generic;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 存档序列化后端在玩家运行时的取用与往返：注册表由源生成的模块初始化器填充，经它取到的每个后端都必须能往返一份数据。
    /// </summary>
    /// <remarks>
    /// 后端清单按产品程序集里的 <see cref="ISaveSerializer"/> 实现扫描（排除测试程序集）；编辑器 PlayMode 同样执行，IL2CPP 下的结论以玩家运行的报告为准。
    /// </remarks>
    [TestFixture]
    public sealed class SaveBackendRoundtripTests
    {
        /// <summary>
        /// 往返载荷。
        /// </summary>
        [Serializable]
        private sealed class Payload
        {
            public int Count;
            public string Label;
            public long Stamp;
        }

        public static IEnumerable<TestCaseData> SerializerTypes()
        {
            foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string assemblyName = assembly.GetName().Name;
                if (!assemblyName.StartsWith("Moirai", StringComparison.Ordinal) || assemblyName.Contains(".Tests"))
                {
                    continue;
                }

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (System.Reflection.ReflectionTypeLoadException)
                {
                    continue;
                }

                foreach (Type type in types)
                {
                    if (!type.IsAbstract && typeof(ISaveSerializer).IsAssignableFrom(type))
                    {
                        yield return new TestCaseData(type);
                    }
                }
            }
        }

        [TestCaseSource(nameof(SerializerTypes))]
        public void RegisteredBackend_FetchedFromRegistry_RoundtripsPayload(Type serializerType)
        {
            var declared = (ISaveSerializer)Activator.CreateInstance(serializerType, true);
            ISaveSerializer registered = SaveSerializerRegistry.GetRequired(declared.BackendId);

            Assert.AreEqual(serializerType, registered.GetType(), "注册表登记的实现应与声明一致");
            var payload = new Payload { Count = 42, Label = "存档-λ-🙂", Stamp = 1234567890123L };
            Payload restored = registered.Deserialize<Payload>(registered.Serialize(payload));

            Assert.AreEqual(payload.Count, restored.Count);
            Assert.AreEqual(payload.Label, restored.Label);
            Assert.AreEqual(payload.Stamp, restored.Stamp);
        }


        [Test]
        public void SerializerTypes_ContainsAtLeastOneBackend()
        {
            Assert.GreaterOrEqual(new List<TestCaseData>(SerializerTypes()).Count, 1,
                "产品程序集里应至少有一个 ISaveSerializer 实现，否则遍历是空转");
        }
    }
}
