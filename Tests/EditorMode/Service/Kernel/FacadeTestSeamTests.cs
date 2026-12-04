using System;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.ConfigTable;
using NUnit.Framework;
using UnityEditor.PackageManager;
using UnityEngine;

namespace Service.Kernel
{
    /// <summary>
    /// 门面测试接缝验收（方案 W7.9.5）：接缝替换后门面读到新实例；恢复后读回原实例；替换期间其它 App 服务可解析；生产程序集不得调用接缝。
    /// </summary>
    public class FacadeTestSeamTests
    {
        private interface ISeamProbeOther : IService
        {
        }

        private sealed class SeamProbeOther : ServiceBase, ISeamProbeOther
        {
        }

        private sealed class StubConfigTableHandler : ServiceBase, IConfigTableService
        {
            public Dictionary<string, List<string>> GetAllLocalizedStrings() => new Dictionary<string, List<string>>();
            public IReadOnlyList<string> GetLocalizationLanguageCodes() => Array.Empty<string>();
            public UniTask<Sprite> LoadSpriteByID(string id, System.Threading.CancellationToken cancellationToken) => default;
            public string GetUIWindowLocation(string id) => null;
        }

        [SetUp]
        public void SetUp() => GameServices.Shutdown();

        [TearDown]
        public void TearDown() => GameServices.Shutdown();

        [Test]
        public void UseHandler_Replacement_FacadeReadsNewInstance_UntilRestored()
        {
            var original = new StubConfigTableHandler();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IConfigTableService), original);
            Assert.AreSame(original, ConfigTableService.Internal_PeekHandler(), "前提：原绑定已可经门面读到");

            var replacement = new StubConfigTableHandler();
            using (new ServiceHostFixture().WithAppService<IConfigTableService>(replacement))
            {
                Assert.AreSame(replacement, ConfigTableService.Internal_PeekHandler(),
                    "接缝换入后门面应读到新实例（AppBindingVersion 递增，缓存重绑）");
            }

            Assert.AreSame(original, ConfigTableService.Internal_PeekHandler(),
                "夹具恢复后门面应重新读到原实例");
        }

        [Test]
        public void UseHandler_DuringReplacement_OtherAppServicesStayResolvable()
        {
            var other = new SeamProbeOther();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(ISeamProbeOther), other);

            var replacement = new StubConfigTableHandler();
            using (new ServiceHostFixture().WithAppService<IConfigTableService>(replacement))
            {
                Assert.AreSame(replacement, ConfigTableService.Internal_PeekHandler(), "前提：替换已生效");
                Assert.AreSame(other, GameServices.GetService<ISeamProbeOther>(),
                    "接缝只改动被替换契约，默认世界上的其它 App 服务不受影响");
            }
        }

        [Test]
        public void RuntimeSources_DoNotCallInternalUseHandler()
        {
            string root = ResolvePackageRoot();
            string runtimeRoot = Path.Combine(root, "Runtime");
            Assert.IsTrue(Directory.Exists(runtimeRoot), "取不到 Runtime 目录，接缝守卫空转：" + runtimeRoot);

            var offenders = new List<string>();
            foreach (var file in Directory.GetFiles(runtimeRoot, "*.cs", SearchOption.AllDirectories))
            {
                // W7.4.4 特批：UIServiceHost.Service setter 是 Mod/测试注入入口，允许经接缝换入
                if (file.EndsWith("UIServiceHost.cs", StringComparison.Ordinal)) continue;

                int lineNo = 0;
                foreach (string raw in File.ReadLines(file))
                {
                    lineNo++;
                    string line = raw;
                    int idx = line.IndexOf(".Internal_UseHandler(", StringComparison.Ordinal);
                    if (idx < 0) continue;

                    int comment = line.IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0 && comment < idx) continue;

                    offenders.Add(file.Substring(root.Length + 1) + "(" + lineNo + "): " + line.Trim());
                }
            }

            Assert.IsEmpty(offenders,
                "生产程序集不得调用测试接缝 Internal_UseHandler（方案 W7.6.3；UIServiceHost.Service setter 除外）："
                + Environment.NewLine + string.Join(Environment.NewLine, offenders));
        }

        private static string ResolvePackageRoot()
        {
            var package = PackageInfo.FindForAssembly(typeof(ServiceBase).Assembly);
            Assert.IsNotNull(package, "无法定位 Moirai.Atropos 所属包，接缝守卫无法解析源文件路径。");
            return package.resolvedPath;
        }
    }
}
