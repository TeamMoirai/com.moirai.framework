using System;
using Moirai.Atropos;

namespace Testing
{
    /// <summary>
    /// 时间服务用虚拟时钟（Player 程序集本地副本）：以委托提供 <see cref="GameTimeHandler"/> 的双精度读数，测试自管时间推进。
    /// </summary>
    /// <remarks>
    /// 与 EditorMode / PlayMode 同名支撑同构——asmdef 拓扑使跨程序集共享不可行，多副本属可接受形态。 <br />
    /// <c>Handler</c> 是进程级全局旋钮——注入方必须在 <c>finally</c> 中还原原 Handler。
    /// </remarks>
    internal sealed class VirtualClockHandler : GameTimeHandler
    {
        private readonly Func<double> _scaled;
        private readonly Func<double> _unscaled;

        public VirtualClockHandler(Func<double> scaled, Func<double> unscaled)
        {
            _scaled = scaled;
            _unscaled = unscaled;
        }

        public override double ScaledNow => _scaled();

        public override double UnscaledNow => _unscaled();
    }
}
