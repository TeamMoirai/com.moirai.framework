using System;
using System.Collections;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace Moirai.Atropos.Tests.EditorMode
{
    /// <summary>
    /// EditMode 异步用例的统一执行与异常断言助手。
    /// </summary>
    /// <remarks>
    /// 本栈（UTF 1.1.33 + NUnit 3.5 unity-custom）不等待返回 <see cref="Task"/> 的测试方法：<c>TestMethodCommand.RunTestMethod</c> 只走同步调用，
    /// <c>[Test] public async Task</c> 会在返回值校验期直接判红（"Method has non-void return value, but no result is expected"），断言一行都不会成为判据； <br />
    /// <c>async void</c> 更糟——用例立即返回，失败永远不被观察。异步用例一律写 <c>[UnityTest]</c> + <see cref="WaitForTask"/>： <br />
    /// EditMode 没有 SynchronizationContext，只有经协程泵把续体收敛回 PlayerLoop，<c>await</c> 之后的断言才真正执行。 <br />
    /// 断言异步入口抛异常用 <see cref="ThrowsAsync{TException}"/>：本栈 NUnit 没有 <c>Assert.ThrowsAsync</c>。
    /// </remarks>
    internal static class AsyncTestSupport
    {
        /// <summary>
        /// 把异步委托包成可被 <c>[UnityTest]</c> 驱动的协程（逐帧泵 PlayerLoop，直到任务完成）。
        /// </summary>
        /// <param name="body">用例正文。</param>
        /// <returns>协程枚举器。</returns>
        public static IEnumerator WaitForTask(Func<UniTask> body) => UniTask.ToCoroutine(async () => await body());

        /// <summary>
        /// 断言异步委托抛出指定异常，并返回该异常供进一步断言。
        /// </summary>
        /// <typeparam name="TException">期望异常类型。</typeparam>
        /// <param name="action">待执行委托。</param>
        /// <returns>捕获到的异常。</returns>
        public static async UniTask<TException> ThrowsAsync<TException>(Func<UniTask> action) where TException : Exception
        {
            try
            {
                await action();
            }
            catch (TException exception)
            {
                return exception;
            }

            Assert.Fail("期望抛出 " + typeof(TException).Name + "，但未抛出。");
            return null;
        }
    }
}
