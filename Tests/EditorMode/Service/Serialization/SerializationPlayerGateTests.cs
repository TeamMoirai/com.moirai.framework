using System.Collections.Generic;
using Moirai.Atropos.Editor;
using NUnit.Framework;

namespace Service.Serialization
{
    /// <summary>
    /// 玩家构建门：全量声明式序列化器的 AOT/热更归属检查须覆盖所有后端声明，与热更 DLL 构建走同一收口。
    /// </summary>
    public class SerializationPlayerGateTests
    {
        [Test]
        public void CollectDeclaredSerializerTypes_KnowsDeclaredBackends()
        {
            List<System.Type> types = SerializationCompatibilityGate.CollectDeclaredSerializerTypes();

            Assert.IsNotEmpty(types, "工程内应有 [RegisterSerializer] 声明的序列化后端");
        }

        [Test]
        public void CollectDeclaredSerializerTypes_ExcludesTestAssemblies()
        {
            List<System.Type> types = SerializationCompatibilityGate.CollectDeclaredSerializerTypes();

            foreach (System.Type type in types)
            {
                string assemblyName = type.Assembly.GetName().Name;
                Assert.IsFalse(assemblyName.Contains(".Tests") || assemblyName.Contains("Tests."),
                    "测试程序集中的序列化器不得混入发布判定：" + type.FullName);
            }
        }

        [Test]
        public void FindDeclaredSerializerViolations_ReusableAcrossBuildEntries()
        {
            IReadOnlyList<string> violations = SerializationCompatibilityGate.FindDeclaredSerializerViolations();

            Assert.IsNotNull(violations, "玩家构建与热更 DLL 构建须共用同一 AOT 归属收口");
        }
    }
}
