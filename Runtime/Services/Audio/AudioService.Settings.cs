using System;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音效外观分部：音轨音量 / 音高 / 静音与配置读写。
    /// </summary>
    public static partial class AudioService
    {
        #region 音轨状态 [TRACK STATUS]

        /// <summary>所有音轨。</summary>
        public static AudioCategory[] AudioCategories => Internal_PeekHandler()?.AudioCategories;

        /// <summary>主音轨（总音量）音量。</summary>
        /// <remarks>0-1</remarks>
        public static float MasterVolume
        {
            get => Internal_PeekHandler()?.MasterVolume ?? 0f;
            set
            {
                if (Internal_PeekHandler() == null) return;
                Internal_PeekHandler().MasterVolume = value;
            }
        }

        /// <summary>主音轨（总音量）静音。</summary>
        public static bool MasterMute
        {
            get => Internal_PeekHandler()?.MasterMute ?? false;
            set
            {
                if (Internal_PeekHandler() == null) return;
                Internal_PeekHandler().MasterMute = value;
            }
        }

        /// <summary>
        /// 获取指定音轨的音量。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetTrackVolume(EAudioTrack track) => Internal_PeekHandler()?.GetTrackVolume(track) ?? 0f;

        /// <summary>
        /// 设置指定音轨的音量。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SetTrackVolume(EAudioTrack track, float volume) => Internal_PeekHandler()?.SetTrackVolume(track, volume);

        /// <summary>
        /// 获取指定音轨的音高倍率（运行期，默认 1）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetTrackPitch(EAudioTrack track) => Internal_PeekHandler()?.GetTrackPitch(track) ?? AudioGroupConfig.DEFAULT_PITCH;

        /// <summary>
        /// 设置指定音轨的音高倍率，正在播放的声部会按新倍率重算音高。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SetTrackPitch(EAudioTrack track, float pitch) => Internal_PeekHandler()?.SetTrackPitch(track, pitch);

        /// <summary>
        /// 把所有音轨的音高倍率重置为 1。
        /// </summary>
        public static void ResetAllTrackPitches()
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            var tracks = (EAudioTrack[])Enum.GetValues(typeof(EAudioTrack));
            for (int i = 0; i < tracks.Length; i++)
            {
                handler.SetTrackPitch(tracks[i], AudioGroupConfig.DEFAULT_PITCH);
            }
        }

        /// <summary>
        /// 获取指定音轨的静音状态。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool GetTrackMute(EAudioTrack track) => Internal_PeekHandler()?.GetTrackMute(track) ?? false;

        /// <summary>
        /// 设置指定音轨的静音状态。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SetTrackMute(EAudioTrack track, bool mute) => Internal_PeekHandler()?.SetTrackMute(track, mute);

        /// <summary>
        /// 写入配置。
        /// </summary>
        /// <remarks>如果需要保存，直接调用 <see cref="GameSettings.Save"/></remarks>
        public static void SetSettings()
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            handler.SetMasterSettings();

            var categories = handler.AudioCategories;
            if (categories == null) return;

            foreach (var category in categories)
            {
                category?.SetSettings();
            }
        }

        /// <summary>
        /// 加载配置。
        /// </summary>
        public static void LoadSettings()
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            handler.LoadMasterSettings();

            var categories = handler.AudioCategories;
            if (categories == null) return;

            foreach (var category in categories)
            {
                category?.LoadSettings();
            }
        }

        /// <summary>
        /// 移除设置。
        /// </summary>
        public static void RemoveSetting()
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            handler.RemoveMasterSetting();

            var categories = handler.AudioCategories;
            if (categories == null) return;

            foreach (var category in categories)
            {
                category?.RemoveSetting();
            }
        }

        #endregion 音轨状态 [TRACK STATUS]
    }
}
