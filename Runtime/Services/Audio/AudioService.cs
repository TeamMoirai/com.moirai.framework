using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音效管理外观（Facade）：统一静态访问入口 + 后端实例公共缓存 + 常用功能高层封装。
    /// </summary>
    /// <remarks>
    /// 容器是唯一事实源：settings 选出的后端 handler（<see cref="UnityAudioBackend"/> / 中间件家族）作为 <see cref="IAudioService"/> <br />
    /// 契约服务注册进 <see cref="GameServices"/>， <br />
    /// 本类缓存该实例（<c>Handler</c> 懒链注册结果回填，槽位 ≡ 容器实例）并把后端基础 API 组合成播放/音轨/混音等常用功能； <br />
    /// 服务互调与测试注入经 <c>GameServices.GetRequiredService&lt;IAudioService&gt;()</c> 解析到真实现。 <br />
    /// 未显式设置处理器时懒链优先从 <see cref="AudioServiceSettings"/> 解析，未配置则回退 <see cref="CreateDefaultHandler"/>； <br />
    /// Handler 属性由 <c>ProviderHandlerHostGenerator</c> 源生成器生成（线程安全懒加载 + 绑定即注册）。
    /// </remarks>
    [ProviderHandlerHost(typeof(IAudioService), typeof(UnityAudioBackend))]
    public static partial class AudioService
    {
        #region 生命周期钩子 [LIFECYCLE HOOKS]

        /// <summary>
        /// 从 <see cref="AudioServiceSettings"/> 解析音频处理器（懒链 settings 来源；注册与缓存回填由生成代码完成）。
        /// </summary>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IAudioService GetHandlerFromSettings() => AudioServiceSettings.AudioServiceHandler;

        #endregion 生命周期钩子 [LIFECYCLE HOOKS]

        #region 属性 [PROPERTIES]
        
        /// <summary>音频混响器。</summary>
        public static AudioMixer AudioMixer => Internal_PeekHandler()?.AudioMixer;

        /// <summary>实例化根节点。</summary>
        public static Transform InstanceRoot
        {
            get => Internal_PeekHandler()?.InstanceRoot;
            set
            {
                if (Internal_PeekHandler() == null) return;
                Internal_PeekHandler().InstanceRoot = value;
            }
        }

        /// <summary>资源句柄池（只读视图），包装后端原生句柄/租约。</summary>
        /// <remarks>条目增删与租约释放由服务内部配对管理（<see cref="PutInAudioPool"/>/<see cref="RemoveClipFromPool"/>/ <br />
        /// <see cref="CleanAudioPool"/>）， <br />
        /// 外部请勿直接改写。</remarks>
        public static IReadOnlyDictionary<string, object> AssetHandlePool => Internal_PeekHandler()?.AssetHandlePool;

        #endregion 属性 [PROPERTIES]

        #region 服务方法 [SERVICE METHOD]

        /// <summary>
        /// 重启音频服务。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Restart() => Internal_PeekHandler()?.Restart();

        #endregion 服务方法 [SERVICE METHOD]
    }
}
