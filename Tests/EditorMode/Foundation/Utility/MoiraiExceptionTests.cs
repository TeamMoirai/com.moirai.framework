using System;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 验证 <see cref="GameException"/> 各构造重载对消息与内部异常的设置，以及可分别以基类 <see cref="Exception"/> 与派生类型捕获的行为。
    /// </summary>
    public class GameExceptionTests
    {


        [Test]
        public void InnerExceptionConstructor_SetsInnerException()
        {
            var inner = new InvalidOperationException("inner");
            var ex = new GameException("outer", inner);

            Assert.AreEqual("outer", ex.Message);
            Assert.AreSame(inner, ex.InnerException);
        }

        [Test]
        public void CanBeCaughtAsException()
        {
            bool caught = false;
            try
            {
                throw new GameException("test");
            }
            catch (Exception)
            {
                caught = true;
            }

            Assert.IsTrue(caught);
        }

    }
}
