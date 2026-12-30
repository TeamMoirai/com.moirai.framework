using System;
using UnityEngine;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// <see cref="IAudioService"/> 的便捷重载与旧门面命名兼容扩展。
    /// </summary>
    public static class AudioServiceExtensions
    {
        /// <summary>在指定位置播放音频（常用 3D SFX 入口）。</summary>
        public static AudioHandle Play(this IAudioService audio, AudioClip clip, EAudioTrack track, Vector3 location, float volume = 1, bool loop = false)
        {
            AudioPlayOptions options = AudioPlayOptions.Create(track);
            options.Location = location;
            options.Volume = volume;
            options.Loop = loop;
            return audio.Play(clip, options);
        }

        /// <summary>在指定位置播放音频（常用 3D SFX 入口）。</summary>
        public static AudioHandle Play(this IAudioService audio, string path, EAudioTrack track, Vector3 location, float volume = 1, bool loop = false, bool bAsync = true)
        {
            AudioPlayOptions options = AudioPlayOptions.Create(track);
            options.Location = location;
            options.Volume = volume;
            options.Loop = loop;
            return audio.Play(path, options, bAsync);
        }

        /// <summary>设置指定句柄声部的基础音高（不含音轨倍率）。</summary>
        public static void SetPitch(this IAudioService audio, AudioHandle handle, float pitch) => audio.SetVoicePitch(handle, pitch);

        /// <summary>对指定 ID 的音频进行音量过渡。</summary>
        public static void PlayFade(this IAudioService audio, int id, float duration, float finalVolume, TweenEase ease = default)
            => audio.PlayFadeByID(id, duration, finalVolume, ease);

        /// <summary>停止指定 ID 音频的音量过渡。</summary>
        public static void StopFade(this IAudioService audio, int id) => audio.StopFadeByID(id);

        /// <summary>请求混音快照切换。</summary>
        public static bool RequestMixSnapshot(this IAudioService audio, EMixSnapshot snapshot, float blendSeconds = -1f, bool force = false)
            => AudioMixController.Request(snapshot, blendSeconds, force);

        /// <summary>回到默认混音快照。</summary>
        public static void ResetMixSnapshot(this IAudioService audio, float blendSeconds = -1f)
            => AudioMixController.ResetToDefault(blendSeconds);

        /// <summary>把所有音轨的音高倍率重置为 1。</summary>
        public static void ResetAllTrackPitches(this IAudioService audio)
        {
            var tracks = (EAudioTrack[])Enum.GetValues(typeof(EAudioTrack));
            for (int i = 0; i < tracks.Length; i++)
            {
                audio.SetTrackPitch(tracks[i], AudioGroupConfig.DEFAULT_PITCH);
            }
        }

        /// <summary>写入音频配置（主音轨与各音轨分类）。</summary>
        public static void SetSettings(this IAudioService audio)
        {
            audio.SetMasterSettings();
            AudioCategory[] categories = audio.AudioCategories;
            if (categories == null) return;
            for (int i = 0; i < categories.Length; i++) categories[i]?.SetSettings();
        }

        /// <summary>加载音频配置（主音轨与各音轨分类）。</summary>
        public static void LoadSettings(this IAudioService audio)
        {
            audio.LoadMasterSettings();
            AudioCategory[] categories = audio.AudioCategories;
            if (categories == null) return;
            for (int i = 0; i < categories.Length; i++) categories[i]?.LoadSettings();
        }

        /// <summary>移除音频配置（主音轨与各音轨分类）。</summary>
        public static void RemoveSetting(this IAudioService audio)
        {
            audio.RemoveMasterSetting();
            AudioCategory[] categories = audio.AudioCategories;
            if (categories == null) return;
            for (int i = 0; i < categories.Length; i++) categories[i]?.RemoveSetting();
        }
    }
}
