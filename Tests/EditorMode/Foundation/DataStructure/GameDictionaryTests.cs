using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.DataStructure
{
    /// <summary>
    /// 验证 <see cref="GameDictionary{TKey, TValue}"/> 的添加、索引读写、按下标访问键值、包含性检查、移除与按插入序遍历等行为。
    /// </summary>
    public class GameDictionaryTests
    {





        [Test]
        public void GetValueByIndex_ReturnsCorrectValue()
        {
            var dict = new GameDictionary<string, int>();
            dict.Add("a", 10);
            dict.Add("b", 20);

            Assert.AreEqual(10, dict.GetValueByIndex(0));
            Assert.AreEqual(20, dict.GetValueByIndex(1));
        }



        [Test]
        public void ContainsKey_ExistingKey_ReturnsTrue()
        {
            var dict = new GameDictionary<string, int>();
            dict.Add("hello", 1);

            Assert.IsTrue(dict.ContainsKey("hello"));
        }


        [Test]
        public void TryGetValue_ExistingKey_ReturnsTrueAndValue()
        {
            var dict = new GameDictionary<string, int>();
            dict.Add("key", 42);

            bool found = dict.TryGetValue("key", out int val);

            Assert.IsTrue(found);
            Assert.AreEqual(42, val);
        }




        [Test]
        public void Remove_KeyListDesyncedFromDictionary_StillRemovesDictionaryEntry()
        {
            var dict = new GameDictionary<string, int>();
            dict.Add("a", 1);

            // Keys 暴露的是原始 List——外部经它删除键时两容器即漂移（Remove 的 && 短路会静默漏删字典项）
            dict.Keys.Remove("a");

            bool removed = dict.Remove("a");

            Assert.IsTrue(removed, "键表已缺失时 Remove 必须仍清掉字典项——短路会把漂移固化为永久不一致");
            Assert.IsFalse(dict.ContainsKey("a"));
        }


        [Test]
        public void Keys_ReturnsInsertionOrder()
        {
            var dict = new GameDictionary<string, int>();
            dict.Add("c", 3);
            dict.Add("a", 1);
            dict.Add("b", 2);

            Assert.AreEqual("c", dict.Keys[0]);
            Assert.AreEqual("a", dict.Keys[1]);
            Assert.AreEqual("b", dict.Keys[2]);
        }
    }
}
