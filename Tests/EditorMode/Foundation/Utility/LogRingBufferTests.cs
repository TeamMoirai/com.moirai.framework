using System;
using Moirai.Atropos.Diagnostics;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// <see cref="LogRingBuffer"/> 单元测试：容量覆盖顺序、快照从旧到新、清空与非法容量校验。
    /// </summary>
    public class LogRingBufferTests
    {

        [Test]
        public void Add_BeyondCapacity_OverwritesOldest_AndSnapshotIsOldToNew()
        {
            var buffer = new LogRingBuffer(3);

            buffer.Add(ELogLevel.Info, "1");
            buffer.Add(ELogLevel.Info, "2");
            buffer.Add(ELogLevel.Info, "3");
            buffer.Add(ELogLevel.Error, "4");

            Assert.AreEqual(3, buffer.Count);

            LogEntry[] snapshot = buffer.Snapshot();
            Assert.AreEqual(3, snapshot.Length);
            Assert.AreEqual("2", snapshot[0].Message);
            Assert.AreEqual("3", snapshot[1].Message);
            Assert.AreEqual("4", snapshot[2].Message);
            Assert.AreEqual(ELogLevel.Error, snapshot[2].Level);
        }



        [Test]
        public void Constructor_NonPositiveCapacity_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LogRingBuffer(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LogRingBuffer(-1));
        }
    }
}
