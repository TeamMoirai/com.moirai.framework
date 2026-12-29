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
        public void FindDeclaredSerializerViolations_ReusableAcrossBuildEntries()
        {
            IReadOnlyList<string> violations = SerializationCompatibilityGate.FindDeclaredSerializerViolations();

            Assert.IsNotNull(violations, "玩家构建与热更 DLL 构建须共用同一 AOT 归属收口");
        }
    }
}
