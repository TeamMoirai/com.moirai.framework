using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 混音快照控制器——静态入口，挂到 AudioService 生命周期。
    /// </summary>
    public static class AudioMixController
    {
        private static AudioMixStateMachine s_StateMachine;

#if UNITY_EDITOR
        /// <summary>
        /// 重置静态状态：兼容关闭 Domain Reload 的编辑器工作流（进入 Play 时清空上一会话残留）。
        /// </summary>
        /// <remarks>状态机由 <see cref="Initialize"/> 每会话重建，这里只摘掉上一会话的实例引用；查询/请求门在空引用时已按默认值降级，无其它初始化时序依赖。</remarks>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_StateMachine = null;
        }
#endif

        /// <summary>
        /// 初始化混音状态机（OnInit 时由 <c>AudioService</c> 调用，或游戏侧手动）。
        /// </summary>
        /// <remarks>
        /// 绑定顺序：铺空条目 → Settings 手工映射优先写入 → 空缺按名自动绑定；已配置条目一律不被覆盖。<br />
        /// 告警口径：仅已配置却绑不上 Snapshot 的状态报 WarnUnboundAfterAutoBind；未配置走默认，不告警。
        /// </remarks>
        public static void Initialize(AudioMixer mixer)
        {
            s_StateMachine = new AudioMixStateMachine();
            s_StateMachine.BindFromMixer(mixer);

            // Settings 非空 Snapshot 先落地（手工映射 = 覆盖）；无配置资产时跳过
            var entries = AudioSettingsPolicy.MixSnapshotOverrides;
            if (entries != null)
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    var entry = entries[i];
                    if (entry == null || entry.Snapshot == null) continue;
                    s_StateMachine.SetSnapshot(entry.State, entry.Snapshot, entry.Priority);
                }
            }

            // Settings 未覆盖的空条目按名自动绑定（含 Default：Mixer 里名为 Default 的快照会被绑上，
            // 那是"回落"唯一真正可施加的目标）。这里不得再无条件清空 Default——那会抹掉作者刚配好的行。
            s_StateMachine.TryBindSnapshotsByName(mixer);

            // 仅已配置却仍无 Snapshot 的状态告警；未配置走默认，不刷 WarnUnboundAfterAutoBind
            s_StateMachine.WarnUnboundAfterAutoBind(entries);
        }

        /// <summary>当前状态机（可为 null）。</summary>
        public static AudioMixStateMachine Machine => s_StateMachine;

        /// <summary>当前混音状态。</summary>
        public static EMixSnapshot Current =>
            s_StateMachine != null ? s_StateMachine.Current : EMixSnapshot.Default;

        /// <summary>
        /// 请求切换。
        /// </summary>
        public static bool Request(EMixSnapshot target, float blendSeconds = -1f, bool force = false)
            => s_StateMachine != null && s_StateMachine.Request(target, blendSeconds, force);

        /// <summary>
        /// 回到默认。
        /// </summary>
        public static void ResetToDefault(float blendSeconds = -1f)
            => s_StateMachine?.ResetToDefault(blendSeconds);

        /// <summary>
        /// 注册 Snapshot（编辑器/启动配置调用）。
        /// </summary>
        public static void RegisterSnapshot(EMixSnapshot state, AudioMixerSnapshot snapshot, float priority = -1f)
            => s_StateMachine?.SetSnapshot(state, snapshot, priority);

        /// <summary>
        /// 中间件过渡钩子。
        /// </summary>
        public static void SetMiddlewareTransitionHandler(Action<EMixSnapshot, float> handler)
            => s_StateMachine?.SetMiddlewareTransitionHandler(handler);

        internal static void Shutdown() => s_StateMachine = null;
    }
}
