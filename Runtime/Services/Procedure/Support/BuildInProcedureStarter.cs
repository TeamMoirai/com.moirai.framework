using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Moirai.Atropos.Procedure
{
    /// <summary>
    /// 内置流程启动器，在 Start 里等一帧后启动 <see cref="ProcedureServiceSettings"/> 中配置的流程清单。
    /// </summary>
    /// <remarks>
    /// 流程实例由设置资产直接持有（<c>[SerializeReference]</c>），本类只做「解析清单 → 初始化 → 启动入口」三步， <br />
    /// 运行期不做类型名反射与 <c>Activator</c> 构造：配置错误在启动前即 fail-fast，且不会被 IL2CPP 裁剪掉未被引用的流程类型。 <br />
    /// 延迟一帧是为了排在框架自启动之后：<c>AfterSceneLoad</c> 的自动入口晚于场景内 <c>Awake</c>，同帧起动会撞上服务尚未注册。
    /// </remarks>
    public class BuildInProcedureStarter : MonoBehaviour
    {
        private IEnumerator Start()
        {
            yield return null;

            StartProcedure().Forget();
        }

        /// <summary>
        /// 启动流程（引导入口，失败 fail-fast）。
        /// </summary>
        /// <remarks>
        /// 流程服务未注册、清单为空、清单含空项或入口下标越界时抛出 <see cref="GameException"/>——启动链配置错误属发布级缺陷， <br />
        /// 静默吞掉会让玩家面对永久黑屏；异常经 <c>Forget()</c> 转为 <c>UniTaskScheduler.UnobservedTaskException</c> 输出错误日志，调用方不应捕获吞掉。
        /// </remarks>
        /// <param name="cancellationToken">取消令牌（避免退出播放/应用后让帧续体撞上域拆除）。</param>
        private static async UniTask StartProcedure(CancellationToken cancellationToken = default)
        {
            if (!GameApp.IsAvailable<IProcedureService>())
            {
                throw new GameException(
                    "ProcedureService is not registered when StartProcedure is called — " +
                    "ensure GameApp has initialized the service world before ProcedureStarter awakes.");
            }

            ProcedureBase[] procedures = ProcedureServiceSettings.ResolveBootList(out ProcedureBase entranceProcedure);

            GameApp.Procedure.Initialize(procedures);

            // 让出一帧：流程 OnInit 内按框架约定经 MainThreadDispatcher 排队的场景对象访问在下一帧执行，
            // 须等其落地后再进入首个流程的 OnEnter
            await UniTask.Yield(cancellationToken);

            GameApp.Procedure.StartProcedure(entranceProcedure.GetType());
        }
    }
}
