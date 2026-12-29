using UnityEngine;
using Moirai.Atropos;

namespace Testing
{
    /// <summary>
    /// 玩家测试宿主的自启动抑制前置：仅在非编辑器玩家进程抑制 <see cref="Moirai.Atropos.GameApp"/> 的 AfterSceneLoad 自启。
    /// </summary>
    /// <remarks>
    /// 玩家域设置抑制标记，使 UTF 引导场景加载后不把框架组合根拉进空测试宿主；编辑器域显式写 false，保留 L2 依赖的自启链。 <br />
    /// 本类位于 <c>Moirai.Atropos.Tests.Player</c>（<c>UNITY_INCLUDE_TESTS</c> 约束），生产包不编译本程序集。
    /// </remarks>
    internal static class PlayerTestBootstrap
    {
        /// <summary>
        /// 在 AfterAssembliesLoaded 相位按宿主域设置自启抑制。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void DisableFrameworkAutoBoot()
        {
            Moirai.Atropos.GameApp.Internal_SetAutoBootSuppressed(!Application.isEditor);
        }
    }
}
