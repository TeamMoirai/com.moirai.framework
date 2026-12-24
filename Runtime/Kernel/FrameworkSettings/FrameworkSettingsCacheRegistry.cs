using System;
using System.Collections.Generic;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 设置实例缓存的会话级清理登记中心（关闭 Domain Reload 时按 Play 会话清理各 CRTP 静态实例引用）。
    /// </summary>
    /// <remarks>
    /// 各 <see cref="FrameworkSettings{T}"/> 封闭泛型在静态构造时登记一次清理回调；登记列表跨 Play 会话保留， <br />
    /// 进入 Play（SubsystemRegistration）与编辑器回到 EditMode 时统一触发清理，避免上一会话的代码默认值实例滞留到下一宿主态。 <br />
    /// 仅主线程访问：登记在类型初始化、触发在生命周期钩子。
    /// </remarks>
    internal static class FrameworkSettingsCacheRegistry
    {
        private static readonly List<Action> s_ClearCallbacks = new List<Action>();

        static FrameworkSettingsCacheRegistry()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged += OnEditorPlayModeChanged;
#endif
        }

        /// <summary>
        /// 登记一条缓存清理回调；返回的令牌释放时注销该回调（幂等）。
        /// </summary>
        internal static IDisposable Register(Action clearCallback)
        {
            if (clearCallback == null) throw new ArgumentNullException(nameof(clearCallback));
            s_ClearCallbacks.Add(clearCallback);
            return new Registration(clearCallback);
        }

        /// <summary>
        /// 调用当前全部存活登记回调，清空对应设置静态缓存。
        /// </summary>
        internal static void ResetAllCachedInstances()
        {
            for (int i = 0; i < s_ClearCallbacks.Count; i++)
            {
                s_ClearCallbacks[i]?.Invoke();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnSubsystemRegistration()
        {
            ResetAllCachedInstances();
        }

#if UNITY_EDITOR
        private static void OnEditorPlayModeChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.EnteredEditMode)
                ResetAllCachedInstances();
        }
#endif

        private sealed class Registration : IDisposable
        {
            private readonly Action _callback;
            private bool _disposed;

            public Registration(Action callback)
            {
                _callback = callback;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                s_ClearCallbacks.Remove(_callback);
            }
        }
    }
}
