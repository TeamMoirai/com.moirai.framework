using System.Collections;
using Moirai.Atropos.Audio;
using Moirai.Atropos.Audio.Middleware;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Service.Audio
{
    /// <summary>
    /// 中间件 / 混音快照 / 遮挡 契约与集成测试。
    /// </summary>
    [TestFixture]
    public sealed class AudioMiddlewareMixPlayModeTests
    {
        /// <summary>
        /// 记录播放的本地桥——口径与被外置的 <c>*BridgeStub</c> 一致，供框架侧的混音/分层用例观测。
        /// </summary>
        private sealed class MixBridge : IAudioMiddlewareBridge
        {
            private ulong _nextId = 1UL;

            public bool Initialize(UnityEngine.Transform instanceRoot) => true;
            public void Shutdown() { }
            public void Update(float unscaledDeltaTime) { }

            public ulong PlayEvent(string eventPath, float volume, float pitch, bool loop, UnityEngine.Vector3? position3D)
                => string.IsNullOrEmpty(eventPath) ? 0UL : _nextId++;

            public void StopInstance(ulong instanceId) { }
            public void SetPaused(ulong instanceId, bool paused) { }
            public void SetInstanceVolume(ulong instanceId, float volume) { }
            public void SetInstancePitch(ulong instanceId, float pitch) { }
            public void SetBusVolume(string busPath, float volume) { }
            public float GetBusVolume(string busPath) => 1f;
            public bool IsPlaying(ulong instanceId) => true;
            public string GetEventPathFromClip(UnityEngine.AudioClip clip)
                => clip == null || string.IsNullOrEmpty(clip.name) ? null : "event:/" + clip.name;
        }

        /// <summary>
        /// 中间件后端的本地替身：只提供抽象的默认桥工厂，混音与分层语义全在框架契约基类里。
        /// </summary>
        private sealed class MixHandler : MiddlewareAudioBackend
        {
            protected override IAudioMiddlewareBridge CreateDefaultBridge() => new MixBridge();
        }

        /// <summary>
        /// 建一台可施加的混音状态机：挂上生产就有的中间件过渡接缝。
        /// </summary>
        /// <remarks>
        /// <see cref="AudioMixStateMachine.Request"/> 只在过渡真的施加到混音上时才返回 true， <br />
        /// 既无 Mixer 又无施加通道一律拒绝并保持 <see cref="AudioMixStateMachine.Current"/> 不变； <br />
        /// 故优先级 / 回落语义要可观测，必须挂该接缝（与 EditorMode 的 <c>AudioMixStateMachineTests</c> 同一口径）。
        /// </remarks>
        private static AudioMixStateMachine CreateMixMachine()
        {
            var machine = new AudioMixStateMachine();
            machine.SetMiddlewareTransitionHandler((state, blendSeconds) => { });
            return machine;
        }

        [Test]
        public void MixStateMachine_PriorityBlocksLowerInterrupt()
        {
            var machine = CreateMixMachine();
            // Cinematic priority 默认 4 > Dialogue 3
            Assert.IsTrue(machine.Request(EMixSnapshot.Cinematic));
            Assert.AreEqual(EMixSnapshot.Cinematic, machine.Current);

            // 低优先级不可打断
            Assert.IsFalse(machine.Request(EMixSnapshot.Default));
            Assert.AreEqual(EMixSnapshot.Cinematic, machine.Current);

            // force 可打断
            Assert.IsTrue(machine.Request(EMixSnapshot.Default, force: true));
            Assert.AreEqual(EMixSnapshot.Default, machine.Current);
        }

        [UnityTest]
        public IEnumerator Middleware_StopByID_LayerIsolation()
        {
            var stub = new MixBridge();
            var handler = new MixHandler();
            handler.SetBridge(stub);
            ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();

            AudioHandle a = handler.Play("event:/M/A", new AudioPlayRequest(10, 1f, 1f, EAudioTrack.Music, 128, EAudioPlayFlags.Loop), null);
            AudioHandle b = handler.Play("event:/M/B", new AudioPlayRequest(11, 1f, 1f, EAudioTrack.Music, 128, EAudioPlayFlags.Loop), null);
            yield return null;

            handler.StopByID(10, 0f);
            yield return null;

            Assert.IsTrue(handler.IsStopped(a));
            Assert.IsTrue(handler.IsPlaying(b));
            handler.StopAll(0f);
        }
    }
}
