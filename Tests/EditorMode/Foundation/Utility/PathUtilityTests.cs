using System;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 验证 <see cref="PathUtility"/> 的路径规范化（Unity 风格 / 系统风格 / 远程前缀）与合并、URI 判定契约（存档与资源路径的跨平台基座）。
    /// </summary>
    /// <remarks><c>CommonPath</c> 锁定字符公共前缀与参数校验契约；<c>TruncatePath</c> 为浅层目录截取辅助； <br />
    /// <c>GetPersistentDataPlatformPath</c> 依平台宏分叉，属 L3/平台验收面，不在此处判。</remarks>
    public class PathUtilityTests
    {
        [Test]
        public void CommonPath_ShorterSubsequentPath_ReturnsCommonPrefixWithoutOverflow()
        {
            Assert.AreEqual("Asset", PathUtility.CommonPath(new[] { "Assets/Data", "Asset" }));
            Assert.AreEqual("abc", PathUtility.CommonPath(new[] { "abc", "abcd" }));
            Assert.AreEqual(string.Empty, PathUtility.CommonPath(new[] { "Assets/A", "Assets", "" }));
        }


        [Test]
        public void CommonPath_NullOrEmptyInputs_ThrowArgumentException()
        {
            Assert.Catch<ArgumentNullException>(() => PathUtility.CommonPath(null));
            Assert.Catch<ArgumentException>(() => PathUtility.CommonPath(Array.Empty<string>()));
            Assert.Catch<ArgumentException>(() => PathUtility.CommonPath(new[] { "Assets/A", null }));
        }

        [Test]
        public void FormatToUnityPath_Backslashes_BecomeForwardSlashes()
        {
            Assert.AreEqual("D:/Usr/Framework/", PathUtility.FormatToUnityPath(@"D:\Usr\Framework\"));
            Assert.AreEqual("Assets/Data/config.json", PathUtility.FormatToUnityPath(@"Assets\Data\config.json"));
            Assert.IsNull(PathUtility.FormatToUnityPath(null), "null 必须原样返回 null 而非抛出");
        }


        [Test]
        public void GetRemotePath_LocalPath_GetsFilePrefix()
        {
            Assert.AreEqual("file:///D:/Usr/data.json", PathUtility.GetRemotePath(@"D:\Usr\data.json"),
                "本地路径必须补 file:/// 前缀并规范化分隔符");
            Assert.IsNull(PathUtility.GetRemotePath(null));
        }






    }
}
