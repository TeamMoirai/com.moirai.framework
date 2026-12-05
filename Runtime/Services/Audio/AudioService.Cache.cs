using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音效外观分部：Clip 缓存与预载。
    /// </summary>
    public static partial class AudioService
    {
        #region 资源池与预载 [ASSET POOL]

        /// <summary>
        /// 预先加载 <c>AudioClip</c>，并放入对象池。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void PutInAudioPool(List<string> list) => Internal_PeekHandler()?.PutInAudioPool(list);

        /// <summary>
        /// 将部分 <c>AudioClip</c> 从对象池移出。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void RemoveClipFromPool(List<string> list) => Internal_PeekHandler()?.RemoveClipFromPool(list);

        /// <summary>
        /// 清空 <c>AudioClip</c> 的对象池。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void CleanAudioPool() => Internal_PeekHandler()?.CleanAudioPool();

        /// <summary>
        /// 预加载地址（默认 Pin 常驻；Lease 保留 + 缓存）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Preload(string address, EAudioCachePolicy policy = EAudioCachePolicy.Pin) =>
            Internal_PeekHandler()?.Preload(address, policy) ?? false;

        /// <summary>
        /// 异步预加载地址。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void PreloadAsync(string address, EAudioCachePolicy policy = EAudioCachePolicy.Pin,
            Action<bool> completed = null) =>
            Internal_PeekHandler()?.PreloadAsync(address, policy, completed);

        /// <summary>
        /// 卸载地址缓存（force=true 忽略引用计数）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool UnloadClipCache(string address, bool force = false) =>
            Internal_PeekHandler()?.UnloadClipCache(address, force) ?? false;

        /// <summary>
        /// 清空 Clip 缓存（force=true 连 Pin 一并清）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ClearClipCache(bool force = false) => Internal_PeekHandler()?.ClearClipCache(force);

        #endregion 资源池与预载 [ASSET POOL]
    }
}
