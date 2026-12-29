using System;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine;

namespace Foundation.Utility
{
    /// <summary>
    /// 验证几何随机点的分布正确性：圆内/球内的均匀性靠半径取 <c>sqrt(u)</c> / <c>cbrt(u)</c>，漏掉这一步点会往圆心堆。
    /// </summary>
    public class MathsUtilityRandomTests
    {
        private ulong _seedBefore;

        [SetUp]
        public void SetUp()
        {
            _seedBefore = RandomUtility.Seed;
            RandomUtility.Reseed(1717UL);
        }

        [TearDown]
        public void TearDown()
        {
            RandomUtility.Reseed(_seedBefore);
        }



        [Test]
        public void RandomPointInsideUnitCircle_IsAreaUniform()
        {
            // 面积均匀的圆盘 E|p| = 2/3；半径直接取 u（少一步 sqrt）会得到 0.5，往圆心堆
            double sum = 0;
            const int n = 60000;
            for (int i = 0; i < n; i++) sum += MathsUtility.RandomPointInsideUnitCircle().magnitude;

            Assert.AreEqual(2.0 / 3.0, sum / n, 0.01, "圆内取点的半径分布");
        }

        [Test]
        public void RandomPointInsideUnitSphere_IsVolumeUniform()
        {
            // 体积均匀的球 E|p| = 3/4
            double sum = 0;
            const int n = 60000;
            float maxMagnitude = 0f;
            for (int i = 0; i < n; i++)
            {
                var p = MathsUtility.RandomPointInsideUnitSphere();
                sum += p.magnitude;
                maxMagnitude = Mathf.Max(maxMagnitude, p.magnitude);
            }

            Assert.LessOrEqual(maxMagnitude, 1.0001f, "不得跑出单位球");
            Assert.AreEqual(0.75, sum / n, 0.01, "球内取点的半径分布");
        }







        [Test]
        public void ColorRandoms_StayInRange()
        {
            var min = new Color(0.2f, 0.4f, 0.6f, 0.8f);
            var max = new Color(0.3f, 0.5f, 0.7f, 0.9f);
            for (int i = 0; i < 500; i++)
            {
                var c = Color.white.RandomColor(min, max);
                Assert.GreaterOrEqual(c.r, 0.2f);
                Assert.LessOrEqual(c.r, 0.3001f);
                Assert.GreaterOrEqual(c.a, 0.8f);
                Assert.LessOrEqual(c.a, 0.9001f);
            }

            var fromPalette = ColorsUtility.RandomColor();
            Assert.GreaterOrEqual(fromPalette.r, 0f);
            Assert.LessOrEqual(Mathf.Max(fromPalette.r, Mathf.Max(fromPalette.g, fromPalette.b)), 1f);
        }
    }
}
