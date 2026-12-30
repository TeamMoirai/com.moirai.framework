using System;
using System.IO;
using Moirai.Atropos.PackageManager;
using NUnit.Framework;

namespace Tools.PackageManager
{
    /// <summary>
    /// 依赖进程外 git 的集成夹具环境预检：受限沙箱/ACL 下子进程不可用时降级为 Ignore，避免混入功能红数。
    /// </summary>
    internal static class GitFixtureEnvironment
    {
        /// <summary>
        /// 在临时目录实际跑一次 <c>git init -q</c>；子进程不可启动或返回非零即显式忽略当前用例。
        /// </summary>
        internal static void AssertGitSubprocessAvailable()
        {
            string probeDir = Path.Combine(Path.GetTempPath(), "moirai-git-probe-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(probeDir);
                GitRunResult probe = GitProcessUtility.Run(null, probeDir, "init -q", 10000);
                if (!probe.Ok)
                {
                    Assert.Ignore("git 子进程在当前环境不可用（退出码 " + probe.ExitCode + "）：" + probe.FailureReason());
                }
            }
            finally
            {
                try
                {
                    if (Directory.Exists(probeDir)) Directory.Delete(probeDir, true);
                }
                catch (IOException)
                {
                    // 临时探测目录清理失败不影响判定
                }
                catch (UnauthorizedAccessException)
                {
                    // 受限环境下可能无删除权限，忽略
                }
            }
        }
    }
}
