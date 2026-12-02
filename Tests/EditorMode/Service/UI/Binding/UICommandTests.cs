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
        [Test]
        public void SyncUICommand_Execute_通过门卫调用()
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

        [Test]
        public void SyncUICommand_CanExecute_缺省恒真()
        {
            var command = new UICommand(() => { });

            Assert.IsTrue(command.CanExecute);
        }

        [Test]
        public void CanExecuteChanged_手动触发_通知订阅者()
        {
            var command = new UICommand(() => { });
            int notifications = 0;
            command.CanExecuteChanged += () => notifications++;

            command.RaiseCanExecuteChanged();

            Assert.AreEqual(1, notifications);
        }

        [Test]
        public void SyncUICommand_执行器异常_向上传播()
        {
            var command = new UICommand(() => throw new InvalidOperationException("boom"));

            Assert.Throws<InvalidOperationException>(() => command.Execute());
        }

        [UnityTest]
        public IEnumerator Execute_异步未完成_拒绝第二次执行() => UniTask.ToCoroutine(async () =>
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

        [UnityTest]
        public IEnumerator IsRunning_运行中为真_完成后为假() => UniTask.ToCoroutine(async () =>
        {
            var gate = new UniTaskCompletionSource<bool>();
            var command = new AsyncUICommand(async ct => await gate.Task);

            var run = command.ExecuteAsync(default);
            Assert.IsTrue(command.IsRunning);
            Assert.IsFalse(command.CanExecute);

            gate.TrySetResult(true);
            await run;

            Assert.IsFalse(command.IsRunning);
            Assert.IsTrue(command.CanExecute);
        });

        [UnityTest]
        public IEnumerator CanExecuteChanged_运行起止各通知一次() => UniTask.ToCoroutine(async () =>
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

        [UnityTest]
        public IEnumerator Cancel_取消运行_状态恢复() => UniTask.ToCoroutine(async () =>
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

        [UnityTest]
        public IEnumerator 执行器异常_状态恢复并向上传播() => UniTask.ToCoroutine(async () =>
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

        [Test]
        public void IUICommand_Execute_异步命令即发即弃()
        {
            var completed = new UniTaskCompletionSource<bool>();
            IUICommand command = new AsyncUICommand(async ct => await completed.Task);
            command.Execute();

            Assert.IsTrue(((AsyncUICommand)command).IsRunning, "即发即弃也应进入运行态。");
            completed.TrySetResult(true);
        }

        [Test]
        public void IUICommand_Execute_运行中拒绝重入()
        {
            var completed = new UniTaskCompletionSource<bool>();
            int executions = 0;
            IUICommand command = new AsyncUICommand(async ct =>
            {
                executions++;
                await completed.Task;
            });

            command.Execute();
            command.Execute();
            completed.TrySetResult(true);

            Assert.AreEqual(1, executions, "运行中的异步命令不得重入。");
        }

        [Test]
        public void AsyncUICommand_自定义门卫_参与CanExecute()
        {
            var command = new AsyncUICommand(async ct => await UniTask.CompletedTask, () => false);

            Assert.IsFalse(command.CanExecute);
        }

        [Test]
        public void AsyncUICommand_ExecuteAsync_门卫关闭_不执行()
        {
            int executions = 0;
            var command = new AsyncUICommand(ct =>
            {
                executions++;
                return UniTask.CompletedTask;
            }, () => false);

            command.ExecuteAsync(default).GetAwaiter().GetResult();

            Assert.AreEqual(0, executions);
        }

        [UnityTest]
        public IEnumerator CanExecuteChanged_开始通知时取消_执行器收到取消() => UniTask.ToCoroutine(async () =>
        {
            var command = new AsyncUICommand(async ct =>
            {
                Assert.IsTrue(ct.IsCancellationRequested);
                await UniTask.WaitUntilCanceled(ct);
            });
            var notifications = 0;
            command.CanExecuteChanged += () =>
            {
                if (++notifications == 1)
                {
                    command.Cancel();
                }
            };

            var run = command.ExecuteAsync(default);
            try
            {
                await run;
            }
            catch (OperationCanceledException)
            {
            }

            Assert.IsFalse(command.IsRunning);
        });
    }
}
