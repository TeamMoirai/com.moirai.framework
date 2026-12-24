using Moirai.Atropos;
using NUnit.Framework;
using TasksRunner = Moirai.Atropos.Tasks.TaskRunner;

namespace Kernel.GameApp
{
    /// <summary>
    /// 验证 <see cref="FrameworkExceptionPolicy"/> 作为内核各异常分级消费点的唯一策略源保持一致。
    /// </summary>
    public class FrameworkExceptionPolicyTests
    {
        [Test]
        public void PolicySource_MatchesBuildConfiguration()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Assert.IsTrue(FrameworkExceptionPolicy.RethrowInDevelopment, "编辑器/开发构建应上抛回调异常");
#else
            Assert.IsFalse(FrameworkExceptionPolicy.RethrowInDevelopment, "发布构建应隔离续跑");
#endif
        }

        [Test]
        public void PublicAndInternalAliases_ShareSamePolicyValue()
        {
            bool expected = FrameworkExceptionPolicy.RethrowInDevelopment;
            Assert.AreEqual(expected, EventDispatchPolicy.RethrowDispatchExceptions);
            Assert.AreEqual(expected, MemoryPoolRegistry.RETHROW_POOL_EXCEPTIONS);
            Assert.AreEqual(expected, TasksRunner.RETHROW_TASK_EXCEPTIONS);
        }
    }
}
