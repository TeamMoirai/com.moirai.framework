using System;
using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;
using Mp = Moirai.Atropos.MemoryPool;

namespace Kernel.MemoryPool
{
    public class MemoryPoolTests
    {
        private class TestMemory : MemoryObject
        {
            public int Value { get; set; }
            public bool WasCleared { get; private set; }

            public override void Clear()
            {
                Value = 0;
                WasCleared = true;
            }
        }

        private class OtherMemory : MemoryObject
        {
            public override void Clear() { }
        }

        // 仅 Count 用例独占：保证测试运行时该类型必然未注册（增量断言的前提）
        private class CountMemoryA : MemoryObject
        {
            public override void Clear() { }
        }

        private class CountMemoryB : MemoryObject
        {
            public override void Clear() { }
        }

        private MemoryPoolInfo[] _infoBuffer = Array.Empty<MemoryPoolInfo>();

        /// <summary>Tick 用的帧号游标：EditMode 下 <c>Time.frameCount</c> 不推进，必须自带递增帧号才能真正走完 Tick 分支。</summary>
        /// <remarks>
        /// 播种口径与 <c>MemoryPoolFixture</c> 一致（自 <c>CurrentFrame</c> 起跳 +100，避免与并行夹具的帧号互相回退）。
        /// </remarks>
        private int _tickFrame;

        private void TickRegistry()
        {
            MemoryPoolRegistry.TickAll(++_tickFrame);
        }

        private MemoryPoolInfo[] GetInfos()
        {
            int count = Mp.Count;
            if (_infoBuffer.Length < count)
            {
                _infoBuffer = new MemoryPoolInfo[count];
            }

            int actual = Mp.GetAllMemoryPoolInfos(_infoBuffer);
            MemoryPoolInfo[] result = new MemoryPoolInfo[actual];
            Array.Copy(_infoBuffer, result, actual);
            return result;
        }

        private MemoryPoolInfo GetInfo(Type targetType)
        {
            var infos = GetInfos();
            for (int i = 0; i < infos.Length; i++)
            {
                if (infos[i].Type == targetType)
                {
                    return infos[i];
                }
            }

            return default;
        }


        [SetUp]
        public void SetUp()
        {
            _tickFrame = MemoryPoolRegistry.CurrentFrame + 100;
            Mp.ClearAll();
            Mp.ResetAllStats();
        }

        [TearDown]
        public void TearDown()
        {
            Mp.ClearAll();
        }


        [Test]
        public void Release_CallsClearOnObject()
        {
            var obj = Mp.Acquire<TestMemory>();
            obj.Value = 42;

            Mp.Release(obj);

            Assert.IsTrue(obj.WasCleared);
            Assert.AreEqual(0, obj.Value);
        }

        [Test]
        public void Acquire_AfterRelease_ReusesObject()
        {
            var first = Mp.Acquire<TestMemory>();
            Mp.Release(first);

            TickRegistry();

            // Tick 会按 miss 水位补充空闲对象（新对象压在空闲链表头部），复用契约是
            // 「已释放对象仍在池中并被再次发放」，而非严格同实例。
            int unused = GetInfo(typeof(TestMemory)).UnusedCount;
            var acquired = new List<TestMemory>(unused);
            try
            {
                for (int i = 0; i < unused; i++)
                {
                    acquired.Add(Mp.Acquire<TestMemory>());
                }

                Assert.Contains(first, acquired);
            }
            finally
            {
                for (int i = 0; i < acquired.Count; i++)
                {
                    Mp.Release(acquired[i]);
                }
            }
        }










        [Test]
        public void DoubleRelease_ThrowsException()
        {
            var obj = Mp.Acquire<TestMemory>();
            Mp.Release(obj);

            Assert.Throws<InvalidOperationException>(() => Mp.Release(obj));
        }



        [Test]
        public void Acquire_NullType_ThrowsException()
        {
            Assert.Throws<ArgumentNullException>(() => Mp.Acquire(null));
        }
    }
}
