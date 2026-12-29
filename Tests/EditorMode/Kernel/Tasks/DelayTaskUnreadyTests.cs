using System;
using Moirai.Atropos;
using Moirai.Atropos.Tasks;
using NUnit.Framework;

namespace Tasks
{
    /// <summary>
    /// DelayTask 未就绪路径回归：Timer 不可用时返回句柄为 0 的池化任务且不抛异常，
    /// 正常 Acquire/Dispose 后对象可回池复用（不滞留池对象）。
    /// </summary>
    public class DelayTaskUnreadyTests
    {
        [SetUp]
        public void SetUp()
        {
            GameServices.Shutdown();
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Shutdown();
        }

        [Test]
        public void GetPooled_WhenTimerUnavailable_DoesNotThrow_AndObjectReturnsToPool()
        {
            DelayTask first = null;
            DelayTask second = null;
            try
            {
                first = DelayTask.GetPooled(1f);
                Assert.IsNotNull(first);
                first.Acquire();
                first.Dispose();

                // 句柄 0 在 Reset 中走空操作取消；再次租用应复用刚归还的池内对象
                second = DelayTask.GetPooled(1f);
                Assert.AreSame(first, second, "池化任务应在交还后可复用，未被异常路径滞留");
                second.Acquire();
                second.Dispose();
                second = null;
            }
            catch (Exception ex)
            {
                Assert.Fail("Timer 未就绪时 DelayTask.GetPooled 不应抛异常：" + ex);
            }
            finally
            {
                second?.Dispose();
                // first 已交还池中，不再重复 Dispose，避免引用计数报错
            }
        }
    }
}
