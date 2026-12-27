using Sirenix.OdinInspector;
using UnityEngine;

namespace Moirai.Atropos.ConfigTable
{
    [FrameworkSetting("[服务]配置表设置", "配置表后端选择", -510)]
    public sealed class ConfigTableServiceSettings : FrameworkSettings<ConfigTableServiceSettings>
    {
        [InfoBox("默认是兜底后端（不提供任何查表能力）。游戏侧生成代码后应替换为实现了所需能力接口的后端。", InfoMessageType.None)]
        [ProviderDropdown]
        [SerializeReference] private IConfigTableService m_ConfigTableServiceHandler = ConfigTableService.CreateDefaultHandler();
        /// <summary>配置表后端（经 Inspector 序列化配置，可替换数据源策略）。</summary>
        /// <remarks>资产导入完成前 <c>Instance</c> 取不到（见 <see cref="FrameworkSettings{T}"/>）：返回 <c>null</c> 即「暂无后端」，门面回退默认后端。</remarks>
        internal static IConfigTableService ConfigTableServiceHandler
        {
            get
            {
                var settings = Instance;
                return settings != null ? settings.m_ConfigTableServiceHandler : null;
            }
            private set => Instance.m_ConfigTableServiceHandler = value;
        }

#if UNITY_EDITOR
        /// <summary>
        /// 编辑器注入自定义实现。
        /// </summary>
        public static void InjectConfigTableHandler<T>() where T : class, IConfigTableService, new()
        {
            // 导入窗口内设置资产可能还没进资产库，Instance 按「暂不可用」回 null（见 FrameworkSettings）。
            // 本钩子每次脚本重载都跑，本次跳过不算丢注入，下一次补上。
            if (Instance is null)
            {
                Debug.LogWarning($"ConfigTableServiceSettings 资产当前不可用，本次跳过 {typeof(T).Name} 的处理器注入，下次脚本重载重试。");
                return;
            }

            if (ConfigTableServiceHandler is null or DefaultConfigTableBackend)
            {
                ConfigTableServiceHandler = new T();
                UnityEditor.EditorUtility.SetDirty(Instance);
            }
        }
#endif
    }
}