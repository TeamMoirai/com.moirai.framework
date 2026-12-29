using Moirai.Atropos.Audio;
using NUnit.Framework;
using UnityEngine;

namespace Service.Audio
{
    /// <summary>
    /// AudioSpatialOptions 拆分契约：默认值对齐 Unity AudioSource 声学缺省、各播放选项工厂方法必须以声学默认初始化 Spatial、FromOptions 逐字段拷贝空间参数。
    /// </summary>
    /// <remarks>直 new 的零值结构体会把声源整形成「无多普勒、零衰减距离、无混响」，故工厂方法不得裸 new Spatial。</remarks>
    [TestFixture]
    public sealed class AudioSpatialOptionsTests
    {
        [Test]
        public void Default_MatchesUnityAcousticDefaults()
        {
            var d = AudioSpatialOptions.Default;

            Assert.AreEqual(0f, d.PanStereo, "默认声像居中");
            Assert.AreEqual(0f, d.SpatialBlend, "默认全 2D（对齐 Unity AudioSource 缺省）");
            Assert.AreEqual(1f, d.DopplerLevel, "对齐 Unity AudioSource dopplerLevel 缺省");
            Assert.AreEqual(0, d.Spread, "对齐 Unity AudioSource spread 缺省");
            Assert.AreEqual(AudioRolloffMode.Logarithmic, d.RolloffMode, "对齐 Unity AudioSource rolloffMode 缺省");
            Assert.AreEqual(1f, d.MinDistance, "对齐 Unity AudioSource minDistance 缺省");
            Assert.AreEqual(500f, d.MaxDistance, "对齐 Unity AudioSource maxDistance 缺省");
            Assert.AreEqual(1f, d.ReverbZoneMix, "对齐 Unity AudioSource reverbZoneMix 缺省");
            Assert.IsFalse(d.BypassEffects);
            Assert.IsFalse(d.BypassListenerEffects);
            Assert.IsFalse(d.BypassReverbZones);
            Assert.IsFalse(d.UseCustomRolloffCurve);
            Assert.IsNull(d.CustomRolloffCurve);
            Assert.IsFalse(d.UseSpatialBlendCurve);
            Assert.IsFalse(d.UseReverbZoneMixCurve);
            Assert.IsFalse(d.UseSpreadCurve);
        }

        [Test]
        public void OptionsFactories_InitializeSpatialDefaults()
        {
            // 回归锁：Create 系工厂此前的对象初始化器不写空间字段——拆分后若漏置
            // Spatial=Default，播出的声源将拿到「无多普勒、零衰减距离、无混响」的零值整形
            AssertSpatialDefaults(AudioPlayOptions.Default.Spatial, "Default");
            AssertSpatialDefaults(AudioPlayOptions.Create(EAudioTrack.Sfx).Spatial, "Create");
            AssertSpatialDefaults(AudioPlayOptions.CreateLooping(EAudioTrack.Music).Spatial, "CreateLooping");
            AssertSpatialDefaults(AudioPlayOptions.CreateWithFade(EAudioTrack.Music, 0.5f).Spatial, "CreateWithFade");
        }

        private static void AssertSpatialDefaults(AudioSpatialOptions spatial, string source)
        {
            Assert.AreEqual(1f, spatial.DopplerLevel, $"{source} 的空间缺省多普勒必须为 1");
            Assert.AreEqual(1f, spatial.MinDistance, $"{source} 的空间缺省最小距离必须为 1");
            Assert.AreEqual(500f, spatial.MaxDistance, $"{source} 的空间缺省最大距离必须为 500");
            Assert.AreEqual(1f, spatial.ReverbZoneMix, $"{source} 的空间缺省混响混合必须为 1");
            Assert.AreEqual(AudioRolloffMode.Logarithmic, spatial.RolloffMode, $"{source} 的空间缺省衰减必须为对数");
        }
    }
}
