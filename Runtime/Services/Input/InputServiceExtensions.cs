using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// <see cref="IInputService"/> 的计数锁与旧命名便捷扩展。
    /// </summary>
    public static class InputServiceExtensions
    {
        /// <summary>获取玩家输入计数锁的作用域。</summary>
        /// <param name="input">输入服务。</param>
        /// <returns>释放即解锁的作用域；后端不支持计数锁时返回空操作句柄。</returns>
        public static IDisposable AcquirePlayerLock(this IInputService input)
            => input is IInputLockCapability capability ? capability.AcquirePlayerLock() : InputLockScope.None;

        /// <summary>获取 UI 交互计数锁的作用域。</summary>
        /// <param name="input">输入服务。</param>
        /// <returns>释放即解锁的作用域；后端不支持计数锁时返回空操作句柄。</returns>
        public static IDisposable AcquireUILock(this IInputService input)
            => input is IInputLockCapability capability ? capability.AcquireUILock() : InputLockScope.None;

        /// <summary>按钮是否被按住（<see cref="IInputService.GetBool"/> 的别名）。</summary>
        public static bool GetButton(this IInputService input, string actionName, string actionGroup = "")
            => input.GetBool(actionName, actionGroup);

        /// <summary>按钮是否被按住（<see cref="IInputService.GetBool"/> 的别名）。</summary>
        public static bool GetButtonPressed(this IInputService input, string actionName, string actionGroup = "")
            => input.GetBool(actionName, actionGroup);
    }
}
