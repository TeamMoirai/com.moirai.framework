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
    /// Audio 服务 PlayMode 集成测试（真实 AudioSource）：句柄生命周期自动释放、同 ID 替换、多 ID 分层、Fade ease、Host 池复用。
    /// </summary>
    /// <remarks>
    /// 自建隔离：直接构造 <see cref="UnityAudioBackend"/> 并 Initialize，不依赖完整 GameEntry 启动链。
    /// </remarks>
    [TestFixture]
    public sealed class AudioServicePlayModeTests
    {
        private GameObject _root;
        private UnityAudioBackend _handler;
        private AudioClip _clip;

        [SetUp]
        public void SetUp()
        {
            GameTime.StartFrame();
            _root = new GameObject("[AudioPlayModeTest]");
            Object.DontDestroyOnLoad(_root);
            // 必须有 Listener，否则 AudioSource 行为异常
            _root.AddComponent<AudioListener>();

            // 2 秒 clip，避免首帧自然播完
            _clip = AudioClip.Create("test_tone", 44100 * 2, 1, 44100, false);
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
            if (_handler != null)
            {
                _handler.StopAll(0f);
            }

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
        }

        private static AudioPlayRequest MakeRequest(int id, EAudioTrack track = EAudioTrack.Sfx, EAudioPlayFlags flags = EAudioPlayFlags.DoNotAutoRecycle)
        {
            return new AudioPlayRequest(id, 1f, 1f, track, 128, flags);
        }

        private AudioHandle PlayClip(int id)
        {
            return _handler.Play(_clip, MakeRequest(id), null);
        }

        [UnityTest]
        public IEnumerator PlayClip_HandleIsValid_AndAutoReleasesAfterStop()
        {
            if (!Application.isPlaying) Assert.Ignore("需要 PlayMode");

            var categories = _handler.AudioCategories;
            if (categories == null || categories.Length == 0)
            {
                Assert.Ignore(AudioGroupIgnoreReasons.SkipOrTestHost("跳过真实播放集成测试"));
            }

            AudioHandle handle = PlayClip(1001);
            Assert.AreNotEqual(AudioHandle.Invalid, handle, "播放应返回有效句柄");

            yield return null;
            _handler.Tick(Time.unscaledDeltaTime, Time.unscaledDeltaTime);

            Assert.IsTrue(_handler.IsPlaying(handle), "首帧后应处于播放中");
            Assert.IsNotNull(_handler.GetAgentByHandle(handle));

            _handler.Stop(handle, 0f);
            yield return null;
            _handler.Tick(Time.unscaledDeltaTime, Time.unscaledDeltaTime);

            Assert.IsTrue(_handler.IsStopped(handle), "Stop 后应视为停止");
            Assert.IsNull(_handler.GetAgentByHandle(handle), "End 后句柄应自动释放，不再映射");
        }

        /// <summary>
        /// 回归：Bind 必须同时写入注册表与 Agent 侧句柄，否则世代校验恒失败、循环音无法 Stop。
        /// </summary>
        [UnityTest]
        public IEnumerator Play_BindsAgentHandle_StopActuallyStops()
        {
            if (!Application.isPlaying) Assert.Ignore("需要 PlayMode");
            var categories = _handler.AudioCategories;
            if (categories == null || categories.Length == 0)
            {
                Assert.Ignore(AudioGroupIgnoreReasons.Skip("跳过"));
            }

            var flags = EAudioPlayFlags.DoNotAutoRecycle | EAudioPlayFlags.Loop;
            AudioHandle handle = _handler.Play(_clip, MakeRequest(5001, EAudioTrack.Sfx, flags), null);
            Assert.AreNotEqual(AudioHandle.Invalid, handle, "循环音播放应返回有效句柄");

            yield return null;
            _handler.Tick(Time.unscaledDeltaTime, Time.unscaledDeltaTime);

            var agent = _handler.GetAgentByHandle(handle);
            Assert.IsNotNull(agent, "Play 后世代校验必须通过（Agent 侧句柄已绑定）");
            Assert.AreEqual(handle, agent.CurrentHandle, "注册表句柄与 Agent 侧句柄应一致");
            Assert.IsTrue(_handler.IsPlaying(handle));

            _handler.Stop(handle, 0f);
            yield return null;
            _handler.Tick(Time.unscaledDeltaTime, Time.unscaledDeltaTime);

            Assert.IsTrue(_handler.IsStopped(handle), "Stop 应从注册表释放句柄");
            Assert.IsNull(_handler.GetAgentByHandle(handle));
            Assert.AreEqual(AudioHandle.Invalid, agent.CurrentHandle, "释放后 Agent 侧句柄应清零");

            bool stillPlaying = agent.AudioResource != null && agent.AudioResource.isPlaying;
            Assert.IsFalse(stillPlaying, "Stop 后 AudioSource 不应仍在播（杜绝孤儿循环音）");
        }

        /// <summary>
        /// 回归：自然结束计时必须走 unscaled 时间——<c>timeScale=0</c> 时 AudioSource 仍按真实时间播完，agent 必须检测结束并自动释放句柄。
        /// </summary>
        /// <remarks>
        /// Duration 必须按 unscaled 累加，否则暂停中结束的句柄会永久悬挂、通道不可复用。
        /// </remarks>
        [UnityTest]
        public IEnumerator NaturalEnd_AtZeroTimeScale_ReleasesHandle()
        {
            if (!Application.isPlaying) Assert.Ignore("需要 PlayMode");
            var categories = _handler.AudioCategories;
            if (categories == null || categories.Length == 0)
            {
                Assert.Ignore(AudioGroupIgnoreReasons.Skip("跳过"));
            }

            // 0.2s 短 clip：真实播放时长 0.2s + 默认淡出 0.2s
            var shortClip = AudioClip.Create("short_tone", 8820, 1, 44100, false);
            var data = new float[8820];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = Mathf.Sin(i * 0.05f) * 0.1f;
            }

            shortClip.SetData(data, 0);

            AudioHandle handle = _handler.Play(shortClip, MakeRequest(6001), null);
            Assert.AreNotEqual(AudioHandle.Invalid, handle, "短音播放应返回有效句柄");

            // 模拟 timeScale=0：scaled=0 / unscaled 真实推进。修复前 Duration 按第一个参数累加，永不触发结束。
            float realElapsed = 0f;
            while (realElapsed < 1.0f && !_handler.IsStopped(handle))
            {
                float realDelta = Time.unscaledDeltaTime;
                realElapsed += realDelta;
                // Player 测试宿主无框架自启：显式采样帧时间，淡出按 GameTime.unscaledTime 推进。
                GameTime.StartFrame();
                _handler.Tick(0f, realDelta);
                yield return null;
            }

            Object.Destroy(shortClip);

            Assert.IsTrue(_handler.IsStopped(handle), "timeScale=0 下非循环音播完后必须自动结束并释放句柄");
            Assert.IsNull(_handler.GetAgentByHandle(handle), "句柄映射应已自动清除，通道可复用");
        }
    }
}
