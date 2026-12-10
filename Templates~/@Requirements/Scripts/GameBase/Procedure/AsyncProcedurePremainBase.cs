using System;
using Moirai.Atropos.Procedure;

namespace Moirai.GameMain
{
    /// <summary>
    /// 进入游戏前的异步流程基类：沿用启动流程的 <c>UseNativeDialog</c> 契约，改用 <c>RunAsync</c> 驱动。
    /// </summary>
    /// <remarks>
    /// 与同步基类的差别仅是驱动方式：启动 IO 走 UniTask、离开流程时取消在途操作、推进用 <c>TryChangeState</c>。
    /// </remarks>
    [Serializable]
    [ProcedureLauncher]
    public abstract class AsyncProcedurePremainBase : AsyncProcedureBase
    {
        /// <summary>获取流程是否使用原生对话框（游戏逻辑对话框资源就绪前的流程可用原生提示）。</summary>
        public abstract bool UseNativeDialog { get; }
    }
}