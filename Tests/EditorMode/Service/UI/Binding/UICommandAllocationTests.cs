using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class UICommandAllocationTests
    {
        private const int ITERATIONS = 200;

        [Test]
        public void Execute_同步命令_稳态零分配()
        {
            var executions = 0;
            var command = new UICommand(() => executions++);
            command.Execute();

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < ITERATIONS; i++)
            {
                command.Execute();
            }

            var after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(ITERATIONS + 1, executions);
            Assert.AreEqual(before, after, "同步命令稳态执行不应产生托管分配。");
        }

        [UnityTest]
        public IEnumerator ExecuteAsync_已完成异步命令_稳态零分配() => UniTask.ToCoroutine(async () =>
        {
            var command = new AsyncUICommand(ct => UniTask.CompletedTask);
            for (var i = 0; i < 10; i++)
            {
                await command.ExecuteAsync(CancellationToken.None);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < ITERATIONS; i++)
            {
                await command.ExecuteAsync(CancellationToken.None);
            }

            var after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(before, after, "已完成异步命令稳态执行不应产生托管分配。");
        });
    }
}
