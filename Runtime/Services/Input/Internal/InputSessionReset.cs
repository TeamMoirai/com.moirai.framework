using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入会话入场复位钩子：每次进入 Play（含 Domain Reload 关闭）把设置缓存的输入后端门控归位。
    /// </summary>
    /// <remarks>
    /// 会话复位是全部输入后端共享的基座行为（<see cref="InputBackend.ResetSessionState"/>）；经设置资产缓存的 <see cref="InputBackend"/> 派生实例 <br />
    /// 关闭 Domain Reload 时跨 Play 会话存活，上一会话的启用、焦点与压制位不会随进程重置。 <br />
    /// 仅主线程；在 <see cref="RuntimeInitializeLoadType.BeforeSceneLoad"/> 执行，早于场景加载与服务装配—— <br />
    /// 此时装配尚未发生，归位只清跨会话残留，不会覆盖装配后调用方写入的启用与压制预设。
    /// </remarks>
    internal static class InputSessionReset
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetHandlerSessionState()
        {
            (InputServiceSettings.InputServiceHandler as InputBackend)?.ResetSessionState();
        }
    }
}
