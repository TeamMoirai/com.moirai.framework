using System;
using Moirai.Atropos.Asset;
using NUnit.Framework;

namespace Service.Asset
{
    /// <summary>
    /// 租约来源采集与卸载账的契约：开关关掉一律不采，来源要跳过资源内核自身帧，卸载账有界且按最新优先可读。
    /// </summary>
    /// <remarks>
    /// 只断行为不断实现：来源断的是"落在调用方那一个文件"，不逐字钉行号（行号会随用例增删漂移）。
    /// 卸载账里记的是 UTC 时刻，本组用例不断时间值，只断条数、丢弃计数与读取顺序。
    /// </remarks>
    [TestFixture]
    public sealed class AssetLeaseProvenanceTests
    {
        private bool _savedEnabled;

        [SetUp]
        public void SetUp()
        {
            _savedEnabled = AssetLeaseProvenance.Enabled;
            AssetLeaseProvenance.Enabled = false;
            AssetLeaseProvenance.ClearUnload();
            Assert.AreEqual(0, AssetLeaseProvenance.UnloadCount, "进门时卸载账必须是空的（上个用例没清）");
        }

        [TearDown]
        public void TearDown()
        {
            AssetLeaseProvenance.Enabled = _savedEnabled;
            AssetLeaseProvenance.ClearUnload();
        }

        /// <summary>
        /// 开关打开：来源落在测试自身这一帧——资源内核自己的帧必须被跳过。
        /// </summary>
        [Test]
        public void Capture_ToggleOn_ReportsCallerOutsideTheResourceKernel()
        {
            AssetLeaseProvenance.Enabled = true;

            AssetLeaseProvenance.LeaseSource source = AssetLeaseProvenance.Capture();

            StringAssert.Contains(nameof(AssetLeaseProvenanceTests), source.Display,
                "来源应当指到调用方类型，而不是内核自己");
            StringAssert.EndsWith(nameof(AssetLeaseProvenanceTests) + ".cs", source.File.Replace('\\', '/'),
                "来源文件要是用例所在文件（路径统一成正斜杠再比）");
            Assert.Greater(source.Line, 0, "行号要真采到，0 说明没带文件行信息");
        }

        /// <summary>
        /// 卸载账按最新优先读出，读取序与写入序相反。
        /// </summary>
        [Test]
        public void UnloadRing_ReadsNewestFirst()
        {
            AssetLeaseProvenance.AddUnload("a/first", "Texture2D");
            AssetLeaseProvenance.AddUnload("b/second", "Sprite");
            AssetLeaseProvenance.AddUnload("c/third", "AudioClip");

            Assert.AreEqual(3, AssetLeaseProvenance.UnloadCount, "三条都该留住");
            Assert.AreEqual("c/third", AssetLeaseProvenance.GetNewestUnload(0).Location, "第 0 条是最新的");
            Assert.AreEqual("b/second", AssetLeaseProvenance.GetNewestUnload(1).Location, "第 1 条次新");
            Assert.AreEqual("a/first", AssetLeaseProvenance.GetNewestUnload(2).Location, "第 2 条最旧");
            Assert.AreEqual("AudioClip", AssetLeaseProvenance.GetNewestUnload(0).TypeName, "类型名跟着地址一起记");
        }

        /// <summary>
        /// 超出容量覆盖最旧并计入丢弃数，留住的仍是最近一整窗。
        /// </summary>
        [Test]
        public void UnloadRing_IsBoundedAndCountsDropped()
        {
            int total = AssetLeaseProvenance.UNLOAD_CAPACITY + 5;
            for (int i = 0; i < total; i++)
            {
                AssetLeaseProvenance.AddUnload("asset/" + i, "Texture2D");
            }

            Assert.AreEqual(AssetLeaseProvenance.UNLOAD_CAPACITY, AssetLeaseProvenance.UnloadCount,
                "条数钉在容量上，不随写入次数无界增长");
            Assert.AreEqual(5, AssetLeaseProvenance.UnloadDropped, "被覆盖掉的条数要如实报出来");
            Assert.AreEqual("asset/" + (total - 1), AssetLeaseProvenance.GetNewestUnload(0).Location,
                "覆盖之后最新的仍是最后写入那条");
            Assert.AreEqual("asset/5", AssetLeaseProvenance.GetNewestUnload(AssetLeaseProvenance.UNLOAD_CAPACITY - 1).Location,
                "最旧留住的那条应该是第 5 条——前 5 条已被覆盖");
        }

    }
}
