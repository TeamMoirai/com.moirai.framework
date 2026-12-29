using Moirai.Atropos;
using NUnit.Framework;

namespace Kernel.GameApp
{
    /// <summary>
    /// 验证 <see cref="PlayerLoopFailureTracker{T}"/> 的失败恢复后空闲快路径复位与计数清零语义。
    /// </summary>
    public class PlayerLoopFailureTrackerTests
    {
        [Test]
        public void RecordSuccess_AfterLastFailureRecovered_ClearsActiveFailureState()
        {
            var tracker = new PlayerLoopFailureTracker<object>(8);
            object item = new object();
            Assert.IsFalse(tracker.HasFailures);

            Assert.AreEqual(1, tracker.RecordFailure(item));
            Assert.IsTrue(tracker.HasFailures);

            tracker.RecordSuccess(item);
            Assert.IsFalse(tracker.HasFailures, "最后一个失败项恢复后必须回到空闲快路径，不得永久每帧查字典");
        }


        [Test]
        public void RemoveAndClear_UpdateFailureStateAndNextSequenceCount()
        {
            var tracker = new PlayerLoopFailureTracker<object>(8);
            object item = new object();

            tracker.RecordFailure(item);
            tracker.Remove(item);
            Assert.IsFalse(tracker.HasFailures, "移除最后一个失败项后应回到空闲态");
            Assert.AreEqual(1, tracker.RecordFailure(item));

            tracker.Clear();
            Assert.IsFalse(tracker.HasFailures);
            Assert.AreEqual(1, tracker.RecordFailure(item), "Clear 后计数重新起算");
        }
    }
}
