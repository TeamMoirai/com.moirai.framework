using System;
using System.Collections.Generic;
using UnityEngine;
using Moirai.Atropos.UI.UGUI;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// UI 服务配置资产：启用后端清单、默认后端与内置资源父目录。
    /// </summary>
    /// <remarks>
    /// 资产由 <see cref="Instance"/> 按 FrameworkSettings 同款 Resources 路径加载；缺资产时回退代码默认值，绝不返回 null。
    /// </remarks>
    [CreateAssetMenu(fileName = "UIServiceSettings", menuName = "Moirai/UI/UIService Settings")]
    public sealed class UIServiceSettings : ScriptableObject
    {
        /// <summary>配置资产在 Resources 下的相对路径（不含扩展名）。</summary>
        public const string RESOURCE_PATH = "UIServiceSettings";

        [Tooltip("启用哪几支后端就列哪几支：UIServiceBuilder.WithSettings 按这份清单逐支注入。清单为空则构建当场报错。")]
        [SerializeReference]
        [SerializeField] private UIBackendHandler[] m_EnabledHandlers = { new UGUIBackendHandler() };

        [SerializeField] private string m_DefaultBackendId = UGUIBackendDescriptor.BACKEND_ID;

        [Tooltip("内置资源窗（fromResources 档）在 Resources 下的父目录：开窗标识按它拼出地址；留空即原样使用。")]
        [SerializeField] private string m_ResourcesFolder = string.Empty;

        private static UIServiceSettings s_Instance;

        /// <summary>获取启用中的后端清单（只读视图）。</summary>
        public IReadOnlyList<UIBackendHandler> EnabledHandlers => m_EnabledHandlers ?? Array.Empty<UIBackendHandler>();

        /// <summary>获取默认后端标识。</summary>
        public string DefaultBackendId => m_DefaultBackendId;

        /// <summary>获取内置资源窗在 Resources 下的父目录。</summary>
        public string ResourcesFolder => m_ResourcesFolder ?? string.Empty;

        /// <summary>
        /// 加载配置实例：优先 Resources，缺失时用代码默认值并返回（不抛异常、不返回 null）。
        /// </summary>
        public static UIServiceSettings Instance
        {
            get
            {
                if (s_Instance != null)
                {
                    return s_Instance;
                }

                s_Instance = Resources.Load<UIServiceSettings>(RESOURCE_PATH);
                if (s_Instance == null)
                {
                    s_Instance = CreateInstance<UIServiceSettings>();
                    s_Instance.name = "(CodeDefault) " + RESOURCE_PATH;
                }

                return s_Instance;
            }
        }

        /// <summary>仅供测试隔离：清空缓存实例。</summary>
        public static void ResetForTests() => s_Instance = null;

        /// <summary>仅供测试：覆盖启用清单，避免依赖磁盘资产。</summary>
        public void OverrideEnabledHandlersForTests(UIBackendHandler[] handlers)
        {
            m_EnabledHandlers = handlers;
        }
    }
}
