using System;
using System.Collections.Generic;
using UnityEngine;

namespace Moirai.Atropos.Procedure
{
    // ReSharper disable once InconsistentNaming
    [FrameworkSetting("[服务]流程设置", "游戏流程状态机配置", -500)]
    public sealed partial class ProcedureServiceSettings : FrameworkSettings<ProcedureServiceSettings>
    {
        [Tooltip("可拔插替换的流程状态机后端")]
        [ProviderDropdown]
        [SerializeReference] private IProcedureService m_ProcedureServiceHandler = ProcedureService.CreateDefaultHandler();
        /// <summary>当前流程处理器实例。</summary>
        public static IProcedureService ProcedureServiceHandler => Instance.m_ProcedureServiceHandler;

        /// <summary>流程清单：按列表顺序注册进状态机，元素为流程实例本体（不再按类型名反射构造）。</summary>
        /// <remarks>
        /// 实例直接序列化在资产里，因此流程的运行期状态必须放在 <c>[NonSerialized]</c> 字段中，并在 <c>OnInit</c> 复位—— <br />
        /// 同一份资产实例会跨多次启动复用（编辑器连续 Play、玩家重开流程）。
        /// </remarks>
        [Tooltip("流程清单：按列表顺序注册；入口流程由 Entrance Index 指定")]
        [ProviderDropdown]
        [SerializeReference] private List<ProcedureBase> m_Procedures = new List<ProcedureBase>();

        /// <summary>入口流程在清单中的下标（0 起）。</summary>
        [HideInInspector]
        [SerializeField] private int m_EntranceIndex;

        /// <summary>配置的流程清单（未初始化时为空集）。</summary>
        internal static IReadOnlyList<ProcedureBase> Procedures => Instance.m_Procedures;

        /// <summary>入口流程下标。</summary>
        internal static int EntranceIndex => Instance.m_EntranceIndex;

        /// <summary>
        /// 解析启动清单：返回按配置顺序的流程数组，并给出入口流程。
        /// </summary>
        /// <remarks>
        /// 三类配置错误一律 fail-fast——启动链配错属发布级缺陷，静默降级会让玩家面对黑屏： <br />
        /// 清单为空、清单含空项（类型被删或引用丢失）、入口下标越界。
        /// </remarks>
        /// <param name="entranceProcedure">解析出的入口流程。</param>
        /// <returns>按配置顺序的流程数组（与清单等长、无空项）。</returns>
        /// <exception cref="GameException">配置非法时抛出，消息含资产路径与出错下标。</exception>
        internal static ProcedureBase[] ResolveBootList(out ProcedureBase entranceProcedure)
        {
            ProcedureServiceSettings settings = Instance;
            List<ProcedureBase> configured = settings.m_Procedures;

            if (configured == null || configured.Count == 0)
            {
                throw new GameException(
                    "ProcedureServiceSettings 未配置任何流程：请在 Assets/Settings/Framework/Resources/ProcedureServiceSettings.asset " +
                    "的「流程清单」中添加流程实例（[ProcedureLauncher] 标记的流程类），再启动。");
            }

            var procedures = new ProcedureBase[configured.Count];
            for (var i = 0; i < configured.Count; i++)
            {
                ProcedureBase procedure = configured[i];
                if (procedure == null)
                {
                    throw new GameException(StringUtility.Format(
                        "ProcedureServiceSettings 流程清单第 {0} 项为空（流程类型被删除或引用丢失），请移除该项或重新指定类型。", i));
                }

                procedures[i] = procedure;
            }

            int entranceIndex = settings.m_EntranceIndex;
            if (entranceIndex < 0 || entranceIndex >= procedures.Length)
            {
                throw new GameException(StringUtility.Format(
                    "ProcedureServiceSettings 入口下标 {0} 越界（清单共 {1} 项），请在设置面板重新指定入口流程。",
                    entranceIndex, procedures.Length));
            }

            entranceProcedure = procedures[entranceIndex];
            return procedures;
        }

#if UNITY_EDITOR
        #region 编辑器便捷入口 [EDITOR TOOLS]

        /// <summary>资产首次创建时，按工程内全部 <see cref="ProcedureLauncherAttribute"/> 类型生成初始清单。</summary>
        private void Reset()
        {
            m_Procedures = new List<ProcedureBase>();

            foreach (Type procedureType in GetLauncherTypes())
            {
                if (TryCreateProcedure(procedureType, out ProcedureBase procedure))
                {
                    m_Procedures.Add(procedure);
                }
            }

            m_EntranceIndex = FindEntranceIndex(m_Procedures);
        }

        /// <summary>枚举工程内含 <see cref="ProcedureLauncherAttribute"/> 的具体流程类型（编辑器侧便捷入口，运行期不调用）。</summary>
        internal static Type[] GetLauncherTypes()
        {
            // 仅设置资产 Reset / 扫描按钮使用（过时说明允许的编辑器场景）
#pragma warning disable CS0618
            List<Type> runtimeTypes = AssemblyUtility.GetRuntimeTypes(typeof(ProcedureBase));
#pragma warning restore CS0618

            var launcherTypes = new List<Type>(runtimeTypes.Count);
            foreach (Type type in runtimeTypes)
            {
                if (!type.IsAbstract && Attribute.IsDefined(type, typeof(ProcedureLauncherAttribute)))
                {
                    launcherTypes.Add(type);
                }
            }

            return launcherTypes.ToArray();
        }

        /// <summary>按类型创建流程实例；缺无参构造等失败场景记警告并跳过。</summary>
        internal static bool TryCreateProcedure(Type procedureType, out ProcedureBase procedure)
        {
            procedure = null;
            try
            {
                procedure = (ProcedureBase)Activator.CreateInstance(procedureType);
                return procedure != null;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ProcedureServiceSettings] 无法实例化流程 '{procedureType.FullName}'（需要无参构造）：{ex.Message}");
                return false;
            }
        }

        /// <summary>入口约定：优先名称含 <c>ProcedureLaunch</c> 的第一项，缺失时回退首项；空清单返回 0。</summary>
        internal static int FindEntranceIndex(List<ProcedureBase> procedures)
        {
            if (procedures == null || procedures.Count == 0)
            {
                return 0;
            }

            for (var i = 0; i < procedures.Count; i++)
            {
                ProcedureBase procedure = procedures[i];
                if (procedure != null && procedure.GetType().Name.Contains("ProcedureLaunch"))
                {
                    return i;
                }
            }

            return 0;
        }

        #endregion 编辑器便捷入口 [EDITOR TOOLS]
#endif
    }
}
