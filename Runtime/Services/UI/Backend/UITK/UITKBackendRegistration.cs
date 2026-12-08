using System;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Scripting.APIUpdating;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// 启用内置 UITK 后端的配置项：供 UIServiceSettings 的 SerializeReference 清单直接引用。
    /// </summary>
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos.UI.UITK", "Moirai.Atropos", "UITKBackendHandler")]
    // ReSharper disable once InconsistentNaming
    public sealed class UITKBackendRegistration : UIBackendRegistration
    {
        [Tooltip("UITK 共享面板配置；须带主题样式表（如 UnityDefaultRuntimeTheme），空值由宿主创建无主题实例，运行期不渲染。")]
        [SerializeField] private PanelSettings m_PanelSettings;

        /// <inheritdoc />
        public override string BackendId => UITKBackendDescriptor.BACKEND_ID;

        /// <inheritdoc />
        public override IUIBackendDescriptor Descriptor => new UITKBackendDescriptor();

        /// <inheritdoc />
        public override IUIBackendFactory CreateFactory() =>
            new UITKBackendFactory(null, m_PanelSettings);

        /// <inheritdoc />
        public override ICollectionBindDispatcher CreateCollectionDispatcher()
            => new UIListViewBindDispatcher();
    }
}
