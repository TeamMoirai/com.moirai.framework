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
        public void Add_WithinCapacity_SnapshotReturnsInsertionOrder()
        {
            var buffer = new LogRingBuffer(4);

            buffer.Add(ELogLevel.Info, "a");
            buffer.Add(ELogLevel.Warning, "b");

            Assert.AreEqual(2, buffer.Count);
            Assert.AreEqual(4, buffer.Capacity);

            LogEntry[] snapshot = buffer.Snapshot();
            Assert.AreEqual(2, snapshot.Length);
            Assert.AreEqual("a", snapshot[0].Message);
            Assert.AreEqual(ELogLevel.Info, snapshot[0].Level);
            Assert.AreEqual("b", snapshot[1].Message);
            Assert.AreEqual(ELogLevel.Warning, snapshot[1].Level);
        }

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
        public void Add_WithException_StoresExceptionText()
        {
            var buffer = new LogRingBuffer(2);

            buffer.Add(ELogLevel.Fatal, "boom", new InvalidOperationException("bad"));

            LogEntry entry = buffer.Snapshot()[0];
            Assert.AreEqual("boom", entry.Message);
            Assert.IsNotNull(entry.Exception);
            StringAssert.Contains("bad", entry.Exception);
        }

        [Test]
        public void Clear_ResetsCountAndSnapshot()
        {
            var buffer = new LogRingBuffer(4);
            buffer.Add(ELogLevel.Info, "x");

            buffer.Clear();

            Assert.AreEqual(0, buffer.Count);
            Assert.IsEmpty(buffer.Snapshot());
        }

        [Test]
        public void Constructor_NonPositiveCapacity_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LogRingBuffer(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LogRingBuffer(-1));
        }
    }
}
