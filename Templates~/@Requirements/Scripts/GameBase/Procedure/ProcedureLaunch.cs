using System;
using Moirai.Atropos;
using Moirai.Atropos.Procedure;

namespace Moirai.GameMain
{
    /// <summary>
    /// 流程 => 启动器
    /// </summary>
    // ReSharper disable once ClassNeverInstantiated.Global
    [Serializable]
    public class ProcedureLaunch : ProcedurePremainBase
    {
        public override bool UseNativeDialog => true;

        protected override void OnEnter()
        {
            base.OnEnter();
        }

        protected override void OnUpdate(float elapseSeconds, float realElapseSeconds)
        {
            base.OnUpdate(elapseSeconds, realElapseSeconds);

            // 运行一帧即切换流程
            if (GameApp.Procedure.HasProcedure(typeof(ProcedureSplash)))
            {
                ChangeState<ProcedureSplash>();
            }
            else
            {
                ChangeState<ProcedureInitPackage>();
            }
        }
    }
}