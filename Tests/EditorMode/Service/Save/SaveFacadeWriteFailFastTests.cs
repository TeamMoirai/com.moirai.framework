using Moirai.Atropos;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 门面写路径 fail-fast：无 Handler 时删除/备份创建与恢复必须抛带接入指引的 GameException，只有 TryDelete* 允许 false。
    /// </summary>
    public class SaveFacadeWriteFailFastTests
    {
        [SetUp]
        public void SetUp() => GameServices.Shutdown();

        [TearDown]
        public void TearDown() => GameServices.Shutdown();

        [Test]
        public void DeleteSave_WithoutHandler_Throws()
        {
            Assert.Throws<GameException>(() => GameApp.Save.DeleteSave("slot"), "无 Handler 的删除不得静默成功");
        }
        [Test]
        public void CreateBackup_WithoutHandler_Throws()
        {
            Assert.Throws<GameException>(() => GameApp.Save.CreateBackup("slot"));
        }
        [Test]
        public void TryDeleteSave_WithoutHandler_ReturnsFalse()
        {
            Assert.IsFalse(GameApp.Save.TryDeleteSave("slot"), "TryDelete* 允许 false 表示未发生删除");
        }
    }
}
