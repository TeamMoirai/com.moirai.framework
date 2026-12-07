using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Core;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// UI 操作调度契约：主线程亲和断言在后台线程触发失败。
    /// </summary>
    public sealed class UIOperationSchedulerTests
    {
        [UnityTest]
        public IEnumerator 非主线程调用_断言失败() => UniTask.ToCoroutine(async () =>
        {
            var exception = await UniTask.RunOnThreadPool(() =>
            {
                try
                {
                    UIOperationScheduler.AssertMainThread("TEST");
                    return null;
                }
                catch (Exception ex)
                {
                    return ex;
                }
            });

            Assert.IsNotNull(exception, "后台线程调用主线程断言必须抛断言异常。");
        });

        [Test]
        public void 主线程调用_断言通过()
        {
            Assert.DoesNotThrow(() => UIOperationScheduler.AssertMainThread("TEST"));
        }
    }
}
