using System;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音效外观分部：句柄级控制、查询与音量过渡。
    /// </summary>
    public static partial class AudioService
    {
        #region 音频控制 [AUDIO CONTROLS]

        /// <summary>
        /// 暂停指定句柄的音频。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Pause(ulong handle) => Internal_PeekHandler()?.Pause(handle);

        /// <summary>
        /// 恢复播放指定句柄的音频。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Unpause(ulong handle) => Internal_PeekHandler()?.Unpause(handle);

        /// <summary>
        /// 停止指定句柄的音频。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Stop(ulong handle, float fadeoutDuration = AudioAgent.FADEOUT_DEFAULT_DURATION) => Internal_PeekHandler()?.Stop(handle, fadeoutDuration);

        /// <summary>
        /// 设置指定句柄声部的基础音高（不含音轨倍率），并按当前音轨倍率重算实际音高。
        /// </summary>
        /// <remarks>Unity 后端走 Agent；中间件后端按声部表直推原生实例（桥接 <see cref="Middleware.IAudioMiddlewareBridge.SetInstancePitch"/>）。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SetPitch(ulong handle, float pitch) => Internal_PeekHandler()?.SetVoicePitch(handle, pitch);

        #endregion 音频控制 [AUDIO CONTROLS]

        #region 获取 [FIND]

        /// <summary>
        /// 对每个匹配 ID 的 AudioAgent 执行操作（零分配）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ForEachAgentByID(int id, Action<AudioAgent> action) => Internal_PeekHandler()?.ForEachAgentByID(id, action);

        /// <summary>
        /// 对每个匹配 Clip 的 AudioAgent 执行操作（零分配）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ForEachAgentByClip(AudioClip clip, Action<AudioAgent> action) => Internal_PeekHandler()?.ForEachAgentByClip(clip, action);

        /// <summary>
        /// 对每个匹配 ID 的 AudioHandle 执行操作（零分配）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ForEachHandleByID(int id, Action<ulong> action) => Internal_PeekHandler()?.ForEachHandleByID(id, action);

        /// <summary>
        /// 返回当前正在播放的指定 clip 数量。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int CurrentlyPlayingCount(AudioClip clip) => Internal_PeekHandler()?.CurrentlyPlayingCount(clip) ?? 0;

        /// <summary>
        /// 通过句柄获取 AudioAgent（用于访问 AudioResource 等内部属性）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AudioAgent GetAgentByHandle(ulong handle) => Internal_PeekHandler()?.GetAgentByHandle(handle);

        /// <summary>
        /// 检查指定句柄的音频是否正在播放。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsPlaying(ulong handle) => Internal_PeekHandler()?.IsPlaying(handle) ?? false;

        /// <summary>
        /// 检查指定句柄的音频是否已停止。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsStopped(ulong handle) => Internal_PeekHandler()?.IsStopped(handle) ?? true;

        /// <summary>
        /// 移除已停止音频的句柄映射。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ReleaseHandle(ulong handle) => Internal_PeekHandler()?.ReleaseHandle(handle);

        /// <summary>
        /// 对指定 ID 的音频进行音量过渡（零 lambda 分配）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void PlayFade(int id, float duration, float finalVolume, TweenEase ease = default) =>
            Internal_PeekHandler()?.PlayFadeByID(id, duration, finalVolume, ease);

        /// <summary>
        /// 停止指定 ID 音频的音量过渡（零 lambda 分配）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopFade(int id) => Internal_PeekHandler()?.StopFadeByID(id);

        #endregion 获取 [FIND]

        #region 过渡 [FADES]

        /// <summary>
        /// 在指定的持续时间内，淡入 Master 音轨到最终音量。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void FadeMasterTrack(float duration, float initialVolume = 0f, float finalVolume = 1f, TweenEase tweenEase = default) =>
            Internal_PeekHandler()?.FadeMasterTrack(duration, initialVolume, finalVolume, tweenEase);

        /// <summary>
        /// 停止 Master 音轨上所有当前的淡化（Fade）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopFadeMasterTrack() => Internal_PeekHandler()?.StopFadeMasterTrack();

        /// <summary>
        /// 在指定的持续时间内，淡入整个音轨到最终音量。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void FadeTrack(EAudioTrack track, float duration, float initialVolume = 0f, float finalVolume = 1f, TweenEase tweenEase = default) =>
            Internal_PeekHandler()?.FadeTrack(track, duration, initialVolume, finalVolume, tweenEase);

        /// <summary>
        /// 停止指定音轨上所有当前的淡化（Fade）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopFadeTrack(EAudioTrack track) => Internal_PeekHandler()?.StopFadeTrack(track);

        /// <summary>
        /// 对指定句柄的音频进行音量过渡。
        /// </summary>
        /// <remarks>使用手动过渡系统，完全零 GC。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void FadeAudio(ulong handle, float duration, float initialVolume, float finalVolume, TweenEase tweenEase) =>
            Internal_PeekHandler()?.FadeAudio(handle, duration, initialVolume, finalVolume, tweenEase);

        /// <summary>
        /// 停止指定句柄音频上所有当前的淡化（Fade）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopFadeAudio(ulong handle) => Internal_PeekHandler()?.StopFadeAudio(handle);

        /// <summary>
        /// 检查指定句柄的音频是否正在过渡中。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool SoundIsFadingOut(ulong handle) => Internal_PeekHandler()?.SoundIsFadingOut(handle) ?? false;

        #endregion 过渡 [FADES]
    }
}
