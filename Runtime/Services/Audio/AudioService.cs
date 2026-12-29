namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音频服务注册描述符：仅保留 settings 解析与容器预热所需的装配入口，用户面经 <see cref="GameApp.Audio"/> 访问。
    /// </summary>
    [ProviderHandlerHost(typeof(IAudioService), typeof(UnityAudioBackend))]
    internal static partial class AudioService
    {
        /// <summary>
        /// 从 <see cref="AudioServiceSettings"/> 解析音频处理器。
        /// </summary>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IAudioService GetHandlerFromSettings() => AudioServiceSettings.AudioServiceHandler;
    }
}
