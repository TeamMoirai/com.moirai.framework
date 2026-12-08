using System;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.Scripting.APIUpdating;

namespace Moirai.Plugin.FairyGUI
{
    /// <summary>
    /// 启用内置 FairyGUI 后端的配置项：供 UIServiceSettings 的 SerializeReference 清单直接引用。
    /// </summary>
    [Serializable]
    [MovedFrom(true, "Moirai.Plugin.FairyGUI", "Moirai.Plugin.FairyGUI", "FairyGUIBackendHandler")]
    public sealed class FairyGUIBackendRegistration : UIBackendRegistration
    {
        /// <inheritdoc />
        public override string BackendId => FairyGUIBackendDescriptor.BACKEND_ID;

        /// <inheritdoc />
        public override IUIBackendDescriptor Descriptor => new FairyGUIBackendDescriptor();

        /// <inheritdoc />
        public override IUIBackendFactory CreateFactory() => new FairyGUIBackendFactory();

        /// <inheritdoc />
        public override ICollectionBindDispatcher CreateCollectionDispatcher()
            => new UIListViewBindDispatcher();
    }
}
