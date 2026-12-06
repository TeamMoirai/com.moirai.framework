using System;
using Moirai.Atropos.Asset;
using NUnit.Framework;

namespace Service.Asset
{
    /// <summary>
    /// 低内存回调按订阅句柄路由：隔离世界各自订阅，关闭一个世界不影响另一个世界的回调。
    /// </summary>
    public class AssetLowMemoryRoutingTests
    {
        [SetUp]
        public void SetUp() => AssetMaintenanceState.Reset();

        [TearDown]
        public void TearDown() => AssetMaintenanceState.Reset();

        [Test]
        public void LowMemoryRouting_RemoveOneHandler_KeepsOther()
        {
            int aCalls = 0;
            int bCalls = 0;
            object a = new object();
            object b = new object();
            AssetMaintenanceState.RegisterLowMemoryHandler(a, () => aCalls++);
            AssetMaintenanceState.RegisterLowMemoryHandler(b, () => bCalls++);

            AssetMaintenanceState.UnregisterLowMemoryHandler(a);
            AssetMaintenanceState.RaiseLowMemory();

            Assert.AreEqual(0, aCalls, "已退订的 Handler 不得再收到低内存回调");
            Assert.AreEqual(1, bCalls, "另一世界的 Handler 必须照常收到回调");
        }
    }
}
