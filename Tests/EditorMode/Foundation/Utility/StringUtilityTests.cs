using System;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    public class StringUtilityTests
    {
        [SetUp]
        public void SetUp()
        {
            StringUtility.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            StringUtility.Clear();
        }

        #region 基础功能测试



        [Test]
        public void Append_String_WorksCorrectly()
        {
            var adapter = StringUtility.CreateStringBuilder();
            adapter.Append("Hello");
            adapter.Append(" ");
            adapter.Append("World");
            Assert.AreEqual("Hello World", adapter.ToStringAndDispose());
        }







        [Test]
        public void ToStringAndDispose_ReturnsStringAndDisposes()
        {
            var adapter = StringUtility.CreateStringBuilder();
            adapter.Append("Test");
            string result = adapter.ToStringAndDispose();
            Assert.AreEqual("Test", result);
        }

        #endregion

        #region Format 测试


        [Test]
        public void Format_OneArg_WithSpecifierOrAlignment_FallsBackToAppendFormat()
        {
            var adapter = StringUtility.CreateStringBuilder();
            Assert.AreEqual(string.Format("N={0:N2}", 1234.5),
                adapter.Format("N={0:N2}", 1234.5), "带格式说明的占位符须保留 AppendFormat 语义");
            Assert.AreEqual(string.Format("[{0,5}]", 7),
                adapter.Format("[{0,5}]", 7), "带对齐的占位符须保留 AppendFormat 语义");
            Assert.AreEqual(string.Format("{0}-{1}", 1, 2),
                adapter.Format("{0}-{1}", 1, 2), "多占位符须走通用回退");
            adapter.Dispose();
        }




        [Test]
        public void Format_FourArgs_FormatsCorrectly()
        {
            var adapter = StringUtility.CreateStringBuilder();
            string result = adapter.Format("{0}{1}{2}{3}", 1, 2, 3, 4);
            Assert.AreEqual("1234", result);
            adapter.Dispose();
        }



        #endregion

        #region Concat 测试





        [Test]
        public void Concat_MixedTypes_FormatsCorrectly()
        {
            var adapter = StringUtility.CreateStringBuilder();
            string result = adapter.Concat("HP: ", 100, " / ", 200);
            Assert.AreEqual("HP: 100 / 200", result);
            adapter.Dispose();
        }

        #endregion

        #region Join 测试

        [Test]
        public void Join_Array_FormatsCorrectly()
        {
            var adapter = StringUtility.CreateStringBuilder();
            string[] items = { "apple", "banana", "cherry" };
            string result = adapter.Join(", ", items);
            Assert.AreEqual("apple, banana, cherry", result);
            adapter.Dispose();
        }




        #endregion

        #region GetString 简化模式测试

        [Test]
        public void GetString_Lambda_FormatsCorrectly()
        {
            string result = StringUtility.GetString(sb =>
            {
                sb.Append("Hello ");
                sb.Append("World");
            });
            Assert.AreEqual("Hello World", result);
        }


        #endregion

        #region 链式调用测试



        #endregion

        #region 池化/复用测试



        #endregion

        #region 边界条件测试






        #endregion

        #region 静态 Format 测试 [STATIC FORMAT TESTS]

        // IStringBuilder.Format/Concat 直接返回结果字符串、不写入构建器内容——静态外观是等价路径。



        #endregion

        #region 静态 Concat 测试 [STATIC CONCAT TESTS]







        #endregion

        #region 静态 Join 测试 [STATIC JOIN TESTS]






        #endregion

        #region 静态 Insert 测试 [STATIC INSERT TESTS]





        [Test]
        public void Static_Insert_StringWithCount()
        {
            Assert.AreEqual("HeXXllo", StringUtility.Insert("Hello", 2, "X", 2));
        }


        #endregion

        #region 静态 Remove 测试 [STATIC REMOVE TESTS]

        [Test]
        public void Static_Remove_Middle()
        {
            Assert.AreEqual("Heo", StringUtility.Remove("Hello", 2, 2));
        }





        #endregion

        #region 静态 Replace 测试 [STATIC REPLACE TESTS]







        #endregion
    }
}
