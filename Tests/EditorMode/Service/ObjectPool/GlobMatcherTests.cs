using Moirai.Atropos.ObjectPool;
using NUnit.Framework;

namespace Service.ObjectPool
{
    /// <summary>
    /// PoolGlobMatcher 回归测试：字面量 / 单级 * / 递归 ** / 单字符 ? / 空段边界。
    /// </summary>
    public sealed class GlobMatcherTests
    {
        #region 字面量 [LITERAL]

        [Test]
        public void Literal_ExactPath_Matches()
        {
            PoolGlobMatcher matcher = PoolGlobMatcher.Compile("Assets/Prefabs/Enemy");

            Assert.IsTrue(matcher.IsValid);
            Assert.IsTrue(matcher.IsLiteralPattern);
            Assert.IsTrue(matcher.IsMatch("Assets/Prefabs/Enemy"));
        }

        #endregion

        #region 单级通配 * [SINGLE-LEVEL STAR]

        [Test]
        public void Star_DoesNotCrossSlash()
        {
            PoolGlobMatcher matcher = PoolGlobMatcher.Compile("Assets/*/Enemy");

            Assert.IsFalse(matcher.IsMatch("Assets/A/B/Enemy"), "* must not span multiple segments");
            Assert.IsFalse(matcher.IsMatch("Assets/Enemy"));
            Assert.IsFalse(matcher.IsMatch("Assets/Prefabs/Ally"));
        }

        #endregion

        #region 递归通配 ** [RECURSIVE STAR]

        [Test]
        public void RecursiveStar_MatchesZeroOrMoreSegments()
        {
            PoolGlobMatcher matcher = PoolGlobMatcher.Compile("Assets/**");

            Assert.IsTrue(matcher.IsMatch("Assets"), "trailing ** can match empty remainder");
            Assert.IsTrue(matcher.IsMatch("Assets/Prefabs"));
            Assert.IsTrue(matcher.IsMatch("Assets/A/B/C/D"));
            Assert.IsFalse(matcher.IsMatch("Other/A"), "prefix literal must match");
        }

        #endregion

        #region 单字符通配 ? [SINGLE CHAR]

        [Test]
        public void QuestionMark_MatchesSingleChar()
        {
            PoolGlobMatcher matcher = PoolGlobMatcher.Compile("Assets/Fo?");

            Assert.IsTrue(matcher.IsMatch("Assets/Foo"));
            Assert.IsTrue(matcher.IsMatch("Assets/Fob"));
            Assert.IsFalse(matcher.IsMatch("Assets/Foox"), "? is exactly one char");
            Assert.IsFalse(matcher.IsMatch("Assets/Fo"));
            Assert.IsFalse(matcher.IsMatch("Assets/Foo/Bar"));
        }

        #endregion

        #region 空段与边界 [EMPTY SEGMENTS & EDGES]

        #endregion

        #region IsLiteralPattern [LITERAL FLAG]

        [Test]
        public void IsLiteralPattern_FalseWithAnyWildcard()
        {
            Assert.IsFalse(PoolGlobMatcher.Compile("Assets/*").IsLiteralPattern);
            Assert.IsFalse(PoolGlobMatcher.Compile("Assets/**").IsLiteralPattern);
            Assert.IsFalse(PoolGlobMatcher.Compile("Assets/Fo?").IsLiteralPattern);
            Assert.IsFalse(PoolGlobMatcher.Compile("Assets/F*").IsLiteralPattern);
        }

        #endregion
    }
}
