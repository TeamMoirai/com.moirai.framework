using System;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入计数锁的作用域句柄：持有期间对应上下文保持压制，<see cref="Dispose"/> 释放一层；重复释放幂等。
    /// </summary>
    /// <remarks>
    /// 经门面 <c>GameApp.Input.AcquirePlayerLock()</c> / <c>AcquireUILock()</c> 取得，配合 <c>using</c> 使用。 <br />
    /// 计数锁只增减自己的那一层，不保存/恢复布尔读数——多个持有者互不覆盖，也不受模态、未启用等派生读数影响。 <br />
    /// 句柄记下取得时的门控世代：会话复位后残留的旧句柄释放为空操作，不会扣减新世代持有者的计数。仅主线程。
    /// </remarks>
    internal sealed class InputLockScope : IDisposable
    {
        /// <summary>空操作句柄：输入后端未就绪时门面返回它，调用方无需判空。</summary>
        public static readonly IDisposable None = new InputLockScope(null, default, 0);

        private InputGate _gate;
        private readonly EInputLockKind _kind;
        private readonly int _generation;

        private InputLockScope(InputGate gate, EInputLockKind kind, int generation)
        {
            _gate = gate;
            _kind = kind;
            _generation = generation;
        }

        /// <summary>
        /// 登记一层计数并返回作用域；登记途中抛异常时回滚，不把调用方留在「已计数但拿不到句柄」的状态。
        /// </summary>
        /// <param name="gate">目标输入门控。</param>
        /// <param name="kind">锁定的上下文。</param>
        /// <returns>释放即撤销本层的句柄。</returns>
        internal static InputLockScope Acquire(InputGate gate, EInputLockKind kind)
        {
            var scope = new InputLockScope(gate, kind, gate.Generation);
            try
            {
                if (kind == EInputLockKind.Player) gate.AddPlayerLock();
                else gate.AddUILock();
                return scope;
            }
            catch
            {
                scope.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            var gate = _gate;
            if (gate == null) return;
            _gate = null; // 先清句柄再释放：重复 Dispose 与释放途中的重入都只递减一次
            if (_kind == EInputLockKind.Player) gate.ReleasePlayerLock(_generation);
            else gate.ReleaseUILock(_generation);
        }
    }
}
