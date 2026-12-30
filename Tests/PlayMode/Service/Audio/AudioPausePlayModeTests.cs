using System.Collections;
using Testing;
using Moirai.Atropos;
using Moirai.Atropos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Service.Audio
{
    /// <summary>
    /// 暂停与音轨门控的 PlayMode 集成测试（真实 AudioSource + 真实斜坡计时）。
    /// </summary>
    /// <remarks>
    /// 沿用 <see cref="AudioServicePlayModeTests"/> 的自建隔离：直接构造 <see cref="UnityAudioBackend"/> 并反射唤起其初始化， <br />
    /// 不依赖完整 GameEntry 启动链。 <br />
    /// 斜坡计时走 <c>GameTime.unscaledTime</c>，因此等待一律用真实秒数。
    /// </remarks>
    [TestFixture]
    public sealed class AudioPausePlayModeTests
    {
        private GameObject _root;
        private UnityAudioBackend _handler;
        private AudioClip _clip;

        [SetUp]
        public void SetUp()
        {
            GameTime.StartFrame();
            _root = new GameObject("[AudioPausePlayModeTest]");
            Object.DontDestroyOnLoad(_root);
            _root.AddComponent<AudioListener>();

            // 2 秒单声道正弦，避免测到一半自然播完
            _clip = AudioClip.Create("pause_test_tone", 44100 * 2, 1, 44100, false);
            var data = new float[44100 * 2];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = Mathf.Sin(i * 0.05f) * 0.1f;
            }

            _clip.SetData(data, 0);

            _handler = new UnityAudioBackend();
            ((Moirai.Atropos.IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            _handler?.StopAll(0f);
            _handler?.UnpauseAll();

            if (_root != null)
            {
                Object.Destroy(_root);
                _root = null;
            }

            if (_clip != null)
            {
                Object.Destroy(_clip);
                _clip = null;
            }

            _handler = null;
            AudioListener.volume = 1f;
            AudioListener.pause = false;
        }

        private void RequireTracks()
        {
            var categories = _handler.AudioCategories;
            if (categories == null || categories.Length == 0)
            {
                Assert.Ignore(AudioGroupIgnoreReasons.SkipOrTestHost("跳过真实播放集成测试"));
            }
        }

        private AudioHandle PlayFadeIn(float duration)
        {
            var options = AudioPlayOptions.CreateWithFade(EAudioTrack.Sfx, duration);
            options.ID = 7001;
            return _handler.Play(_clip, options);
        }

        private AudioHandle PlayPlain()
        {
            return _handler.Play(_clip, new AudioPlayRequest(7002, 1f, 1f, EAudioTrack.Sfx, 128,
                EAudioPlayFlags.DoNotAutoRecycle), null);
        }

        /// <summary>
        /// 推进真实秒数并驱动服务 Tick（淡入淡出按 unscaled 计时）。
        /// </summary>
        private IEnumerator Advance(float seconds)
        {
            const int steps = 3;
            for (int i = 0; i < steps; i++)
            {
                yield return new WaitForSecondsRealtime(seconds / steps);
                // Player 测试宿主抑制了框架自启，不会自动采样帧时间；这里显式同步 unscaled 时钟。
                GameTime.StartFrame();
                _handler.Tick(seconds / steps, seconds / steps);
            }
        }

        [UnityTest]
        public IEnumerator PauseDuringFadeIn_FreezesRamp_UnpauseResumesIt()
        {
            RequireTracks();

            AudioHandle handle = PlayFadeIn(0.6f);
            Assert.AreNotEqual(AudioHandle.Invalid, handle, "淡入播放应返回有效句柄");
            yield return Advance(0.18f);

            var agent = _handler.GetAgentByHandle(handle);
            Assert.IsNotNull(agent);
            float ramped = agent.AudioResource.volume;
            Assert.Greater(ramped, 0.001f, "淡入应已抬升音量");
            Assert.Less(ramped, 0.99f, "淡入不应已经走完");

            _handler.Pause(handle);
            Assert.IsTrue(agent.IsPaused, "暂停后应处于 Pausing");
            yield return Advance(0.25f);
            Assert.AreEqual(ramped, agent.AudioResource.volume, 0.001f, "暂停期间音量斜坡必须冻结");

            _handler.Unpause(handle);
            Assert.IsFalse(agent.IsPaused);
            yield return Advance(0.45f);

            // 旧实现把 Pausing 一律还原成 Playing，斜坡被丢弃、音量永远停在暂停处
            Assert.Greater(agent.AudioResource.volume, ramped + 0.2f,
                "恢复后淡入必须继续爬升而不是停在暂停时的音量");
            _handler.Stop(handle, 0f);
        }

        [UnityTest]
        public IEnumerator PauseDuringFadeOut_ResumesFadeInsteadOfResurrecting()
        {
            RequireTracks();

            AudioHandle handle = PlayPlain();
            Assert.AreNotEqual(AudioHandle.Invalid, handle);
            yield return Advance(0.05f);

            _handler.Stop(handle, 0.5f);
            yield return Advance(0.12f);

            var agent = _handler.GetAgentByHandle(handle);
            Assert.IsNotNull(agent, "淡出中的声部仍被句柄绑定");
            Assert.IsTrue(agent.AudioResource.volume < 0.99f, "淡出应已压低音量");

            _handler.Pause(handle);
            yield return Advance(0.35f); // 暂停期间斜坡冻结，这段时间不计入淡出进度

            _handler.Unpause(handle);
            yield return Advance(0.5f); // 剩余淡出 0.38s，必须留足余量才能观察到"走完并停播"

            // 旧实现恢复成 Playing：一条正在淡出的音会复活成满音量常播
            Assert.IsFalse(agent.IsPlaying, "淡出恢复后应走完并停播，而不是回到常播");
            Assert.IsTrue(_handler.IsStopped(handle), "句柄应在淡出结束后释放");
        }

        [UnityTest]
        public IEnumerator PauseTrack_BlocksNewPlay_UnpauseTrackRestoresIt()
        {
            RequireTracks();

            _handler.PauseTrack(EAudioTrack.Sfx);
            Assert.IsTrue(_handler.IsPaused(EAudioTrack.Sfx));
            Assert.AreEqual(AudioHandle.Invalid, PlayPlain(), "暂停中的音轨必须拦截新播放");

            _handler.UnpauseTrack(EAudioTrack.Sfx);
            Assert.IsFalse(_handler.IsPaused(EAudioTrack.Sfx));

            AudioHandle handle = PlayPlain();
            Assert.AreNotEqual(AudioHandle.Invalid, handle, "恢复后应可正常播放");
            yield return Advance(0.05f);
            Assert.IsTrue(_handler.IsPlaying(handle));
            _handler.Stop(handle, 0f);
        }

    }
}
