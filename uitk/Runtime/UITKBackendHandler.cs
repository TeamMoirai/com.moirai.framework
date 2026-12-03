using System;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>启用内置 UITK 后端的配置项：供 UIServiceSettings 的 SerializeReference 清单直接引用。</summary>
    [Serializable]
    public sealed class UITKBackendHandler : UIBackendHandler
    {
        /// <inheritdoc />
        public override string BackendId => UITKBackendDescriptor.BACKEND_ID;

        /// <inheritdoc />
        public override IUIBackendDescriptor Descriptor => new UITKBackendDescriptor();

        /// <inheritdoc />
        public override IUIBackendFactory CreateFactory() => new UITKBackendFactory();

        /// <inheritdoc />
        public override Moirai.Atropos.UI.Binding.ICollectionBindDispatcher CreateCollectionDispatcher() => null;
    }
}
