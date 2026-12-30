using System.Collections;
using Moirai.Atropos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Moirai.Atropos;

namespace Service.Audio
{
    /// <summary>
    /// AudioPlayOptionsSO 回归：时间参数（PlaybackTime / PlaybackDuration）必须真的进入播放请求，且随机曲集下的并发 / 重播检查作用于「本次候选 clip」而非上一曲。
    /// </summary>
    /// <remarks>
    /// 成员触达一律走 internal 接缝（《测试规范》：测试禁反射）。
    /// </remarks>
    [TestFixture]
    public sealed class AudioPlayOptionsSOTests
    {
        private GameObject _root;
        private AudioServiceTestHost _host;

        [SetUp]
        public void SetUp()
        {
            GameTime.StartFrame();
            _root = new GameObject("[AudioPlayOptionsSOTest]");
            Object.DontDestroyOnLoad(_root);
            _root.AddComponent<AudioListener>();

            _host = new AudioServiceTestHost(EAudioTrack.Sfx);
        }

        [TearDown]
        public void TearDown()
        {
            _host?.Dispose();
            _host = null;
            if (_root != null) Object.Destroy(_root);
            _root = null;
        }

        [UnityTest]
        public IEnumerator Play_ConfiguredPlaybackTime_StartsAtConfiguredOffset()
        {
            AudioClip clip = CreateClip("so_time", 3f);
            AudioPlayOptionsSO so = CreateOptions(clip);
            so.m_PlaybackTime = new Vector2(0.5f, 0.5f);

            so.Play(Vector3.zero);
            yield return null;

            AudioHandle handle = so._lastPlayHandle;
            Assert.AreNotEqual(AudioHandle.Invalid, handle, "Play 应产出有效句柄");

            AudioAgent agent = GameApp.Audio.GetAgentByHandle(handle);
            Assert.IsNotNull(agent, "句柄应能取回 Agent");
            Assert.IsNotNull(agent.AudioResource, "Agent 应已绑定 AudioSource");
            Assert.That(agent.AudioResource.time, Is.InRange(0.4f, 0.9f),
                "PlaybackTime=0.5 应让起播位置落在 0.5 附近（修复前恒为 0）");

            GameApp.Audio.Stop(handle, 0f);
            Object.Destroy(clip);
            Object.Destroy(so);
        }

        [UnityTest]
        public IEnumerator Play_ConfiguredPlaybackDuration_StopsEarly()
        {
            AudioClip clip = CreateClip("so_duration", 3f);
            AudioPlayOptionsSO so = CreateOptions(clip);
            so.m_PlaybackDuration = new Vector2(0.2f, 0.2f);

            so.Play(Vector3.zero);
            yield return null;

            AudioHandle handle = so._lastPlayHandle;
            Assert.AreNotEqual(AudioHandle.Invalid, handle, "Play 应产出有效句柄");
            Assert.IsTrue(GameApp.Audio.IsPlaying(handle), "起播后应立即在播");

            // 自定义时长 0.2s + 自然结束淡出 << 1s；3s 整段 clip 若参数丢失此处必然仍在播。
            // Player 测试宿主抑制了框架自启，测试自行推进服务 Tick 与帧时间采样。
            float elapsed = 0f;
            while (elapsed < 1f && GameApp.Audio.IsPlaying(handle))
            {
                float delta = Time.unscaledDeltaTime;
                elapsed += delta;
                GameTime.StartFrame();
                _host.Handler.Tick(delta, delta);
                yield return null;
            }
            Assert.IsFalse(GameApp.Audio.IsPlaying(handle), "PlaybackDuration=0.2 应让播放提前结束（修复前播完整段）");

            Object.Destroy(clip);
            Object.Destroy(so);
        }

        private static AudioClip CreateClip(string name, float seconds)
        {
            int samples = Mathf.CeilToInt(44100 * seconds);
            var clip = AudioClip.Create(name, samples, 1, 44100, false);
            clip.SetData(new float[samples], 0);
            return clip;
        }

        private static AudioPlayOptionsSO CreateOptions(AudioClip clip)
        {
            var so = ScriptableObject.CreateInstance<AudioPlayOptionsSO>();
            so.m_Audio = clip;
            so.m_AudioTrack = EAudioTrack.Sfx;
            so.m_MaximumConcurrentInstances = -1;
            return so;
        }
    }
}
