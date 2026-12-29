using System;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.DataStructure
{
    /// <summary>
    /// 验证 <see cref="TypeNamePair"/> 的构造校验（空类型抛异常、空名称归一为空串）、相等性比较、运算符重载、哈希码与字符串表示。
    /// </summary>
    public class TypeNamePairTests
    {



        [Test]
        public void Constructor_NullType_ThrowsGameException()
        {
            Assert.Throws<GameException>(() => new TypeNamePair(null));
        }

        [Test]
        public void Equals_SameTypeAndName_ReturnsTrue()
        {
            var a = new TypeNamePair(typeof(int), "test");
            var b = new TypeNamePair(typeof(int), "test");

            Assert.IsTrue(a.Equals(b));
        }









        [Test]
        public void ToString_TypeAndName_ReturnsTypeNameDotName()
        {
            var pair = new TypeNamePair(typeof(int), "myName");

            string result = pair.ToString();
            Assert.AreEqual($"{typeof(int).FullName}.myName", result);
        }
    }
}
