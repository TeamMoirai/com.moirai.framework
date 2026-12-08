using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using FairyGUI;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Plugin.FairyGUI
{
    /// <summary>
    /// FairyGUI 后端工厂。
    /// </summary>
    public sealed class FairyGUIBackendFactory : IUIBackendFactory
    {
        /// <summary>视图装载器；测试可注入。</summary>
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<GObject>> _viewLoader;

        /// <summary>
        /// 构造 FairyGUI 后端工厂。
        /// </summary>
        /// <param name="viewLoader">视图装载器；空值使用包路径装载。</param>
        public FairyGUIBackendFactory(
            Func<UIViewLoadRequest, CancellationToken, UniTask<GObject>> viewLoader = null)
        {
            _viewLoader = viewLoader;
        }

        /// <summary>
        /// 创建 FairyGUI 后端实例。
        /// </summary>
        /// <returns>新的 FairyGUI 后端。</returns>
        public IUIBackend Create()
        {
            return new FairyGUIBackend(new FairyGUIBackendDescriptor(), _viewLoader);
        }
    }
}
