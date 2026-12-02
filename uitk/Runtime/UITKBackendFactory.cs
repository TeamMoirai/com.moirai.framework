using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>UITK 后端工厂。</summary>
    public sealed class UITKBackendFactory : IUIBackendFactory
    {
        /// <summary>视图内容装载器。</summary>
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> _viewLoader;

        /// <summary>构造 UITK 后端工厂。</summary>
        /// <param name="viewLoader">视图内容装载器；空值使用生产装载器。</param>
        public UITKBackendFactory(
            Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> viewLoader = null)
        {
            _viewLoader = viewLoader;
        }

        /// <summary>创建 UITK 后端实例。</summary>
        /// <returns>新的 UITK 后端。</returns>
        public IUIBackend Create()
        {
            return new UITKBackend(new UITKBackendDescriptor(), _viewLoader);
        }
    }
}
