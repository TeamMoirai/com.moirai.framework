using System.Runtime.CompilerServices;

using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI
{
    /// <summary>
    /// UI 服务注册描述符：仅保留 settings 解析与容器预热所需的装配入口，用户面经 <see cref="GameApp.UI"/> 访问。
    /// </summary>
    [ProviderHandlerHost(typeof(IUIService))]
    internal static partial class UIService
    {
        /// <summary>
        /// 复用已登记的 UI 服务实例，否则按设置构建。
        /// </summary>
        /// <returns>待注册的 UI 服务实例；不为 <c>null</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static IUIService GetHandlerFromSettings() => UIBackendAssembly.Resolve();
    }
}
