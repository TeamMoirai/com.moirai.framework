namespace Moirai.Atropos.ObjectPool
{
    /// <summary>
    /// 对象池服务注册描述符：仅保留 settings 解析与容器预热所需的装配入口，用户面经 <see cref="GameApp.ObjectPool"/> 访问。
    /// </summary>
    [ProviderHandlerHost(typeof(IObjectPoolService), typeof(DefaultObjectPoolBackend))]
    [UnityEngine.Scripting.Preserve]
    internal static partial class ObjectPoolService
    {
        /// <summary>
        /// 从 <see cref="ObjectPoolServiceSettings"/> 解析对象池处理器。
        /// </summary>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IObjectPoolService GetHandlerFromSettings()
        {
            return ObjectPoolServiceSettings.ObjectPoolServiceHandler;
        }

        /// <summary>
        /// 尝试解析实例身份（内部：租约包装）。
        /// </summary>
        internal static bool TryResolveInstance(UnityEngine.GameObject instance, out RuntimeObjectPool pool, out int slotIndex)
        {
            pool = null;
            slotIndex = -1;
            return Internal_PeekHandler() is IObjectPoolInternals internals && internals.TryResolveInstance(instance, out pool, out slotIndex);
        }
    }
}
