using ExternalHost.Sample;
using NUnit.Framework;

namespace Kernel.FrameworkSettings
{
    /// <summary>
    /// 外部 asmdef 宿主的行为验证：样例程序集无框架 IVT，生成代码直呼的框架面已放宽为 public，
    /// 生成装配面在外部程序集完整可用（编译由样例程序集自身承担，这里证行为）。
    /// </summary>
    /// <remarks>
    /// 服务契约宿主只证缓存读面与失效钩子——懒装配链涉及容器世界状态，装配路径由框架内宿主的既有用例覆盖； <br />
    /// 类契约宿主证完整直驱链：共享锁懒装配、InitHandler/ShutdownHandler 接缝直驱与失效清槽。
    /// </remarks>
    public class ExternalHostGeneratedSeamTests
    {
        [SetUp]
        public void SetUp()
        {
            // 清槽兜底：样例宿主静态槽不跨用例携带状态
            SampleToolHost.Internal_UseHandler(null);
        }

        [Test]
        public void ExternalServiceHost_PeekBeforeWarm_CacheReadReturnsNull()
        {
            Assert.IsNull(SampleMagicService.Internal_PeekHandler());
            Assert.IsFalse(SampleMagicService.IsValid);

            SampleMagicService.InvalidateHandler(null);

            Assert.IsNull(SampleMagicService.Internal_PeekHandler());
            Assert.IsFalse(SampleMagicService.IsValid);
        }

        [Test]
        public void ExternalUtilityHost_LazyInit_ThenSwapAndInvalidate_IsValidFlips()
        {
            Assert.IsFalse(SampleToolHost.IsValid);

            // 懒装配：共享初始化锁 + 直驱初始化
            var first = SampleToolHost.Handler;
            Assert.IsNotNull(first);
            Assert.IsTrue(SampleToolHost.IsValid);
            Assert.AreEqual(1, first.InitCount);

            // 换入：旧实例直驱关停
            var second = new SampleToolHandler();
            SampleToolHost.Handler = second;
            Assert.IsTrue(SampleToolHost.IsValid);
            Assert.AreEqual(1, second.InitCount);
            Assert.AreEqual(1, first.ShutdownCount);

            SampleToolHost.InvalidateHandler(second);
            Assert.IsFalse(SampleToolHost.IsValid);
        }
    }
}
