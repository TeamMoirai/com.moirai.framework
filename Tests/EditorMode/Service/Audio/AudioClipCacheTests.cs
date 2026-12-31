using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Audio;
using Moirai.Atropos.Tests.EditorMode;
using Testing;
using NUnit.Framework;

namespace Service.Audio
{
    /// <summary>
    /// <see cref="AudioClipCache"/> 语义回归：单飞加载、引用计数、LRU/TTL/Pin 驱逐、容量上界、lowMemory 回收、迟到回调作废、关停后租约归还。
    /// </summary>
    /// <remarks>TTL 与失败冷却的时间判据经 <see cref="GameTime"/> 注入虚拟时钟确定性推进（<see cref="AdvanceRealtime"/>），不依赖真实墙钟等待； <br />
    /// 超额归还的举报日志经 <c>UtfLogExpect</c> 声明（恰好一条 Error）。</remarks>
    [TestFixture]
    public class AudioClipCacheTests
    {
        private const string A = "Audio/Sfx/Confirm";
        private const string B = "Audio/Sfx/LevelUp";
        private const string C = "Audio/Sfx/Coin";

        private AudioCacheTestSupport _fixture;
        private GameTimeSource _originalGameTimeHandler;
        private double _realtimeNow;

        [SetUp]
        public void SetUp()
        {
            _realtimeNow = 100.0;
            // 记下夹具进入时的全局时钟后端，TearDown 在 finally 中原样归还（进程级 static 旋钮）
            _originalGameTimeHandler = GameTime.Backend;
            GameTime.Backend = new VirtualClockHandler(() => _realtimeNow, () => _realtimeNow);
            _fixture = new AudioCacheTestSupport();
        }

        [TearDown]
        public void TearDown()
        {
            List<Exception> failures = new List<Exception>();
            try
            {
                var fixture = _fixture;
                _fixture = null;
                if (fixture != null)
                {
                    fixture.Dispose();
                    // 关停必须把每条租约都还给后端；此处不为零就是所有权记账漏了
                    try
                    {
                        Assert.AreEqual(0, fixture.LiveHandles, "TearDown：仍有未归还的 clip 租约");
                    }
                    catch (Exception exception)
                    {
                        failures.Add(exception);
                    }
                }
            }
            finally
            {
                GameTime.Backend = _originalGameTimeHandler;
            }

            if (failures.Count > 0) throw new AggregateException(failures);
        }

        /// <summary>
        /// 确定性推进虚拟时钟（秒）。TTL 到期与失败冷却以此驱动，不依赖真实墙钟。
        /// </summary>
        private void AdvanceRealtime(double seconds)
        {
            _realtimeNow += seconds;
        }

        #region 取得与单飞 [ACQUIRE & SINGLE-FLIGHT]

        [Test]
        public void Preload_SyncLoad_AcquiresOnceAndStaysLoaded()
        {
            Assert.IsTrue(_fixture.Cache.Preload(A), "同步预加载应成功");

            Assert.AreEqual(1, _fixture.LoadCount(A));
            Assert.AreEqual(1, _fixture.LiveHandles, "一条地址只应持有一条租约");
            Assert.AreEqual(1, _fixture.Cache.Count);
            Assert.IsTrue(_fixture.Entry(A).IsLoaded);
            Assert.AreEqual(1, _fixture.Cache.PoolReadOnly.Count, "留池条目应投影到 AssetHandlePool 视图");
            _fixture.CheckInvariants();
        }

        [Test]
        public void PreloadAsync_ConcurrentRequests_SingleFlightServesEveryWaiter()
        {
            _fixture.ManualAsync = true;

            bool first = false;
            bool second = false;
            _fixture.Cache.PreloadAsync(A, EAudioCachePolicy.Pin, ok => first = ok);
            _fixture.Cache.PreloadAsync(A, EAudioCachePolicy.Pin, ok => second = ok);

            Assert.AreEqual(1, _fixture.LoadCount(A), "同地址并发请求应合并为一次加载");
            Assert.AreEqual(1, _fixture.Cache.LoadingCount);
            Assert.IsFalse(first);
            Assert.IsFalse(second);

            _fixture.CompleteNext();

            Assert.IsTrue(first);
            Assert.IsTrue(second);
            Assert.AreEqual(1, _fixture.LiveHandles);
            Assert.AreEqual(1, _fixture.Cache.Count);
            Assert.IsTrue(_fixture.Entry(A).Pinned, "Default 以外的显式策略应原样落到条目上");
            _fixture.CheckInvariants();
        }

        #endregion 取得与单飞 [ACQUIRE & SINGLE-FLIGHT]

        #region 引用与驱逐 [REFERENCES & EVICTION]

        [Test]
        public void Capacity_EvictsLeastRecentlyUsedAndReleasesItsLease()
        {
            _fixture = new AudioCacheTestSupport(capacity: 2);

            // Preload 默认 Pin（常驻、不参与驱逐），这里要的是「用后留池但可被挤掉」的 Ttl
            _fixture.Cache.Preload(A, EAudioCachePolicy.Ttl);
            _fixture.Cache.Preload(B, EAudioCachePolicy.Ttl);
            _fixture.Cache.Preload(A, EAudioCachePolicy.Ttl); // A 被再次取用，B 成为最久未用
            _fixture.Cache.Preload(C, EAudioCachePolicy.Ttl);

            Assert.IsTrue(_fixture.Cache.TryGetEntry(A, out _), "A 刚被取用，不该被驱逐");
            Assert.IsFalse(_fixture.Cache.TryGetEntry(B, out _), "B 应作为最久未用被驱逐");
            Assert.IsTrue(_fixture.Cache.TryGetEntry(C, out _));
            Assert.AreEqual(2, _fixture.Cache.Count);
            Assert.AreEqual(2, _fixture.LiveHandles, "被驱逐条目的租约必须归还后端");
            _fixture.CheckInvariants();
        }

        [Test]
        public void Capacity_AllPinned_RefusesNewAddressInsteadOfGrowing()
        {
            _fixture = new AudioCacheTestSupport(capacity: 2);

            Assert.IsTrue(_fixture.Cache.Preload(A, EAudioCachePolicy.Pin));
            Assert.IsTrue(_fixture.Cache.Preload(B, EAudioCachePolicy.Pin));
            Assert.IsFalse(_fixture.Cache.Preload(C, EAudioCachePolicy.Pin), "满载且无可驱逐对象时应判负");

            Assert.AreEqual(2, _fixture.Cache.Count, "不得为超载地址扩到容量之外");
            Assert.AreEqual(0, _fixture.LoadCount(C), "判负的地址不应真的去取资源");
            Assert.AreEqual(2, _fixture.LiveHandles);
            _fixture.CheckInvariants();
        }

        #endregion 引用与驱逐 [REFERENCES & EVICTION]

        #region TTL 与 lowMemory [TTL & LOW MEMORY]

        [Test]
        public void Ttl_ExpiresIdleEntry_AndTouchRenews()
        {
            const float ttl = 0.25f;
            _fixture = new AudioCacheTestSupport(capacity: 8, ttl: ttl);

            _fixture.Cache.Preload(A, EAudioCachePolicy.Ttl);
            AdvanceRealtime(0.08);
            _fixture.Cache.Tick();
            Assert.IsTrue(_fixture.Cache.TryGetEntry(A, out _), "未过期的条目不该被回收");

            _fixture.Cache.Preload(A, EAudioCachePolicy.Ttl); // 续期
            AdvanceRealtime(0.12);
            _fixture.Cache.Tick();
            Assert.IsTrue(_fixture.Cache.TryGetEntry(A, out _), "续期后 TTL 应重新计时");

            AdvanceRealtime(0.20);
            _fixture.Cache.Tick();

            Assert.IsFalse(_fixture.Cache.TryGetEntry(A, out _), "TTL 到期应被回收");
            Assert.AreEqual(0, _fixture.LiveHandles);
            _fixture.CheckInvariants();
        }

        [Test]
        public void LowMemory_ClearsIdleTtl_KeepsPinnedAndInUse()
        {
            _fixture.Cache.Preload(A, EAudioCachePolicy.Ttl);
            _fixture.Cache.Preload(B, EAudioCachePolicy.Pin);
            _fixture.Cache.Preload(C, EAudioCachePolicy.Ttl);
            var inUse = _fixture.Entry(C);
            _fixture.Cache.Retain(inUse);

            _fixture.Cache.OnLowMemory();

            Assert.IsFalse(_fixture.Cache.TryGetEntry(A, out _), "空闲 TTL 条目应被低内存回收");
            Assert.IsTrue(_fixture.Cache.TryGetEntry(B, out _), "Pin 条目不受 lowMemory 影响");
            Assert.IsTrue(_fixture.Cache.TryGetEntry(C, out _), "在播条目不受 lowMemory 影响");
            Assert.AreEqual(2, _fixture.LiveHandles);
            _fixture.CheckInvariants();
        }

        #endregion TTL 与 lowMemory [TTL & LOW MEMORY]

        #region 卸载与关停 [UNLOAD & SHUTDOWN]

        [Test]
        public void Unload_PinnedNeedsForce_InUseNeedsRelease()
        {
            _fixture.Cache.Preload(A, EAudioCachePolicy.Pin);

            Assert.IsFalse(_fixture.Cache.Unload(A), "Pin 条目非 force 不卸");

            var entry = _fixture.Entry(A);
            _fixture.Cache.Retain(entry);
            Assert.IsFalse(_fixture.Cache.Unload(A, force: true), "在播引用连 force 也不得卸");

            _fixture.Cache.Release(entry);
            Assert.IsTrue(_fixture.Cache.Unload(A, force: true));

            Assert.IsFalse(_fixture.Cache.TryGetEntry(A, out _));
            Assert.AreEqual(0, _fixture.LiveHandles);
        }

        [Test]
        public void LateCompletion_AfterShutdown_ReleasesLeaseWithoutResurrecting()
        {
            _fixture.ManualAsync = true;
            _fixture.Cache.PreloadAsync(A, EAudioCachePolicy.Ttl, null);
            Assert.AreEqual(1, _fixture.PendingCount);

            _fixture.Dispose();

            Assert.AreEqual(0, _fixture.Cache.Count);

            // 关停后迟到的完成回调：租约必须当场归还，且不得把已作废的条目写回缓存
            _fixture.CompleteNext();

            Assert.AreEqual(0, _fixture.LiveHandles, "迟到回调携带的租约必须被释放");
            Assert.AreEqual(0, _fixture.Cache.Count);
            _fixture = null; // 已关停，避开 TearDown 的重复 Dispose
        }

        #endregion 卸载与关停 [UNLOAD & SHUTDOWN]

        #region 条目复用 [ENTRY RECYCLING]

        #endregion 条目复用 [ENTRY RECYCLING]

        #region 失败冷却 [FAILURE COOLDOWN]

        [Test]
        public void FailedLoad_CoolsDownAndRefusesImmediateRetry()
        {
            _fixture = new AudioCacheTestSupport(capacity: 4, failureCooldown: 60f);
            _fixture.FailLoads = true;

            Assert.IsFalse(_fixture.Cache.Preload(A));
            Assert.AreEqual(1, _fixture.LoadCount(A));

            // 地址表修好了也不立刻生效：冷却内不再向后端取，避免高频触发的错地址每次重穿资源层
            _fixture.FailLoads = false;
            Assert.IsFalse(_fixture.Cache.Preload(A));

            Assert.AreEqual(1, _fixture.LoadCount(A), "冷却内不得再次向后端发起加载");
            Assert.AreEqual(0, _fixture.LiveHandles);
            Assert.AreEqual(1, _fixture.Cache.FailedAddressCount);
        }

        [Test]
        public void FailureCooldown_ExpiresAndAllowsRetry()
        {
            _fixture = new AudioCacheTestSupport(capacity: 4, failureCooldown: 0.1f);
            _fixture.FailLoads = true;
            Assert.IsFalse(_fixture.Cache.Preload(A));

            AdvanceRealtime(0.20);
            _fixture.FailLoads = false;

            Assert.IsTrue(_fixture.Cache.Preload(A), "冷却到期后应允许重试");
            Assert.AreEqual(2, _fixture.LoadCount(A));
            Assert.AreEqual(1, _fixture.LiveHandles);
            Assert.AreEqual(0, _fixture.Cache.FailedAddressCount, "成功后不该再留冷却记录");
        }

        #endregion 失败冷却 [FAILURE COOLDOWN]
    }
}
