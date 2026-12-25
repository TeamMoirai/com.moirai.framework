using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入后端会话复位契约：把后端状态机归位到未压制的会话初值。
    /// </summary>
    /// <remarks>
    /// 能力面按窄接口探测，不并入 <see cref="IInputService"/> 主契约（与 <see cref="IInputRebindable"/> 同口径）。 <br />
    /// 关闭 Domain Reload 时后端实例由设置资产缓存、跨 Play 会话存活，上一会话的启用与压制位不会随进程重置； <br />
    /// 会话入场经 <see cref="InputSessionReset"/> 对设置缓存实例统一归位，当前会话内调用方写入的预设状态不受影响。
    /// </remarks>
    internal interface IInputSessionResettable
    {
        /// <summary>
        /// 归位状态机的启用与压制状态（幂等；不触发输入设备重置）。
        /// </summary>
        void ResetSessionState();
    }

    /// <summary>
    /// 输入会话入场复位钩子：每次进入 Play（含 Domain Reload 关闭）把设置缓存的输入后端状态机归位。
    /// </summary>
    /// <remarks>
    /// 仅主线程；在 <see cref="RuntimeInitializeLoadType.BeforeSceneLoad"/> 执行，早于场景加载与服务装配—— <br />
    /// 此时装配尚未发生，归位只清跨会话残留，不会覆盖装配后调用方写入的启用与压制预设。
    /// </remarks>
    internal static class InputSessionReset
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetHandlerSessionState()
        {
            (InputServiceSettings.InputServiceHandler as IInputSessionResettable)?.ResetSessionState();
        }
    }
}
