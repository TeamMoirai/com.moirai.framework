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
    [ProviderDisplay(title: "UI Toolkit 后端", description: "内置 UI Toolkit 后端：面板窗口与基础控件、列表、安全区，需配置 PanelSettings")]
    [MovedFrom(true, "Moirai.Atropos.UI.UITK", "Moirai.Atropos", "UITKBackendHandler")]
    // ReSharper disable once InconsistentNaming
    public sealed class UITKBackendRegistration : UIBackendRegistration
    {
        [Tooltip("UITK 共享面板配置；须带主题样式表（如 UnityDefaultRuntimeTheme）。为空或主题缺失时，编辑器下自动在 Assets/Settings/UITK 生成面板配置与主题并回写到本设置。")]
        [SerializeField] internal PanelSettings m_PanelSettings;

        /// <inheritdoc />
        public override string BackendId => UITKBackendDescriptor.BACKEND_ID;

        /// <inheritdoc />
        public override IUIBackendDescriptor Descriptor => new UITKBackendDescriptor();

        /// <inheritdoc />
        public override IUIBackendFactory CreateFactory()
        {
            var panelSettings = m_PanelSettings;
#if UNITY_EDITOR
            panelSettings = UITKPanelSettingsUtility.EnsureForRegistration(this);
#endif
            return new UITKBackendFactory(null, panelSettings);
        }

        /// <inheritdoc />
        public override ICollectionBindDispatcher CreateCollectionDispatcher()
            => new UIListViewBindDispatcher();
    }
}
