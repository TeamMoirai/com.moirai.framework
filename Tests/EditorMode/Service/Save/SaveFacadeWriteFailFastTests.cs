using System;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 服务未就绪时的访问契约：<see cref="GameApp.Save"/> 未绑定即抛 <see cref="InvalidOperationException"/>（写路径不得静默丢档）；
    /// 容错探测走 <see cref="GameApp.TryGet{T}"/>。
    /// </summary>
    public class SaveFacadeWriteFailFastTests
    {
        [SetUp]
        public void SetUp()
        {
            GameServices.Shutdown();
            SaveService.Internal_UseHandler(null);
        }

        [TearDown]
        public void TearDown()
        {
            SaveService.Internal_UseHandler(null);
            GameServices.Shutdown();
        }

        [Test]
        public void DeleteSave_WithoutHandler_Throws()
        {
            Assert.Throws<InvalidOperationException>(() => GameApp.Save.DeleteSave("slot"), "无 Handler 的删除不得静默成功");
        }
        [Test]
        public void CreateBackup_WithoutHandler_Throws()
        {
            Assert.Throws<InvalidOperationException>(() => GameApp.Save.CreateBackup("slot"));
        }
        [Test]
        public void TryDeleteSave_WithoutHandler_ReturnsFalse()
        {
            Assert.IsFalse(GameApp.IsAvailable<ISaveService>());
            Assert.IsFalse(GameApp.TryGet<ISaveService>(out _), "未绑定时容错探测返回 false，由调用方决定是否继续");
        }
    }
}
