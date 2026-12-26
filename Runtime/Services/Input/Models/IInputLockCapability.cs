using System;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入计数锁能力：门面经 <c>is</c> 探测，不强转具体后端。
    /// </summary>
    internal interface IInputLockCapability
    {
        /// <summary>
        /// 获取玩家输入计数锁的作用域。
        /// </summary>
        /// <returns>释放即撤销本层的句柄。</returns>
        IDisposable AcquirePlayerLock();

        /// <summary>
        /// 获取 UI 交互计数锁的作用域。
        /// </summary>
        /// <returns>释放即撤销本层的句柄。</returns>
        IDisposable AcquireUILock();
    }
}
