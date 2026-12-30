using Moirai.Atropos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using Moirai.Atropos;

namespace Service.Audio
{
    /// <summary>
    /// Audio 服务生产级契约测试：句柄语义、Voice Stealing 约定、通道硬上限、播放选项工厂。
    /// </summary>
    public sealed class AudioServiceProductionContractTests
    {
        [SetUp]
        public void SetUp()
        {
            // 降级断言的前提是干净槽（暖链会跨夹具填槽，见 testing.md 夹具与隔离）
            Moirai.Atropos.Audio.AudioService.Internal_UseHandler(null);
        }

        #region 通道硬上限 [CHANNEL CAP]

        [Test]
        public void AudioGroupConfig_ChannelCeiling_IsBoundedAndPerTrack()
        {
            // 上限写死时主机/移动无法各取所需，故必须按音轨配置且有界
            var config = new AudioGroupConfig();
            Assert.AreEqual(AudioGroupConfig.HARD_CHANNEL_CEILING_DEFAULT, config.MaxChannelCeiling,
                "未配置（含改前老资产缺字段）必须落到历史值 32");

            SetCeiling(config, 64);
            Assert.AreEqual(64, config.MaxChannelCeiling);

            SetCeiling(config, 0);
            Assert.AreEqual(AudioGroupConfig.HARD_CHANNEL_CEILING_DEFAULT, config.MaxChannelCeiling,
                "写坏成 0 不得把扩展直接锁死");

            SetCeiling(config, -1);
            Assert.AreEqual(AudioGroupConfig.HARD_CHANNEL_CEILING_DEFAULT, config.MaxChannelCeiling);

            SetCeiling(config, 4096);
            Assert.AreEqual(AudioGroupConfig.HARD_CHANNEL_CEILING_MAX, config.MaxChannelCeiling,
                "越界一律削到天花板，不做静默放大");
        }

        private static void SetCeiling(AudioGroupConfig config, int value) => config.m_MaxChannelCeiling = value;

        #endregion 通道硬上限 [CHANNEL CAP]

        #region 播放选项热路径约定 [PLAY OPTIONS CONTRACT]

        [Test]
        public void AudioPlayRequest_IsExactly16Bytes()
        {
            Assert.AreEqual(16, System.Runtime.InteropServices.Marshal.SizeOf<AudioPlayRequest>(),
                "热路径请求必须 16 字节");
        }

        [Test]
        public void AudioPlayOptions_SoloMode_MapsOneExclusiveFlag()
        {
            var options = AudioPlayOptions.Default;

            options.SoloMode = EAudioSoloMode.None;
            var none = options.ToRequest();
            Assert.IsFalse(none.SoloSingleTrack);
            Assert.IsFalse(none.SoloAllTracks);

            options.SoloMode = EAudioSoloMode.SingleTrack;
            var single = options.ToRequest();
            Assert.IsTrue(single.SoloSingleTrack);
            Assert.IsFalse(single.SoloAllTracks);

            options.SoloMode = EAudioSoloMode.AllTracks;
            var all = options.ToRequest();
            Assert.IsFalse(all.SoloSingleTrack);
            Assert.IsTrue(all.SoloAllTracks);
        }

        #endregion 播放选项热路径约定 [PLAY OPTIONS CONTRACT]

        #region 句柄语义 [HANDLE SEMANTICS]

        [Test]
        public void InvalidHandle_IsTreatedAsStopped()
        {
            Moirai.Atropos.Audio.AudioService.Internal_UseHandler(new UnityAudioBackend());
            try
            {
                Assert.IsFalse(GameApp.Audio.IsPlaying(AudioHandle.Invalid));
                Assert.IsTrue(GameApp.Audio.IsStopped(AudioHandle.Invalid));
            }
            finally
            {
                Moirai.Atropos.Audio.AudioService.Internal_UseHandler(null);
            }
        }

        #endregion 句柄语义 [HANDLE SEMANTICS]

        #region Fade 委托 [FADE DELEGATE CONTRACT]

        #endregion Fade 委托 [FADE DELEGATE CONTRACT]

        #region 场景停音策略 [SCENE LOAD POLICY]

        [Test]
        public void SceneLoad_Single_AlwaysStopsNonPersistent()
        {
            Assert.IsTrue(AudioBackendPolicy.ShouldStopNonPersistentOnSceneLoad(LoadSceneMode.Single),
                "Single 整景切换必须停非持久音");
        }

        #endregion 场景停音策略 [SCENE LOAD POLICY]
    }
}
