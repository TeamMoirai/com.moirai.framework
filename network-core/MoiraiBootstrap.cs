using System;
using System.Collections.Generic;

namespace Moirai.Atropos.Runtime
{
    /// <summary>启动登记阶段：与 Unity 的 RuntimeInitializeLoadType 相位对齐。</summary>
    public enum EBootstrapStage : byte
    {
        /// <summary>子系统登记期（RuntimeInitializeLoadType.SubsystemRegistration）。</summary>
        SubsystemRegistration = 0,

        /// <summary>场景加载后（RuntimeInitializeLoadType.AfterSceneLoad）。</summary>
        AfterSceneLoad = 1,
    }

    /// <summary>
    /// 插件启动登记器：插件程序集在启动阶段把初始化动作挂进来，由宿主统一驱动。
    /// </summary>
    /// <remarks>
    /// 插件不直接写引擎启动钩子，业务无需引用插件类型。 <br />
    /// 登记的动作由各插件的 [RuntimeInitializeOnLoadMethod] 自驱执行，本器只承担幂等与诊断。 <br />
    /// 同阶段按注册顺序驱动；单个动作抛异常只影响它自己，不阻断后续登记项。
    /// </remarks>
    public static class MoiraiBootstrap
    {
        private sealed class Entry
        {
            public string Id;
            public int Order;
            public Action Action;
        }

        private static readonly Dictionary<EBootstrapStage, List<Entry>> s_Entries =
            new Dictionary<EBootstrapStage, List<Entry>>();

        private static readonly Dictionary<EBootstrapStage, bool> s_Executed =
            new Dictionary<EBootstrapStage, bool>();

        /// <summary>
        /// 登记一个启动动作；同 Id 幂等（重复登记只保留第一次）。
        /// </summary>
        /// <param name="stage">启动阶段。</param>
        /// <param name="order">同阶段内的执行顺序（小者先）。</param>
        /// <param name="id">登记标识（诊断与幂等用）。</param>
        /// <param name="action">要执行的初始化动作。</param>
        public static void Register(EBootstrapStage stage, int order, string id, Action action)
        {
            if (action == null || string.IsNullOrEmpty(id)) return;
            if (s_Executed.TryGetValue(stage, out bool done) && done) return;

            if (!s_Entries.TryGetValue(stage, out List<Entry> list))
            {
                list = new List<Entry>();
                s_Entries[stage] = list;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.Ordinal)) return;
            }

            list.Add(new Entry { Id = id, Order = order, Action = action });
        }

        /// <summary>
        /// 驱动一个阶段的全部登记动作；重复驱动无副作用。
        /// </summary>
        /// <param name="stage">要驱动的阶段。</param>
        public static void Execute(EBootstrapStage stage)
        {
            if (s_Executed.TryGetValue(stage, out bool done) && done) return;
            s_Executed[stage] = true;

            if (!s_Entries.TryGetValue(stage, out List<Entry> list) || list.Count == 0) return;

            list.Sort(static (left, right) => left.Order.CompareTo(right.Order));
            for (int i = 0; i < list.Count; i++)
            {
                try
                {
                    list[i].Action();
                }
                catch (Exception exception)
                {
                    UnityEngine.Debug.LogError($"[MoiraiBootstrap] entry '{list[i].Id}' threw: {exception}");
                }
            }

            list.Clear();
        }

        /// <summary>
        /// 重置登记表（编辑器 Domain Reload 关闭的工作流与测试隔离用）。
        /// </summary>
        public static void Reset()
        {
            s_Entries.Clear();
            s_Executed.Clear();
        }
    }
}
