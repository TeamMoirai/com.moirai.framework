using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEditor.PackageManager;

namespace Service.Kernel
{
    /// <summary>
    /// 门面/后端纪律守卫（源码扫描口径）：
    /// ① 后端（Backend/ 档）内不得调用兄弟服务静态门面（白名单：自身门面、编辑器 ForEditor 直读入口）；
    /// ② 门面文件不得声明业务静态字段（白名单：s_Warned* 会话级一次性诊断闩、static readonly）；
    /// ③ 门面不得经 GameServices.GetService/GetRequiredService 解析（装配面归 UIBackendAssembly，门面只转发）。
    /// </summary>
    /// <remarks>
    /// 「门面文件不得引用具体 Backend 类型或 settings 类型」一条需要方法级作用域（宿主工厂 GetHandlerFromSettings 按设计引用 settings），
    /// 源码行级扫描无法可靠圈定，随 W8 分析器规则补齐（编译期限定到非工厂方法）。 <br />
    /// 生产程序集禁调 Internal_UseHandler 的守卫在 <see cref="FacadeTestSeamTests"/>。
    /// </remarks>
    public class BackendDependencyGuardTests
    {
        private static readonly string[] s_FacadeNames =
        {
            "AudioService", "TimerService", "SceneService", "SaveService", "ProcedureService",
            "InputService", "ObjectPoolService", "LocalizationService", "DebuggerService",
            "AssetService", "ConfigTableService", "UIService",
        };

        private static readonly Dictionary<string, string> s_FolderToOwnFacade = new Dictionary<string, string>
        {
            { "Audio", "AudioService" }, { "Timer", "TimerService" }, { "Scene", "SceneService" },
            { "Save", "SaveService" }, { "Procedure", "ProcedureService" }, { "Input", "InputService" },
            { "ObjectPool", "ObjectPoolService" }, { "Localization", "LocalizationService" },
            { "Debugger", "DebuggerService" }, { "Asset", "AssetService" },
            { "ConfigTable", "ConfigTableService" }, { "UI", "UIService" },
        };

        [SetUp]
        public void SetUp() => Assert.IsTrue(Directory.Exists(ResolvePackageRoot()), "取不到包根，守卫空转");

        [Test]
        public void Backends_DoNotCallSiblingServiceFacades()
        {
            string servicesRoot = Path.Combine(ResolvePackageRoot(), "Runtime", "Services");
            Assert.IsTrue(Directory.Exists(servicesRoot), "取不到 Runtime/Services 目录：" + servicesRoot);

            var offenders = new List<string>();
            int scanned = 0;
            foreach (var dir in Directory.GetDirectories(servicesRoot, "Backend", SearchOption.AllDirectories))
            {
                var folder = new DirectoryInfo(Path.GetDirectoryName(dir));
                string own = s_FolderToOwnFacade.TryGetValue(folder.Name, out var mapped) ? mapped : null;

                foreach (var file in Directory.GetFiles(dir, "*.cs"))
                {
                    scanned++;
                    int lineNo = 0;
                    foreach (string raw in File.ReadLines(file))
                    {
                        lineNo++;
                        string line = raw;
                        int comment = line.IndexOf("//", StringComparison.Ordinal);
                        if (comment >= 0) line = line.Substring(0, comment);

                        foreach (var fac in s_FacadeNames)
                        {
                            if (fac == own) continue;

                            // 只查成员访问（门面名后跟点）；ForEditor 编辑器直读入口在白名单内
                            foreach (Match m in Regex.Matches(line, @"\b" + fac + @"\.(\w+)"))
                            {
                                if (m.Groups[1].Value.Contains("ForEditor")) continue;
                                offenders.Add(file.Substring(ResolvePackageRoot().Length + 1) + "(" + lineNo + "): " + m.Value);
                            }
                        }
                    }
                }
            }

            Assert.Greater(scanned, 0, "没有扫到任何 Backend 文件，守卫空转");
            Assert.IsEmpty(offenders,
                "Backend 内不得调用兄弟服务静态门面（经 Context 按契约解析；白名单：自身门面、编辑器 ForEditor 入口）："
                + Environment.NewLine + string.Join(Environment.NewLine, offenders));
        }

        [Test]
        public void UIServiceRootFiles_DoNotCallSiblingServiceFacades()
        {
            string uiRoot = Path.Combine(ResolvePackageRoot(), "Runtime", "Services", "UI");
            Assert.IsTrue(Directory.Exists(uiRoot), "取不到 UI 模块根目录：" + uiRoot);

            var offenders = new List<string>();
            int scanned = 0;
            foreach (var file in Directory.GetFiles(uiRoot, "*.cs", SearchOption.TopDirectoryOnly))
            {
                scanned++;
                int lineNo = 0;
                foreach (string raw in File.ReadLines(file))
                {
                    lineNo++;
                    string line = raw;
                    int comment = line.IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0) line = line.Substring(0, comment);

                    foreach (var fac in s_FacadeNames)
                    {
                        // UI 根目录归 UI 门面自身：诊断标签等自引用不算兄弟门面调用
                        if (fac == "UIService") continue;

                        foreach (Match m in Regex.Matches(line, @"\b" + fac + @"\.(\w+)"))
                        {
                            if (m.Groups[1].Value.Contains("ForEditor")) continue;
                            offenders.Add(file.Substring(ResolvePackageRoot().Length + 1) + "(" + lineNo + "): " + m.Value);
                        }
                    }
                }
            }

            Assert.Greater(scanned, 0, "没有扫到任何 UI 根目录文件，守卫空转");
            Assert.IsEmpty(offenders,
                "UI 根目录文件不得调用兄弟服务静态门面（服务间引用范式：经当前上下文按契约解析）："
                + Environment.NewLine + string.Join(Environment.NewLine, offenders));
        }

        [Test]
        public void Backends_DoNotDependOnDebuggerService()
        {
            // 调试面板经 IServiceDebuggerPanels 能力接口由调试器发现：后端不得再声明依赖或经上下文解析调试器
            string servicesRoot = Path.Combine(ResolvePackageRoot(), "Runtime", "Services");
            Assert.IsTrue(Directory.Exists(servicesRoot), "取不到 Runtime/Services 目录：" + servicesRoot);

            var dependencyAttr = new Regex(@"ServiceDependency\s*\([^)]*\)", RegexOptions.Singleline);
            var resolver = new Regex(@"(?:GetRequiredService|GetService|TryGetService)\s*<\s*(?:[\w.]+\.)?IDebuggerService\s*>");
            var offenders = new List<string>();
            int scanned = 0;

            foreach (var dir in Directory.GetDirectories(servicesRoot, "Backend", SearchOption.AllDirectories))
            {
                foreach (var file in Directory.GetFiles(dir, "*.cs"))
                {
                    scanned++;
                    string text = File.ReadAllText(file);
                    string relative = file.Substring(ResolvePackageRoot().Length + 1);

                    foreach (Match m in dependencyAttr.Matches(text))
                    {
                        if (!Regex.IsMatch(m.Value, @"\bIDebuggerService\b")) continue;
                        int lineNo = text.Substring(0, m.Index).Split('\n').Length;
                        offenders.Add(relative + "(" + lineNo + "): " + m.Value);
                    }

                    foreach (Match m in resolver.Matches(text))
                    {
                        int lineNo = text.Substring(0, m.Index).Split('\n').Length;
                        offenders.Add(relative + "(" + lineNo + "): " + m.Value);
                    }
                }
            }

            Assert.Greater(scanned, 0, "没有扫到任何 Backend 文件，守卫空转");
            Assert.IsEmpty(offenders,
                "Backend 不得依赖 IDebuggerService（调试面板经 IServiceDebuggerPanels 能力接口由调试器发现）："
                + Environment.NewLine + string.Join(Environment.NewLine, offenders));
        }

        [Test]
        public void FacadeFiles_DeclareNoStaticFields_BeyondDiagnosticLatches()
        {
            var offenders = new List<string>();
            int scanned = 0;
            foreach (var file in EnumerateFacadeFiles())
            {
                scanned++;
                int lineNo = 0;
                foreach (string raw in File.ReadLines(file))
                {
                    lineNo++;
                    string line = raw;
                    int comment = line.IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0) line = line.Substring(0, comment);

                    // 只认字段声明形状：static + 非只读 + 类型后紧跟 s_ 标识符并以 ;/= 收尾（属性体内的 s_ 引用不算）
                    var declared = Regex.Match(line, @"\bstatic\s+(?!readonly\b)[\w<>.,\[\]\(\)\s]+?\b(?<name>s_\w+)\s*(;|=)");
                    if (!declared.Success) continue;

                    string fieldName = declared.Groups["name"].Value;
                    if (fieldName.StartsWith("s_Warned", StringComparison.Ordinal)) continue;

                    offenders.Add(file.Substring(ResolvePackageRoot().Length + 1) + "(" + lineNo + "): " + fieldName);
                }
            }

            Assert.Greater(scanned, 0, "没有扫到任何门面文件，守卫空转");
            Assert.IsEmpty(offenders,
                "静态门面文件不得声明业务静态字段（白名单：s_Warned* 会话级一次性诊断闩、static readonly）："
                + Environment.NewLine + string.Join(Environment.NewLine, offenders));
        }

        [Test]
        public void FacadeFiles_DoNotResolveViaGameServicesGetService()
        {
            var offenders = new List<string>();
            int scanned = 0;
            foreach (var file in EnumerateFacadeFiles())
            {

                scanned++;
                int lineNo = 0;
                foreach (string raw in File.ReadLines(file))
                {
                    lineNo++;
                    string line = raw;
                    int comment = line.IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0) line = line.Substring(0, comment);

                    int idx = line.IndexOf("GameServices.GetService<", StringComparison.Ordinal);
                    int idxRequired = line.IndexOf("GameServices.GetRequiredService<", StringComparison.Ordinal);
                    if (idx < 0 && idxRequired < 0) continue;

                    offenders.Add(file.Substring(ResolvePackageRoot().Length + 1) + "(" + lineNo + "): " + line.Trim());
                }
            }

            Assert.Greater(scanned, 0, "没有扫到任何门面文件，守卫空转");
            Assert.IsEmpty(offenders,
                "静态门面不得经 GameServices.GetService/GetRequiredService 解析（门面读面只认 AppServiceCache；装配面归 UIBackendAssembly）："
                + Environment.NewLine + string.Join(Environment.NewLine, offenders));
        }

        /// <summary>
        /// 门面文件集合：持 [ProviderHandlerHost] 的宿主文件及其同门面 partial 文件（文件名以门面类名开头）。
        /// </summary>
        private static IEnumerable<string> EnumerateFacadeFiles()
        {
            string servicesRoot = Path.Combine(ResolvePackageRoot(), "Runtime", "Services");
            foreach (var fac in s_FacadeNames)
            {
                string searchPattern = fac + "*.cs";
                foreach (var file in Directory.GetFiles(servicesRoot, searchPattern, SearchOption.AllDirectories))
                {
                    // 排除同名前缀的 Backend/Settings 文件：SaveBackend/AssetServiceSettings 不是门面文件
                    var name = Path.GetFileName(file);
                    if (name.Contains("Backend") || name.Contains("Settings") || name.Contains("Builder")) continue;
                    yield return file;
                }
            }
        }

        private static string ResolvePackageRoot()
        {
            var package = PackageInfo.FindForAssembly(typeof(ServiceBase).Assembly);
            Assert.IsNotNull(package, "无法定位 Moirai.Atropos 所属包，源码守卫无法解析文件路径。");
            return package.resolvedPath;
        }
    }
}
