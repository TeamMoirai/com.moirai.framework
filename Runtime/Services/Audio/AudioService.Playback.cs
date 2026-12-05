using System.Runtime.CompilerServices;
using UnityEngine;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音效外观分部：播放入口与音轨 / 全局播放控制。
    /// </summary>
    public static partial class AudioService
    {
        #region 播放音频 [PLAY AUDIO]

        /// <summary>
        /// 播放音频，返回服务自维护的音频句柄。
        /// </summary>
        /// <remarks>每次播放从池取一份冷参并写全 AudioSource 空间整形；热路径连发改用 <see cref="AudioPlayRequest"/> 重载（cold 传 null 即零堆对象）。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong Play(AudioClip clip, in AudioPlayOptions options) =>
            Internal_PeekHandler()?.Play(clip, options) ?? 0UL;

        /// <summary>
        /// 16 字节热请求 + 冷参数播放（推荐热路径 API）。
        /// </summary>
        /// <remarks>
        /// <paramref name="cold"/> 为 null 时零堆对象，且不写 AudioSource 空间整形，语义见 <see cref="AudioPlayColdParams"/>。<br />
        /// 非 null 时所有权转移给服务：调用方不得再使用或自行归还，同一实例也不可在上一次播放结束前重复投递。<br />
        /// 每次播放都要带空间整形与淡入/时间参数时改走 <see cref="AudioPlayOptions"/> 门面。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong Play(AudioClip clip, in AudioPlayRequest request, AudioPlayColdParams cold = null) =>
            Internal_PeekHandler()?.Play(clip, request, cold) ?? 0UL;

        /// <summary>
        /// 在指定位置播放音频（常用 3D SFX 入口）；其余参数从 <see cref="AudioPlayOptions.Create(EAudioTrack)"/> 起覆盖。
        /// </summary>
        public static ulong Play(AudioClip clip, EAudioTrack track, Vector3 location, float volume = 1, bool loop = false)
        {
            AudioPlayOptions options = AudioPlayOptions.Create(track);
            options.Location = location;
            options.Volume = volume;
            options.Loop = loop;
            return Internal_PeekHandler()?.Play(clip, options) ?? 0UL;
        }

        /// <summary>
        /// 播放音频，返回服务自维护的音频句柄。
        /// </summary>
        /// <remarks>默认异步加载；同步加载（<paramref name="bAsync"/>=false）会阻塞主线程，仅限启动期/预加载场景使用。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong Play(string path, in AudioPlayOptions options, bool bAsync = true) =>
            Internal_PeekHandler()?.Play(path, options, bAsync) ?? 0UL;
        
        /// <summary>
        /// 在指定位置播放音频（常用 3D SFX 入口）；其余参数从 <see cref="AudioPlayOptions.Create(EAudioTrack)"/> 起覆盖。
        /// </summary>
        /// <remarks>默认异步加载；同步加载（<paramref name="bAsync"/>=false）会阻塞主线程，仅限启动期/预加载场景使用。</remarks>
        public static ulong Play(string path, EAudioTrack track, Vector3 location, float volume = 1, bool loop = false, bool bAsync = true)
        {
            AudioPlayOptions options = AudioPlayOptions.Create(track);
            options.Location = location;
            options.Volume = volume;
            options.Loop = loop;
            return Internal_PeekHandler()?.Play(path, options, bAsync) ?? 0UL;
        }

        #endregion 播放音频 [PLAY AUDIO]

        #region 音轨控制 [TRACK CONTROLS]

        /// <summary>
        /// 暂停某类音频的播放。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void PauseTrack(EAudioTrack track) => Internal_PeekHandler()?.PauseTrack(track);

        /// <summary>
        /// 恢复某类音频的播放。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void UnpauseTrack(EAudioTrack track) => Internal_PeekHandler()?.UnpauseTrack(track);

        /// <summary>
        /// 如果指定音轨当前处于暂停状态则返回 <c>true</c>，否则返回 <c>false</c>。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsPaused(EAudioTrack track) => Internal_PeekHandler()?.IsPaused(track) ?? false;

        /// <summary>
        /// 停止某类音频的播放。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopTrack(EAudioTrack track, float fadeoutDuration = AudioAgent.FADEOUT_DEFAULT_DURATION) => Internal_PeekHandler()?.StopTrack(track, fadeoutDuration);

        #endregion 音轨控制 [TRACK CONTROLS]

        #region 所有音频控制 [ALL AUDIO CONTROLS]

        /// <summary>
        /// 暂停所有音频。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void PauseAll() => Internal_PeekHandler()?.PauseAll();

        /// <summary>
        /// 恢复所有音频。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void UnpauseAll() => Internal_PeekHandler()?.UnpauseAll();

        /// <summary>
        /// 停止所有音频。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopAll(float fadeoutDuration = AudioAgent.FADEOUT_DEFAULT_DURATION) => Internal_PeekHandler()?.StopAll(fadeoutDuration);

        /// <summary>
        /// 停止除持久性音频之外的所有音频。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopAllButPersistent(float fadeoutDuration = AudioAgent.FADEOUT_DEFAULT_DURATION) => Internal_PeekHandler()?.StopAllButPersistent(fadeoutDuration);

        /// <summary>
        /// 停止所有循环音频。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopAllLooping(float fadeoutDuration = AudioAgent.FADEOUT_DEFAULT_DURATION) => Internal_PeekHandler()?.StopAllLooping(fadeoutDuration);

        /// <summary>
        /// 停止匹配用户 ID 的全部音频（零 lambda）。用于分层 BGM 同 ID 替换，不影响其它 ID。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopByID(int id, float fadeoutDuration = AudioAgent.FADEOUT_DEFAULT_DURATION) => Internal_PeekHandler()?.StopByID(id, fadeoutDuration);

        #endregion 所有音频控制 [ALL AUDIO CONTROLS]
    }
}
