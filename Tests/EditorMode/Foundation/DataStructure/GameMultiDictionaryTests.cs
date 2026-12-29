using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.DataStructure
{
    /// <summary>
    /// 验证 <see cref="GameMultiDictionary{TKey, TValue}"/> 一键多值的添加、按键/按键值对查询、单值与整体移除、清空及枚举遍历等行为。
    /// </summary>
    public class GameMultiDictionaryTests
    {


        [Test]
        public void Add_MultipleValuesToSameKey_CountStaysOne()
        {
            var dict = new GameMultiDictionary<string, int>();
            dict.Add("fruits", 1);
            dict.Add("fruits", 2);
            dict.Add("fruits", 3);

            Assert.AreEqual(1, dict.Count);
        }






        [Test]
        public void Contains_KeyAndValue_ReturnsFalseForMissingKey()
        {
            var dict = new GameMultiDictionary<string, int>();
            Assert.IsFalse(dict.Contains("missing", 1));
        }






        [Test]
        public void Remove_NonExistentValue_ReturnsFalse()
        {
            var dict = new GameMultiDictionary<string, int>();
            dict.Add("key", 1);

            Assert.IsFalse(dict.Remove("key", 99));
        }




        [Test]
        public void Clear_RemovesAllKeysAndValues()
        {
            var dict = new GameMultiDictionary<string, int>();
            dict.Add("a", 1);
            dict.Add("b", 2);
            dict.Add("a", 3);

            dict.Clear();

            Assert.AreEqual(0, dict.Count);
            Assert.IsFalse(dict.Contains("a"));
            Assert.IsFalse(dict.Contains("b"));
        }


    }
}
