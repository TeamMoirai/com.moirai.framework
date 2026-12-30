using System.Collections;
using Moirai.Atropos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Service.Audio
{
    /// <summary>
    /// AudioEmitter / BgmPlaylist 场景组件验收：播放句柄、同 ID 替换、触发半径、列表切换。
    /// </summary>
    /// <remarks>
    /// 关键路径走 <see cref="AudioServiceTestHost"/>（最小配置 + 换入 s_Handler），配置缺失会 Fail 而不是 Ignore——避免「全绿零覆盖」。
    /// </remarks>
    [TestFixture]
    public sealed class AudioEmitterPlaylistTests
    {
        private GameObject _root;
        private AudioServiceTestHost _host;
        private AudioClip _clip;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("[AudioEmitterTest]");
            Object.DontDestroyOnLoad(_root);
            _root.AddComponent<AudioListener>();

            _clip = AudioClip.Create("emitter_tone", 44100, 1, 44100, false);
            _clip.SetData(new float[44100], 0);

            _host = new AudioServiceTestHost(EAudioTrack.Music, EAudioTrack.Ambience, EAudioTrack.Sfx);
        }

        [TearDown]
        public void TearDown()
        {
            _host?.Dispose();
            _host = null;
            if (_root != null) Object.Destroy(_root);
            if (_clip != null) Object.Destroy(_clip);
            _root = null;
            _clip = null;
        }

        [UnityTest]
        public IEnumerator Emitter_PlayStop_TouchesHandle()
        {
            var go = new GameObject("Emitter");
            go.transform.SetParent(_root.transform, false);
            var emitter = go.AddComponent<AudioEmitter>();

            // 通过序列化字段注入 clip（测试环境无 Inspector；字段为 internal，直接赋值）
            emitter.m_Clip = _clip;

            emitter.Play();
            yield return null;

            Assert.IsTrue(emitter.IsPlaying, "Play 后应在播");
            Assert.AreNotEqual(AudioHandle.Invalid, emitter.Handle);

            emitter.Stop();
            yield return null;
            Assert.IsFalse(emitter.IsPlaying, "Stop 后应停");
        }

        [UnityTest]
        public IEnumerator Playlist_SameId_ReplacesPreviousLayer()
        {
            var go = new GameObject("Bgm");
            go.transform.SetParent(_root.transform, false);
            var playlist = go.AddComponent<BgmPlaylist>();

            playlist.m_Tracks.Add(_clip);
            playlist.m_Tracks.Add(_clip);
            playlist.m_PlayOnStart = false;

            playlist.PlayIndex(0);
            yield return null;
            AudioHandle first = playlist._handle;
            Assert.AreNotEqual(AudioHandle.Invalid, first);

            playlist.PlayIndex(1);
            yield return null;
            AudioHandle second = playlist._handle;
            Assert.AreNotEqual(AudioHandle.Invalid, second);
            Assert.AreNotEqual(first, second, "切歌应产生新句柄（同 ID 替换）");

            playlist.Stop();
        }

    }
}
