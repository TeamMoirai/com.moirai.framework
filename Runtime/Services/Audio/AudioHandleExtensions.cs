using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// <see cref="AudioHandle"/> 句柄扩展（经 <see cref="GameApp.TryGet{T}(out T)"/> 解析当前世界）。
    /// </summary>
    /// <remarks>
    /// 句柄操作与清理路径在服务未就绪或关停期仍会被调用：未就绪时写操作空操作、读操作返回安全默认值，不抛 <see cref="System.InvalidOperationException"/>。
    /// </remarks>
    public static class AudioHandleExtensions
    {
        /// <summary>停止声部（默认淡出时长）。</summary>
        public static void Stop(this AudioHandle handle, float fadeoutDuration = AudioAgent.FADEOUT_DEFAULT_DURATION)
        {
            if (handle.IsValid && GameApp.TryGet<IAudioService>(out IAudioService audio))
            {
                audio.Stop(handle, fadeoutDuration);
            }
        }

        /// <summary>暂停声部。</summary>
        public static void Pause(this AudioHandle handle)
        {
            if (handle.IsValid && GameApp.TryGet<IAudioService>(out IAudioService audio))
            {
                audio.Pause(handle);
            }
        }

        /// <summary>恢复声部。</summary>
        public static void Unpause(this AudioHandle handle)
        {
            if (handle.IsValid && GameApp.TryGet<IAudioService>(out IAudioService audio))
            {
                audio.Unpause(handle);
            }
        }

        /// <summary>声部是否仍在播放（服务未就绪返回 <c>false</c>）。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsPlaying(this AudioHandle handle) =>
            handle.IsValid && GameApp.TryGet<IAudioService>(out IAudioService audio) && audio.IsPlaying(handle);

        /// <summary>声部是否已停止（服务未就绪按已停止处理）。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsStopped(this AudioHandle handle) =>
            !handle.IsValid || !GameApp.TryGet<IAudioService>(out IAudioService audio) || audio.IsStopped(handle);

        /// <summary>释放声部句柄并停止播放。</summary>
        public static void Release(this AudioHandle handle)
        {
            if (handle.IsValid && GameApp.TryGet<IAudioService>(out IAudioService audio))
            {
                audio.ReleaseHandle(handle);
            }
        }
    }
}
