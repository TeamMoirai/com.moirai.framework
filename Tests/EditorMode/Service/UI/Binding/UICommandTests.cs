using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    /// <remarks>含 await 的用例统一经 <see cref="UniTask.ToCoroutine"/> 包装（仓库约定形态）。</remarks>
    public sealed class UICommandTests
    {
        /// <summary>
        /// 原名：SyncUICommand_Execute_通过门卫调用
        /// </summary>
        [Test]
        public void SyncCommand_Execute_RespectsCanExecuteGuard()
        {
            int executed = 0;
            bool allowed = false;
            var command = new UICommand(() => executed++, () => allowed);

            command.Execute();
            Assert.AreEqual(0, executed, "门卫关闭时不得执行。");

            allowed = true;
            command.Execute();
            Assert.AreEqual(1, executed);
        }

        /// <summary>
        /// 原名：Execute_异步未完成_拒绝第二次执行
        /// </summary>
        [UnityTest]
        public IEnumerator AsyncCommand_ExecuteWhileRunning_RejectsSecondExecution() => UniTask.ToCoroutine(async () =>
        {
            var gate = new UniTaskCompletionSource<bool>();
            var command = new AsyncUICommand(async ct => await gate.Task);
            var first = command.ExecuteAsync(default);

            Assert.IsFalse(command.CanExecute);
            Assert.IsFalse(command.CanExecute);

            gate.TrySetResult(true);
            await first;

            Assert.IsTrue(command.CanExecute);
        });

        /// <summary>
        /// 原名：CanExecuteChanged_运行起止各通知一次
        /// </summary>
        [UnityTest]
        public IEnumerator AsyncCommand_RunStartAndEnd_NotifiesCanExecuteChangedTwice() => UniTask.ToCoroutine(async () =>
        {
            var gate = new UniTaskCompletionSource<bool>();
            var command = new AsyncUICommand(async ct => await gate.Task);
            int notifications = 0;
            command.CanExecuteChanged += () => notifications++;

            var run = command.ExecuteAsync(default);
            gate.TrySetResult(true);
            await run;

            Assert.AreEqual(2, notifications, "开始与结束各通知一次。");
        });

        /// <summary>
        /// 原名：Cancel_取消运行_状态恢复
        /// </summary>
        [UnityTest]
        public IEnumerator AsyncCommand_Cancel_RecoversRunningState() => UniTask.ToCoroutine(async () =>
        {
            var command = new AsyncUICommand(async ct =>
            {
                await UniTask.WaitUntilCanceled(ct);
            });

            var run = command.ExecuteAsync(default);
            command.Cancel();
            await run;

            Assert.IsFalse(command.IsRunning);
            Assert.IsTrue(command.CanExecute);
        });

        /// <summary>
        /// 原名：执行器异常_状态恢复并向上传播
        /// </summary>
        [UnityTest]
        public IEnumerator AsyncCommand_ExecutorThrows_RecoversStateAndPropagates() => UniTask.ToCoroutine(async () =>
        {
            var gate = new UniTaskCompletionSource<bool>();
            var command = new AsyncUICommand(async ct =>
            {
                await gate.Task;
                throw new InvalidOperationException("boom");
            });

            var run = command.ExecuteAsync(default);
            Assert.IsTrue(command.IsRunning, "挂起期间应处于运行态。");

            gate.TrySetResult(true);
            try
            {
                await run;
                Assert.Fail("应向上传播执行器异常。");
            }
            catch (InvalidOperationException)
            {
                // 预期异常
            }

            Assert.IsFalse(command.IsRunning);
            Assert.IsTrue(command.CanExecute);
        });

    }
}
