using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// UITK 后端工厂。
    /// </summary>
    public sealed class UITKBackendFactory : IUIBackendFactory
    {
        /// <summary>视图内容装载器。</summary>
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> _viewLoader;

        /// <summary>共享面板配置；空值由宿主创建。</summary>
        private readonly PanelSettings _panelSettings;

        /// <summary>
        /// 构造 UITK 后端工厂。
        /// </summary>
        /// <param name="viewLoader">视图内容装载器；空值使用生产装载器。</param>
        public UITKBackendFactory(
            Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> viewLoader = null)
            : this(viewLoader, null)
        {
        }

        /// <summary>
        /// 构造 UITK 后端工厂，可注入共享面板配置。
        /// </summary>
        /// <param name="viewLoader">视图内容装载器；空值使用生产装载器。</param>
        /// <param name="panelSettings">共享面板配置；空值由宿主创建。</param>
        public UITKBackendFactory(
            Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> viewLoader,
            PanelSettings panelSettings)
        {
            _viewLoader = viewLoader;
            _panelSettings = panelSettings;
        }

        /// <summary>
        /// 创建 UITK 后端实例。
        /// </summary>
        /// <returns>新的 UITK 后端。</returns>
        public IUIBackend Create()
        {
            return new UITKBackend(new UITKBackendDescriptor(), _viewLoader, _panelSettings);
        }
    }
}
