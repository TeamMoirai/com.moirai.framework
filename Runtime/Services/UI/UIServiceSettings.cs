using System;
using System.Collections.Generic;
using Moirai.Atropos.Attributes;
#if UNITY_EDITOR
using Moirai.Atropos.UI.UITK;
#endif
using Sirenix.OdinInspector;
using UnityEngine;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>UI 服务配置资产：启用后端清单与内置资源父目录。</summary>
    /// <remarks>
    /// 由框架配置系统统一加载（<see cref="FrameworkSettings{T}.Instance"/>）：<br />
    /// 编辑器下缺失时自动创建 <c>Assets/Settings/Framework/Resources/UIServiceSettings.asset</c>，Player 下回退代码默认值。
    /// </remarks>
    [FrameworkSetting("[服务]UI设置", "UI窗口管理后端配置", -470)]
    [CreateAssetMenu(fileName = "UIServiceSettings", menuName = "Moirai/UI/UIService Settings")]
    public sealed class UIServiceSettings : FrameworkSettings<UIServiceSettings>
    {
        [Tooltip("启用哪几支后端就列哪几支：UIServiceBuilder.WithSettings 按这份清单逐支注入；首项即默认后端。每支后端至多启用一次，清单为空或出现重复标识都会在构建时抬错。")]
        [ProviderDropdown]
        [SerializeReference] private UIBackendRegistration[] m_EnabledHandlers = { new UGUIBackendRegistration() };
        
        [Tooltip("所有 UI 宿主对象与视图预制体统一使用的层；须被 UI 相机 culling mask 包含，默认 UI(5)。")]
        [SerializeField, Layer] private int m_UILayer = 5;
        
        [Tooltip("内置资源窗（fromResources 档）在 Resources 下的父目录：开窗标识按它拼出地址；留空即原样使用。")]
        [FolderPath(ParentFolder = "Assets/Resources")]
        [SerializeField] private string m_ResourcesFolder = string.Empty;

        [Tooltip("开/关转场超时秒数：超时即 Snap 到终态并记诊断，不让窗口卡在 Opening/Closing；不大于 0 表示不限。")]
        [Min(0f)]
        [SerializeField] private float m_TransitionTimeoutSeconds = 2f;

        [Tooltip("视图装载超时秒数：超时取消在途装载并按 LoadFailed 结算，不让开窗/关窗等待者无限挂起；不大于 0 表示不限。")]
        [Min(0f)]
        [SerializeField] private float m_LoadTimeoutSeconds = 60f;

        /// <summary>获取启用中的后端清单（只读视图）。</summary>
        public IReadOnlyList<UIBackendRegistration> EnabledHandlers => m_EnabledHandlers ?? Array.Empty<UIBackendRegistration>();

        /// <summary>获取内置资源窗在 Resources 下的父目录。</summary>
        public string ResourcesFolder => m_ResourcesFolder ?? string.Empty;

        /// <summary>获取所有 UI 对象统一使用的层。</summary>
        public int UILayer => m_UILayer;

        /// <summary>获取开/关转场超时秒数；不大于 0 表示不限。</summary>
        public float TransitionTimeoutSeconds => m_TransitionTimeoutSeconds;

        /// <summary>获取视图装载超时秒数；不大于 0 表示不限。</summary>
        public float LoadTimeoutSeconds => m_LoadTimeoutSeconds;

#if UNITY_EDITOR
        /// <summary>
        /// 编辑器检视变更后延迟补建 UITK 主题与面板配置并回写本资产。
        /// </summary>
        private void OnValidate()
        {
            UITKPanelSettingsUtility.ScheduleEnsureConfigured(this);
        }
#endif

        #region 测试 [Tests]
        
        /// <summary>
        /// 仅供测试：覆盖启用清单，避免依赖磁盘资产。
        /// </summary>
        internal void OverrideEnabledHandlersForTests(UIBackendRegistration[] handlers)
        {
            m_EnabledHandlers = handlers;
        }

        /// <summary>
        /// 仅供测试：覆盖统一 UI 层。
        /// </summary>
        /// <param name="layer">层索引 0-31。</param>
        internal void OverrideUILayerForTests(int layer)
        {
            m_UILayer = layer < 0 ? 0 : layer > 31 ? 31 : layer;
        }
        
        #endregion
        
    }
}
