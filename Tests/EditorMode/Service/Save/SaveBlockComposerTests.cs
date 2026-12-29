using System.Collections.Generic;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// <see cref="SaveBlockComposer"/> 不可变块合并纯函数测试：查找、按键插入/替换（保持原位）、批量归并、删除、源列表不被修改。
    /// </summary>
    public class SaveBlockComposerTests
    {
        private static SaveBlockEntry Entry(string key, int gold)
        {
            return new SaveBlockEntry(key, 1, SaveBackendIds.JSON, new[] { (byte)gold });
        }

        [Test]
        public void TryFind_HitsExistingKey()
        {
            var source = new List<SaveBlockEntry> { Entry("stats", 1), Entry("inventory", 2) };

            bool found = SaveBlockComposer.TryFind(source, "inventory", out SaveBlockEntry entry);

            Assert.IsTrue(found);
            Assert.AreEqual("inventory", entry.Key);
        }
        [Test]
        public void Upsert_ExistingKey_ReplacesInPlace()
        {
            var source = new List<SaveBlockEntry> { Entry("stats", 1), Entry("inventory", 2), Entry("world", 3) };

            List<SaveBlockEntry> merged = SaveBlockComposer.Upsert(source, Entry("inventory", 9));

            Assert.AreEqual(3, merged.Count, "同键替换不应增加块数");
            Assert.AreEqual("stats", merged[0].Key);
            Assert.AreEqual("inventory", merged[1].Key);
            Assert.AreEqual(9, merged[1].Bytes[0], "同键替换应采用新条目数据");
            Assert.AreEqual("world", merged[2].Key, "替换应保持原插入位置");
        }
        [Test]
        public void UpsertAll_MergesBatch_InOnePass()
        {
            var source = new List<SaveBlockEntry> { Entry("a", 1), Entry("b", 2), Entry("c", 3) };
            var additions = new List<SaveBlockEntry> { Entry("b", 20), Entry("d", 4), Entry("a", 10) };

            List<SaveBlockEntry> merged = SaveBlockComposer.UpsertAll(source, additions);

            Assert.AreEqual(4, merged.Count);
            Assert.AreEqual("a", merged[0].Key);
            Assert.AreEqual(10, merged[0].Bytes[0], "同键应取 additions 中最后一次值");
            Assert.AreEqual("b", merged[1].Key);
            Assert.AreEqual(20, merged[1].Bytes[0]);
            Assert.AreEqual("c", merged[2].Key);
            Assert.AreEqual("d", merged[3].Key);
            Assert.AreEqual(3, source.Count, "源列表不可被修改");
        }
    }
}
