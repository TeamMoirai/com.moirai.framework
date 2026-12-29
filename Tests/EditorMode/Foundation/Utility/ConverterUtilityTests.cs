using System;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 验证 <see cref="ConverterUtility"/> 基础类型与字节数组互转（含缓冲区偏移写入与非法参数校验）的正确性，以及像素/英寸/厘米换算在 DPI 未设置与已设置两种情形下的行为。
    /// </summary>
    public class ConverterUtilityTests
    {
        [SetUp]
        public void SetUp()
        {
            ConverterUtility.ScreenDpi = 0;
        }




        [Test]
        public void GetBytes_Bool_NullBuffer_ThrowsGameException()
        {
            Assert.Throws<GameException>(() => ConverterUtility.GetBytes(true, null, 0));
        }

        [Test]
        public void GetBytes_Bool_InvalidStartIndex_ThrowsGameException()
        {
            byte[] buffer = new byte[1];
            Assert.Throws<GameException>(() => ConverterUtility.GetBytes(true, buffer, 2));
        }





        [Test]
        public void GetBytes_Int_RoundTrips()
        {
            int value = 1234567;
            byte[] bytes = ConverterUtility.GetBytes(value);

            int result = ConverterUtility.GetInt32(bytes);

            Assert.AreEqual(value, result);
        }


        [Test]
        public void GetBytes_Float_RoundTrips()
        {
            float value = 3.14159f;
            byte[] bytes = ConverterUtility.GetBytes(value);

            float result = ConverterUtility.GetSingle(bytes);

            Assert.AreEqual(value, result, 0.0001f);
        }











    }
}
