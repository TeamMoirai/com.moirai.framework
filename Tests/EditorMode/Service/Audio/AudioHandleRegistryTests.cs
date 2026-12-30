using Moirai.Atropos.Audio;
using NUnit.Framework;

namespace Service.Audio
{
    /// <summary>
    /// AudioHandleRegistry 单元测试：句柄绑定、代次防伪、用户 ID 链、BoundHandle 单点维护。
    /// </summary>
    /// <remarks>句柄是 <see cref="AudioHandle"/> 纯值结构（槽号 + 全局代次），用例钉的是调用方依赖的四条：有效、不复用、槽位复用后旧句柄判假、遍历与解绑互不破坏。</remarks>
    public sealed class AudioHandleRegistryTests
    {
        private sealed class TestVoice : IAudioVoiceRef
        {
            public int UserId { get; set; }
            public AudioHandle BoundHandle { get; set; }
            public int VoiceSlot { get; set; } = -1;
        }

        [Test]
        public void Bind_WritesMapAndVoiceSideHandles()
        {
            var registry = new AudioHandleRegistry<TestVoice>();
            var voice = new TestVoice { UserId = 7 };

            AudioHandle handle = registry.Bind(voice);

            Assert.AreNotEqual(AudioHandle.Invalid, handle);
            Assert.IsTrue(registry.TryGet(handle, out var mapped));
            Assert.AreSame(voice, mapped);
            Assert.AreEqual(handle, voice.BoundHandle, "Bind 必须同步声部侧句柄");
            Assert.Greater(voice.VoiceSlot, -1, "Bind 必须写上槽位");
            Assert.IsTrue(registry.IsRegistered(handle));
        }

        [Test]
        public void Bind_SameSlotAfterRelease_CarriesNewGeneration()
        {
            var registry = new AudioHandleRegistry<TestVoice>();
            var first = new TestVoice { UserId = 1 };
            AudioHandle stale = registry.Bind(first);
            Assert.IsTrue(registry.Release(stale, out _));

            var second = new TestVoice { UserId = 2 };
            AudioHandle fresh = registry.Bind(second);

            Assert.AreNotEqual(stale, fresh, "槽位可以复用，句柄不可以——代次必须不同");
            Assert.IsFalse(registry.TryGet(stale, out _), "陈旧句柄不得命中复用后的声部");
            Assert.IsTrue(registry.TryGet(fresh, out var resolved));
            Assert.AreSame(second, resolved);
        }

        [Test]
        public void ForEachHandleByUser_SurvivesReleaseDuringIteration()
        {
            var registry = new AudioHandleRegistry<TestVoice>();
            AudioHandle h1 = registry.Bind(new TestVoice { UserId = 42 });
            AudioHandle h2 = registry.Bind(new TestVoice { UserId = 42 });
            AudioHandle h3 = registry.Bind(new TestVoice { UserId = 42 });
            registry.RegisterUser(h1, 42);
            registry.RegisterUser(h2, 42);
            registry.RegisterUser(h3, 42);

            int visited = 0;
            registry.ForEachHandleByUser(42, handle =>
            {
                visited++;
                registry.Release(handle, out _);
            });

            Assert.AreEqual(3, visited, "先摘 next 再回调，不得因 Release 跳过元素");
            Assert.AreEqual(0, registry.Count);
        }

        [Test]
        public void RegisterUser_InsertThatTriggersHeadGrowth_LandsInNewTableSlot()
        {
            // 回归：FindHead 插入路径占位触发扩容后返回的是旧表槽号，调用方把链头写进新表里
            // 别的 key 的位置——第 8 个唯一 userId 起（InitialUserHeads=16 半载即扩）链错位/丢链，
            // StopByID / ForEachHandleByUser / Release 解链全部失效。旧测试只造 7 个唯一 ID，掩护了此路径。
            var registry = new AudioHandleRegistry<TestVoice>();
            var handlesByUser = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<AudioHandle>>();

            // 唯一 userId 数越过 InitialUserHeads 的一半，逼出「插入即扩容」与后续的倍增扩容
            for (int userId = 0; userId < 40; userId++)
            {
                var handles = new System.Collections.Generic.List<AudioHandle>();
                for (int dup = 0; dup < 3; dup++)
                {
                    var voice = new TestVoice { UserId = userId };
                    AudioHandle handle = registry.Bind(voice);
                    Assert.AreNotEqual(AudioHandle.Invalid, handle);
                    Assert.IsTrue(registry.RegisterUser(handle, userId), $"userId={userId} 第 {dup} 条登记应成功");
                    handles.Add(handle);
                }
                handlesByUser[userId] = handles;
            }

            Assert.AreEqual(120, registry.Count);
            foreach (var pair in handlesByUser)
            {
                int visited = 0;
                registry.ForEachHandleByUser(pair.Key, _ => visited++);
                Assert.AreEqual(3, visited, $"userId={pair.Key} 的链在扩容后必须完整（不得错挂到别的 ID）");
            }
        }
    }
}
