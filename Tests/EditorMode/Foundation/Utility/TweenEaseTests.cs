using System;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine;

namespace Foundation.Utility
{
    /// <summary>
    /// <see cref="TweenEase"/> 与 <see cref="EaseUtility"/> 的 EditMode 单元测试：缓动函数值与 Robert Penner 参考公式逐点比对。
    /// </summary>
    /// <remarks>
    /// 参考公式在 <c>TweenEaseTests.Easing.cs</c> partial 内；零分配契约与隐式转换语义单独覆盖。
    /// </remarks>
    public partial class TweenEaseTests
    {
        private static readonly float[] k_Samples = { 0f, 0.1f, 0.25f, 0.5f, 0.75f, 0.9f, 1f };

        #region 缓动函数与参考公式比对 [EASE VS REFERENCE]


        [Test]
        public void Ease_Quadratic_MatchesReference()
        {
            foreach (float t in k_Samples)
            {
                Assert.AreEqual(In_Quadratic(t), EaseUtility.Evaluate(TweenUtility.EEase.InQuad, t), 1e-4f, $"In t={t}");
                Assert.AreEqual(Out_Quadratic(t), EaseUtility.Evaluate(TweenUtility.EEase.OutQuad, t), 1e-4f, $"Out t={t}");
                Assert.AreEqual(InOut_Quadratic(t), EaseUtility.Evaluate(TweenUtility.EEase.InOutQuad, t), 1e-4f, $"InOut t={t}");
            }
        }









        #region 标准 Penner 参照 [STANDARD PENNER REFERENCE]



        #endregion


        [Test]
        public void Ease_BoundaryValues_ExactEndpoints()
        {
            // 全部缓动端点契约：f(0)=0, f(1)=1（Bounce/Elastic 超调仅存在于内部）
            for (TweenUtility.EEase ease = TweenUtility.EEase.Linear; ease <= TweenUtility.EEase.InOutCirc; ease++)
            {
                Assert.AreEqual(0f, EaseUtility.Evaluate(ease, 0f), 1e-5f, $"{ease} f(0)");
                Assert.AreEqual(1f, EaseUtility.Evaluate(ease, 1f), 1e-5f, $"{ease} f(1)");
            }
        }


        #endregion

        #region 零分配契约 [ZERO-ALLOC CONTRACT]

        [Test]
        public void EnumConstruct_IsZeroAlloc_NoCurveOwned()
        {
            var ease = new TweenEase(TweenUtility.EEase.OutQuad);

            Assert.IsTrue(ease.IsEase);
            Assert.IsFalse(ease.IsCurve);
            Assert.IsNull(ease.AnimationCurve, "枚举模式不得持有 AnimationCurve（零分配契约）");
        }




        [Test]
        public void CurveConstruct_EvaluatesCurve()
        {
            var curve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1f, 1f));
            var ease = new TweenEase(curve);

            Assert.IsTrue(ease.IsCurve);
            Assert.IsNotNull(ease.AnimationCurve);
            Assert.AreEqual(curve.Evaluate(0.25f), ease.Evaluate(0.25f), 0.00001f);
        }

        #endregion
    }
}
