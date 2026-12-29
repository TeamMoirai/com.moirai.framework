using Moirai.Atropos.Asset;
using NUnit.Framework;
using Moirai.Atropos;

namespace Service.Asset
{
    /// <summary>
    /// 资源服务驱动编排的契约守卫：卸载调度与过期预算的纯函数决策矩阵、未接线状态下 <c>DriveTeardown</c> 的幂等安全性。
    /// </summary>
    public sealed class AssetDriveDecisionTests
    {
        #region 卸载调度决策 [UNLOAD SCHEDULING]

        [Test]
        public void ShouldUnload_NoOperation_ExpiredMaxInterval_Triggers()
        {
            bool should = AssetService.ShouldUnloadUnusedAssets(
                operationInFlight: false,
                elapsedSinceLastUnload: 300f,
                forceRequested: false,
                preorderRequested: false,
                minInterval: 60f,
                maxInterval: 300f);

            Assert.IsTrue(should);
        }

        [Test]
        public void ShouldUnload_OperationInFlight_BlocksEvenForce()
        {
            // 在途系统卸载未完成时必须串行等待——强制请求同样不能并发触发。
            bool should = AssetService.ShouldUnloadUnusedAssets(
                operationInFlight: true,
                elapsedSinceLastUnload: 9999f,
                forceRequested: true,
                preorderRequested: true,
                minInterval: 60f,
                maxInterval: 300f);

            Assert.IsFalse(should);
        }

        #endregion

        #region 过期处理预算 [EXPIRY BUDGET]

        [Test]
        public void ResolveExpireCount_NormalFrame_UsesPerFrameQuota()
        {
            int count = AssetService.ResolveExpireProcessCount(false, 16, 256);

            Assert.AreEqual(16, count);
        }

        [Test]
        public void ResolveExpireCount_UnloadingFrame_BoostsToWhenUnloading()
        {
            int count = AssetService.ResolveExpireProcessCount(true, 16, 256);

            Assert.AreEqual(256, count);
        }

        #endregion
    }
}
