using System.Collections;
using Testing;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Audio;
using Moirai.Atropos.Audio.Middleware;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Service.Audio
{
    /// <summary>
    /// Audio 并发压测：高频 Play/Stop/Fade/分层替换，验证句柄不泄漏、字典不膨胀。
    /// </summary>
    /// <remarks>
    /// 中间件侧用例原本借 FMOD 插件的 Stub 桥当观测点；后端已外置到插件装配，这里改用本地替身 <see cref="StressBridge"/> / <see cref="StressHandler"/>， <br />
    /// 实例表与「未停即在播」的口径与 Stub 逐条对齐，断言与期望值一字未动。
    /// </remarks>
    [TestFixture]
    public sealed class AudioServiceStressPlayModeTests
    {
        /// <summary>
        /// 记账桥的实例状态。
        /// </summary>
        private struct StressInstance
        {
            public bool Playing;
            public bool Paused;
        }

        /// <summary>
        /// 记录播放次数与实例在播状态的本地桥——口径与被外置的 <c>FmodBridgeStub</c> 一致。
        /// </summary>
        private sealed class StressBridge : IAudioMiddlewareBridge
        {
            private readonly Dictionary<ulong, StressInstance> _instances = new Dictionary<ulong, StressInstance>(64);
            private ulong _nextId = 1UL;

            public int PlayCount { get; private set; }

            public bool Initialize(Transform instanceRoot) => true;
            public void Shutdown() { }
            public void Update(float unscaledDeltaTime) { }

            public ulong PlayEvent(string eventPath, float volume, float pitch, bool loop, Vector3? position3D)
            {
                if (string.IsNullOrEmpty(eventPath)) return 0UL;
                ulong id = _nextId++;
                _instances[id] = new StressInstance { Playing = true };
                PlayCount++;
                return id;
            }

            public void StopInstance(ulong instanceId)
            {
                if (_instances.TryGetValue(instanceId, out StressInstance inst))
                {
                    inst.Playing = false;
                    _instances[instanceId] = inst;
                }
            }

            public void SetPaused(ulong instanceId, bool paused)
            {
                if (_instances.TryGetValue(instanceId, out StressInstance inst))
                {
                    inst.Paused = paused;
                    _instances[instanceId] = inst;
                }
            }

            public void SetInstanceVolume(ulong instanceId, float volume) { }
            public void SetInstancePitch(ulong instanceId, float pitch) { }
            public void SetBusVolume(string busPath, float volume) { }
            public float GetBusVolume(string busPath) => 1f;

            public bool IsPlaying(ulong instanceId)
                => _instances.TryGetValue(instanceId, out StressInstance inst) && inst.Playing && !inst.Paused;

            public string GetEventPathFromClip(AudioClip clip)
                => clip == null || string.IsNullOrEmpty(clip.name) ? null : "event:/" + clip.name;
        }

        /// <summary>
        /// 中间件后端的本地替身：句柄与 Voice 池的记账全在框架契约基类里。
        /// </summary>
        private sealed class StressHandler : MiddlewareAudioBackend
        {
            protected override IAudioMiddlewareBridge CreateDefaultBridge() => new StressBridge();
        }

        private GameObject _root;
        private AudioClip _clip;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("[AudioStress]");
            Object.DontDestroyOnLoad(_root);
            _root.AddComponent<AudioListener>();

            _clip = AudioClip.Create("stress_tone", 44100 * 2, 1, 44100, false);
            _clip.SetData(new float[44100 * 2], 0);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.Destroy(_root);
            if (_clip != null) Object.Destroy(_clip);
            _root = null;
            _clip = null;
        }

        [UnityTest]
        public IEnumerator UnityHandler_BurstPlayStop_HandleMapDoesNotGrowUnbounded()
        {
            var handler = new UnityAudioBackend();
            ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();

            if (handler.AudioCategories == null || handler.AudioCategories.Length == 0)
            {
                Assert.Ignore(AudioGroupIgnoreReasons.Skip("跳过 Unity 压测"));
            }

            const int BURST = 200;
            var handles = new List<AudioHandle>(BURST);

            for (int i = 0; i < BURST; i++)
            {
                var options = AudioPlayOptions.Create(EAudioTrack.Sfx);
                options.ID = 10000 + (i % 8);
                options.DoNotAutoRecycleIfNotDonePlaying = false;
                AudioHandle h = handler.Play(_clip, options);
                if (h.IsValid) handles.Add(h);

                // 交错停止一半
                if (handles.Count > 0 && (i & 1) == 1)
                {
                    handler.Stop(handles[handles.Count - 1], 0f);
                    handles.RemoveAt(handles.Count - 1);
                }
            }

            yield return null;

            // 清空剩余
            for (int i = 0; i < handles.Count; i++)
            {
                handler.Stop(handles[i], 0f);
            }

            yield return null;
            handler.Tick(Time.unscaledDeltaTime, Time.unscaledDeltaTime);
            yield return null;
            handler.Tick(Time.unscaledDeltaTime, Time.unscaledDeltaTime);

            // 结束后所有句柄应已释放
            int leaked = 0;
            for (int i = 0; i < handles.Count; i++)
            {
                if (handler.GetAgentByHandle(handles[i]) != null) leaked++;
            }

            Assert.AreEqual(0, leaked, "Stop 后句柄映射必须清空");

            handler.StopAll(0f);
        }

        [UnityTest]
        public IEnumerator FmodHandler_BurstPlayStop_StubBridge_HandlesStayConsistent()
        {
            var stub = new StressBridge();
            var handler = new StressHandler();
            handler.SetBridge(stub);

            ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();

            Assert.IsNotNull(handler.Bridge);
            Assert.AreEqual(0, stub.PlayCount, "桥接起跑前不得有播放记录");

            const int BURST = 150;
            var handles = new List<AudioHandle>(BURST);

            for (int i = 0; i < BURST; i++)
            {
                var request = new AudioPlayRequest(50000 + (i % 5), 1f, 1f, EAudioTrack.Sfx, 128,
                    EAudioPlayFlags.DoNotAutoRecycle);
                AudioHandle h = handler.Play("event:/Stress/Hit", request, null);
                if (h.IsValid) handles.Add(h);

                if (handles.Count > 10 && (i % 3) == 0)
                {
                    handler.Stop(handles[0], 0f);
                    handles.RemoveAt(0);
                }
            }

            yield return null;
            handler.Tick(0.016f, 0.016f);
            yield return null;

            handler.StopAll(0f);
            yield return null;
            handler.Tick(0.016f, 0.016f);

            for (int i = 0; i < handles.Count; i++)
            {
                Assert.IsTrue(handler.IsStopped(handles[i]), "StopAll 后句柄应释放: " + handles[i]);
            }

            Assert.Greater(stub.PlayCount, 0, "Stub 应记录 Play 次数");
        }

        [UnityTest]
        public IEnumerator MiddlewareVoicePool_BurstPlayStop_ReturnsToSteadyState()
        {
            var stub = new StressBridge();
            var handler = new StressHandler();
            handler.SetBridge(stub);
            ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();

            const int BURST = 32;

            // 第一轮：租满 → 全停归还
            var handles = new List<AudioHandle>(BURST);
            for (int i = 0; i < BURST; i++)
            {
                var request = new AudioPlayRequest(70000 + i, 1f, 1f, EAudioTrack.Sfx, 128,
                    EAudioPlayFlags.DoNotAutoRecycle);
                AudioHandle h = handler.Play("event:/VoicePool/Hit", request, null);
                if (h.IsValid) handles.Add(h);
            }

            Assert.AreEqual(handles.Count, handler.ActiveHandleCount, "播放中句柄数应与成功播放数一致");

            handler.StopAll(0f);
            yield return null;
            handler.Tick(0.016f, 0.016f);

            Assert.AreEqual(0, handler.ActiveHandleCount, "StopAll 后句柄应清空");
            int steady = handler.VoicePoolCount;
            Assert.GreaterOrEqual(steady, handles.Count, "归还后 Voice 应全部回到池");

            // 第二轮：同规模再打一轮，池应回到同一稳态（不无界分配）
            handles.Clear();
            for (int i = 0; i < BURST; i++)
            {
                var request = new AudioPlayRequest(71000 + i, 1f, 1f, EAudioTrack.Sfx, 128,
                    EAudioPlayFlags.DoNotAutoRecycle);
                AudioHandle h = handler.Play("event:/VoicePool/Hit", request, null);
                if (h.IsValid) handles.Add(h);
            }

            handler.StopAll(0f);
            yield return null;
            handler.Tick(0.016f, 0.016f);

            Assert.AreEqual(0, handler.ActiveHandleCount);
            Assert.AreEqual(steady, handler.VoicePoolCount,
                "burst play/stop 后 Voice 池应回到稳态，不无界增长");
        }
    }
}
