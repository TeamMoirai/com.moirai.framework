using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Kernel
{
    /// <summary>
    /// 异步关闭协作者测试：关闭中拒绝新操作、令牌随关停取消、排空等待与超时预算语义。
    /// </summary>
    public class AsyncShutdownCoordinatorTests
    {
        [Test]
        public void BeginOperation_ShutdownAlreadyRequested_Throws()
        {
            var coordinator = new AsyncShutdownCoordinator();
            coordinator.RequestShutdown();

            Assert.Throws<GameException>(() => coordinator.BeginOperation("SaveBlock"));
        }




    }
}
