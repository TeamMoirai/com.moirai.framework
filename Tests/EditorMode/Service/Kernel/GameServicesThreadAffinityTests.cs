using System;
using System.Threading;
using Moirai.Atropos;
using NUnit.Framework;
using Tim = Moirai.Atropos.Timer;
using UnityAssertionException = UnityEngine.Assertions.AssertionException;

namespace Service.Kernel
{
    /// <summary>
    /// <see cref="GameServices"/> 线程亲和契约（方案 W9.3）：后台线程直接调用门面必须 fail-fast。
    /// </summary>
    /// <remarks>
    /// 守卫只在编辑器与开发构建参与编译，故判据落在 L1；后台线程经 <c>MainThreadDispatcher</c> 切回的正向路径见 <c>MainThreadDispatcherTests</c>。
    /// </remarks>
    public class GameServicesThreadAffinityTests
    {
        private const string GUARD_MESSAGE = "GameServices must only be used from the main thread";

        [TestCase("GetService")]
        [TestCase("TryGetService")]
        [TestCase("ShutdownContainer")]
        [TestCase("FacadeRead")]
        public void Entry_FromBackgroundThread_FailsFast(string entry)
        {
            Exception caught = null;
            var thread = new Thread(() =>
            {
                try
                {
                    Invoke(entry);
                }
                catch (Exception exception)
                {
                    caught = exception;
                }
            });
            thread.IsBackground = true;
            thread.Start();
            thread.Join();

            Assert.IsInstanceOf<UnityAssertionException>(caught, "后台线程直接调用门面必须 fail-fast：" + entry);
            StringAssert.Contains(GUARD_MESSAGE, caught.Message);
        }

        [Test]
        public void Entry_FromMainThread_PassesGuard()
        {
            Assert.DoesNotThrow(() =>
            {
                Invoke("GetService");
                Invoke("ShutdownContainer");
            });
        }

        private static void Invoke(string entry)
        {
            switch (entry)
            {
                case "GetService":
                    _ = GameServices.GetService<Tim.ITimerService>();
                    break;
                case "TryGetService":
                    _ = GameServices.TryGetService<Tim.ITimerService>(out _);
                    break;
                case "ShutdownContainer":
                    GameServices.ShutdownContainer(EServiceScopeKind.Gameplay);
                    break;
                case "FacadeRead":
                    // 业务门面读路径（生成的 Handler → AppServiceCache）也须 fail-fast
                    _ = Moirai.Atropos.ConfigTable.ConfigTableService.Internal_PeekHandler();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(entry));
            }
        }
    }
}
