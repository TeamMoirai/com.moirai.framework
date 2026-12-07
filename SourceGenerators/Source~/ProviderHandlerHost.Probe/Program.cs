using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Moirai.Atropos.SourceGenerators.Probe;

/// <summary>
/// ProviderHandlerHost 发射形状自检：服务契约读面只认 AppServiceCache（缓存 → 懒装配 → WarmHandler 注册即绑定）、
/// 类契约仍走直驱槽位、初始化监视器唯一、MA1005 复用为静态门面收口。
/// </summary>
/// <remarks>
/// 通过标准：全部断言为真且进程退出码 0。断言含正反两面——把静态槽（s_Handler）、清槽登记或第二把锁
/// 重新引回服务路径，都会在此判红，不等 Unity 编译。
/// </remarks>
internal static class Program
{
    private const string CacheRef = "AppServiceCache<global::Moirai.Atropos.IAudioService>";
    private const string RequireHandlerDecl = "private static global::Moirai.Atropos.IAudioService RequireHandler()";
    private const string LazyAssembleDecl = "private static global::Moirai.Atropos.IAudioService LazyAssemble()";
    private const string WarmHandlerDecl = "internal static void WarmHandler()";
    private const string AssembleGate = "EnsureFacadeAssemblyAllowed(";
    private const string UseHandlerSeam = "GameServices.SetAppServiceForTests(typeof(global::Moirai.Atropos.IAudioService), next)";
    private const string InvalidateSeam = "InvalidateIf(handler)";
    private const string SharedLock = "global::Moirai.Atropos.HandlerBase.InitializationLock";
    private const string LegacyLock = "global::Moirai.Atropos.FrameworkHandler.s_InitializationLock";
    private const string RegisterCall = "GameServices.RegisterService(";
    private const string UnregisterCall = "GameServices.UnregisterHandler(";
    private const string InitCall = "Internal_Init();";
    private const string ShutdownCall = "Internal_Shutdown();";
    private const string BackendGuardCall = "RequireServiceBackend(";
    private const string BackendGuardThrow = "backend must derive from ServiceBase, got ";
    private const string UnreadyWarning = "Facade unready read";
    private const string InterlockedSeam = "Interlocked.Exchange(ref s_Handler, next)";

    /// <summary>契约桩：只提供分析器与契约校验要绑定的类型与特性，不含生成产物。</summary>
    private const string ContractStubSource = @"
using System;

namespace Moirai.Atropos
{
    public class ProviderHandlerHostAttribute : Attribute
    {
        public ProviderHandlerHostAttribute(Type handlerType) { }
        public ProviderHandlerHostAttribute(Type handlerType, Type defaultHandlerType) { }
    }

    public abstract class HandlerBase { }
    public abstract class FrameworkHandler : HandlerBase { }
    public interface IService { }
    public abstract class ServiceBase : HandlerBase, IService { }

    public interface IProbeService { }
    public sealed class ProbeServiceBackend : ServiceBase, IProbeService { }
    public sealed class ProbeLegacyBackend : FrameworkHandler, IProbeService { }
    public sealed class ProbeUtilityBackend : FrameworkHandler { }
    public sealed class ProbeServiceSettings { }

    /// <summary>
    /// 文档引用门面：<see cref=""ProbeServiceSettings"" /> 只出现在文档注释与豁免面（工厂体）。
    /// </summary>
    [ProviderHandlerHost(typeof(IProbeService), typeof(ProbeServiceBackend))]
    public static partial class ProbeDocFacadeService
    {
        /// <remarks>工厂体按设计豁免：<see cref=""ProbeServiceSettings"" />。</remarks>
        private static IProbeService GetHandlerFromSettings()
        {
            _ = new ProbeServiceSettings();
            return null;
        }
    }

    /// <summary>
    /// 违规门面：普通成员里引用具体 Settings 类型。
    /// </summary>
    [ProviderHandlerHost(typeof(IProbeService), typeof(ProbeServiceBackend))]
    public static partial class ProbeLeakyService
    {
        public static object Leak() => new ProbeServiceSettings();
    }

    public interface IProbeBoundService { }
    public sealed class ProbeBoundService : IProbeBoundService { }

    public sealed class ProbeRogueService { }

    public static class ProbeOrphanService { }

    [ProviderHandlerHost(typeof(IProbeService), typeof(ProbeLegacyBackend))]
    public static partial class LegacyHost { }

    [ProviderHandlerHost(typeof(IProbeService), typeof(ProbeServiceBackend))]
    public static partial class ServiceHost { }

    [ProviderHandlerHost(typeof(FrameworkHandler), typeof(ProbeUtilityBackend))]
    public static partial class UtilityHost { }
}
";

    public static int Main()
    {
        var failures = new List<string>();

        var serviceText = ProviderHandlerHostGenerator.GenerateCodeForTesting(ServiceHostInfo);
        var utilityText = ProviderHandlerHostGenerator.GenerateCodeForTesting(UtilityHostInfo);

        // —— 服务契约：读面只认缓存，无静态槽、无锁、无直驱生命周期 ——
        Record(failures, Count(serviceText, CacheRef) == 7,
            "服务宿主读面应恰有 7 处缓存引用（IsValid/RequireHandler/Handler/LazyAssemble 重读/preBound/Peek/Invalidate），实际 "
            + Count(serviceText, CacheRef) + " 处");
        Record(failures, Count(serviceText, "s_Handler") == 0,
            "服务宿主不得再发射静态槽 s_Handler");
        Record(failures, Count(serviceText, "s_InitializingHandler") == 0,
            "服务宿主不得再发射初始化在途标志（重入安全由注册即绑定保证）");
        Record(failures, Count(serviceText, SharedLock) == 0 && Count(serviceText, LegacyLock) == 0,
            "服务宿主不得引用任何初始化锁（读面无锁）");
        Record(failures, Count(serviceText, InitCall) == 0 && Count(serviceText, ShutdownCall) == 0,
            "服务契约宿主不得再发射直驱生命周期调用");
        Record(failures, Count(serviceText, "AssignHandler") == 0,
            "服务宿主不得再发射 AssignHandler（替换走 Internal_UseHandler → SetAppServiceForTests）");
        Record(failures, Count(serviceText, "ResetGeneratedStatics") == 0,
            "服务宿主不得再发射编辑器静态清空钩子（缓存随世界引用与版本失效）");
        Record(failures, Count(serviceText, UnreadyWarning) == 0,
            "服务宿主不得再发射未就绪读告警（缓存读面静默降级）");
        Record(failures, Count(serviceText, "set =>") == 0,
            "服务宿主 Handler 只读，不得发射 setter");

        // —— 服务契约：缓存 → 懒装配 → WarmHandler（注册即绑定）唯一装配路径 ——
        Record(failures, Count(serviceText, RequireHandlerDecl) == 1,
            "RequireHandler 应只发射一份，实际 " + Count(serviceText, RequireHandlerDecl) + " 处");
        Record(failures, Count(serviceText, LazyAssembleDecl) == 1
                && Count(serviceText, "?? LazyAssemble();") == 2,
            "LazyAssemble 应一份定义 + RequireHandler/Handler 两处 ?? 调用，实际 "
            + Count(serviceText, LazyAssembleDecl) + "/" + Count(serviceText, "?? LazyAssemble();"));
        Record(failures, Count(serviceText, WarmHandlerDecl) == 1,
            "WarmHandler 预热入口应只发射一份，实际 " + Count(serviceText, WarmHandlerDecl) + " 处");
        Record(failures, Count(serviceText, AssembleGate) == 1
                && serviceText.Contains("EnsureFacadeAssemblyAllowed(\"AudioService\")", StringComparison.Ordinal),
            "懒装配必须先过 EnsureFacadeAssemblyAllowed 闸（带宿主名）");
        Record(failures, Count(serviceText, RegisterCall) == 1 && Count(serviceText, UnregisterCall) == 0,
            "服务宿主应恰 1 处容器注册（绑定即注册）且无生成侧注销，实际 "
            + Count(serviceText, RegisterCall) + "/" + Count(serviceText, UnregisterCall));
        Record(failures, Count(serviceText, BackendGuardCall) == 2
                && serviceText.Contains(BackendGuardThrow, StringComparison.Ordinal),
            "服务基座守卫应 1 定义 + 1 调用且带宿主名与契约名判错，实际 "
            + Count(serviceText, BackendGuardCall) + " 处");
        Record(failures, Count(serviceText, "CreateDefaultHandler();") == 1
                && Count(serviceText, "GetHandlerFromSettings();") == 1,
            "WarmHandler 装配体应 settings 优先、默认工厂兜底（各恰 1 处调用），实际 "
            + Count(serviceText, "GetHandlerFromSettings();") + "/" + Count(serviceText, "CreateDefaultHandler();"));
        Record(failures, Ordered(serviceText, RequireHandlerDecl, LazyAssembleDecl, WarmHandlerDecl),
            "发射次序必须是：RequireHandler → LazyAssemble → WarmHandler");
        Record(failures, Ordered(serviceText, AssembleGate, "WarmHandler();", "var assembled =", "lazy assembly did not register"),
            "LazyAssemble 次序必须是：过闸 → WarmHandler → 重读缓存 → 落空抛错");
        Record(failures, Ordered(serviceText, "var created = GetHandlerFromSettings();", "var preBound =",
                "created = CreateDefaultHandler();", "RequireServiceBackend(created)", RegisterCall),
            "WarmHandler 次序必须是：读 settings → 防重入 → 兜底工厂 → 基座守卫 → 注册进容器");

        // —— 服务契约：测试接缝与失效钩子委托内核 ——
        Record(failures, Count(serviceText, UseHandlerSeam) == 1,
            "Internal_UseHandler 必须委托 GameServices.SetAppServiceForTests（默认世界 App 单契约替换）");
        Record(failures, Count(serviceText, InvalidateSeam) == 1,
            "InvalidateHandler 必须委托 AppServiceCache.InvalidateIf（定点失效）");
        Record(failures, Count(serviceText, "internal static global::Moirai.Atropos.IAudioService Internal_PeekHandler()") == 1,
            "Internal_PeekHandler 只读缓存入口应发射一份");

        // —— 类契约：直驱生命周期保持原样，不进容器也不走缓存 ——
        Record(failures, Count(utilityText, InitCall) == 2 && Count(utilityText, ShutdownCall) == 1,
            "类契约宿主应为 2 次直驱装配 + 1 次直驱关停，实际 "
            + Count(utilityText, InitCall) + "/" + Count(utilityText, ShutdownCall));
        Record(failures, Count(utilityText, SharedLock) == 2 && Count(utilityText, LegacyLock) == 0,
            "类契约宿主应引用 HandlerBase.InitializationLock 两次（共享可重入锁），实际 "
            + Count(utilityText, SharedLock) + " 处");
        Record(failures, Count(utilityText, RegisterCall) == 0 && Count(utilityText, BackendGuardCall) == 0,
            "类契约（工具宿主）不进容器，也不发射服务基座守卫");
        Record(failures, Count(utilityText, "WarmHandler") == 0 && Count(utilityText, "AppServiceCache") == 0,
            "类契约宿主不发射 WarmHandler 预热，也不走 AppServiceCache 缓存");
        Record(failures, Count(utilityText, InterlockedSeam) == 1,
            "类契约 Internal_UseHandler 保持纯槽位交换（Interlocked.Exchange）");
        Record(failures, Count(utilityText, UnreadyWarning) == 1,
            "类契约保留未就绪读一次性告警（开发期降级诊断）");

        // —— 发射文本必须语法可解析：产物由字符串拼装，括号平衡不靠肉眼 ——
        Record(failures, SyntaxClean(serviceText), "服务宿主发射文本语法不合法：" + SyntaxErrors(serviceText));
        Record(failures, SyntaxClean(utilityText), "类契约宿主发射文本语法不合法：" + SyntaxErrors(utilityText));

        // —— MA1005 复用为静态门面收口 + 接口契约的 FrameworkHandler 派生改判非法 ——
        var analyzerIds = new ProviderHandlerHostAnalyzer().SupportedDiagnostics
            .Select(d => d.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
        Record(failures, analyzerIds.Count == 6 && analyzerIds.Contains("MA1005", StringComparer.Ordinal) && analyzerIds.Contains("MA1006", StringComparer.Ordinal),
            "分析器支持集应为 MA1001–MA1005（MA1005 复用为门面收口），实际：" + string.Join(",", analyzerIds));

        var stubFailures = new List<string>();
        var compilation = BuildContractCompilation(stubFailures);
        failures.AddRange(stubFailures);
        if (compilation != null)
        {
            CheckContractRules(failures, compilation);
            CheckReportedDiagnostics(failures, compilation);
        }

        if (failures.Count > 0)
        {
            Console.Error.WriteLine("==== ProviderHandlerHost.Probe 失败 ====");
            foreach (var failure in failures) Console.Error.WriteLine(" - " + failure);
            return 1;
        }

        Console.WriteLine("==== ProviderHandlerHost.Probe 全部通过 ====");
        Console.WriteLine("服务宿主：缓存引用=" + Count(serviceText, CacheRef)
            + "，注册/注销=" + Count(serviceText, RegisterCall) + "/" + Count(serviceText, UnregisterCall)
            + "，WarmHandler/LazyAssemble=" + Count(serviceText, WarmHandlerDecl) + "/" + Count(serviceText, LazyAssembleDecl)
            + "，静态槽=" + Count(serviceText, "s_Handler") + "，共享锁引用=" + Count(serviceText, SharedLock));
        Console.WriteLine("类契约宿主：直驱装配/关停=" + Count(utilityText, InitCall) + "/" + Count(utilityText, ShutdownCall)
            + "，共享锁引用=" + Count(utilityText, SharedLock)
            + "，Interlocked 接缝=" + Count(utilityText, InterlockedSeam));
        Console.WriteLine("分析器支持集：" + string.Join(",", analyzerIds) + "（MA1005 复用为静态门面收口）");
        Console.WriteLine("—— 服务契约装配段实发文本（WarmHandler 体）——");
        Console.WriteLine(Between(serviceText, WarmHandlerDecl, "        /// <summary>").TrimEnd());
        Console.WriteLine("—— 服务契约测试接缝实发文本 ——");
        Console.WriteLine(Between(serviceText, "internal static global::Moirai.Atropos.IAudioService Internal_UseHandler", ");").TrimEnd());
        return 0;
    }

    /// <summary>服务契约宿主的合成输入（settings 优先 + 声明默认兜底的量产形状）。</summary>
    private static ProviderHandlerHostGenerator.ProviderHandlerHostInfo ServiceHostInfo { get; } =
        new("AudioService", "Moirai.Atropos", "IAudioService", "global::Moirai.Atropos.IAudioService",
            isServiceContract: true, hasUserCreateDefaultHandler: false,
            declaredDefaultFqn: "global::Moirai.Atropos.UnityAudioHandler",
            hasGetHandlerFromSettings: true, isStatic: true);

    /// <summary>类契约工具宿主的合成输入（直驱生命周期的 Utility 族形状）。</summary>
    private static ProviderHandlerHostGenerator.ProviderHandlerHostInfo UtilityHostInfo { get; } =
        new("LogUtility", "Moirai.Atropos", "LogHandler", "global::Moirai.Atropos.LogHandler",
            isServiceContract: false, hasUserCreateDefaultHandler: false,
            declaredDefaultFqn: "global::Moirai.Atropos.DefaultLogHandler",
            hasGetHandlerFromSettings: true, isStatic: true);

    /// <summary>
    /// 默认声明的合法性判据：接口契约只认 ServiceBase 派生，类契约只认 FrameworkHandler 派生。
    /// </summary>
    private static void CheckContractRules(List<string> failures, CSharpCompilation compilation)
    {
        var contract = compilation.GetTypeByMetadataName("Moirai.Atropos.IProbeService")!;
        var utilityContract = compilation.GetTypeByMetadataName("Moirai.Atropos.FrameworkHandler")!;
        var serviceBackend = compilation.GetTypeByMetadataName("Moirai.Atropos.ProbeServiceBackend")!;
        var legacyBackend = compilation.GetTypeByMetadataName("Moirai.Atropos.ProbeLegacyBackend")!;
        var utilityBackend = compilation.GetTypeByMetadataName("Moirai.Atropos.ProbeUtilityBackend")!;

        var legacyAccepted = HandlerContract.IsValidDefaultHandler(
            legacyBackend, contract, true, out var legacyReasons);
        Record(failures, !legacyAccepted, "接口契约 + FrameworkHandler 派生须判非法（MA1005 放行已退役）");
        Record(failures, legacyReasons.Contains("ServiceBase", StringComparison.Ordinal),
            "非法理由须指向 ServiceBase，实际：" + legacyReasons);

        var serviceAccepted = HandlerContract.IsValidDefaultHandler(
            serviceBackend, contract, true, out var serviceReasons);
        Record(failures, serviceAccepted, "接口契约 + ServiceBase 派生须判合法，理由：" + serviceReasons);

        var utilityAccepted = HandlerContract.IsValidDefaultHandler(
            utilityBackend, utilityContract, true, out var utilityReasons);
        Record(failures, utilityAccepted, "类契约 + FrameworkHandler 派生须判合法，理由：" + utilityReasons);
    }

    /// <summary>
    /// 合法的服务/工具宿主声明不得带出任何诊断；MA1005 只打门面普通成员里的具体类型引用。
    /// </summary>
    private static void CheckReportedDiagnostics(List<string> failures, CSharpCompilation compilation)
    {
        var diagnostics = compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new ProviderHandlerHostAnalyzer()))
            .GetAllDiagnosticsAsync(CancellationToken.None).Result
            .Where(d => d.Id.StartsWith("MA", StringComparison.Ordinal))
            .ToList();
        var reported = string.Join(",", diagnostics.Select(d =>
            d.Id + "@L" + d.Location.GetLineSpan().StartLinePosition.Line));

        Record(failures, diagnostics.Count == 4 && diagnostics.Count(d => d.Id == "MA1003") == 1,
            "只应由 MA1003（过渡形态）与 MA1005（门面代码引用）判红且无其它诊断，实际：" + reported);

        // —— MA1005 射程：XML 文档 cref 与工厂体不是代码依赖，不得上报 ——
        var facadeRuleHits = diagnostics.Where(d => d.Id == "MA1005").ToList();
        Record(failures, facadeRuleHits.Count == 1
                && facadeRuleHits[0].Location.GetLineSpan().StartLinePosition.Line == LeakLine,
            "MA1005 应只对门面普通成员里的具体类型引用上报一次（文档 cref / 特性参数 / 工厂体豁免），实际：" + reported);
    }

    /// <summary>违规门面里具体类型引用所在行（0 基，与 <c>GetLineSpan</c> 同口径）。</summary>
    private static int LeakLine => Array.FindIndex(
        ContractStubSource.Split('\n'),
        line => line.Contains("public static object Leak()", StringComparison.Ordinal));

    private static CSharpCompilation? BuildContractCompilation(List<string> failures)
    {
        var references = new List<MetadataReference>();
        var runtimeDir = RuntimeEnvironment.GetRuntimeDirectory();
        foreach (var name in new[]
                 { "System.Private.CoreLib.dll", "System.Runtime.dll", "netstandard.dll", "System.Collections.dll" })
        {
            var path = Path.Combine(runtimeDir, name);
            if (File.Exists(path)) references.Add(MetadataReference.CreateFromFile(path));
            else failures.Add("缺少引用程序集：" + path);
        }

        var compilation = CSharpCompilation.Create(
            "ProviderHandlerHostContractStub",
            new[] { SyntaxFactory.ParseSyntaxTree(ContractStubSource) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (errors.Count > 0)
        {
            failures.Add("契约桩自身存在编译错误：\n" + string.Join("\n", errors.Select(d => d.ToString())));
            return null;
        }

        return compilation;
    }

    /// <summary>
    /// 取两个标记之间的发射文本片段；起点缺失时返回空串，让调用方的计数断言判红。
    /// </summary>
    private static string Between(string text, string startMarker, string endMarker)
    {
        var start = text.IndexOf(startMarker, StringComparison.Ordinal);
        if (start < 0) return string.Empty;

        var end = text.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
        return end < 0 ? text.Substring(start) : text.Substring(start, end - start);
    }

    private static int Count(string text, string needle)
    {
        var count = 0;
        var index = text.IndexOf(needle, StringComparison.Ordinal);
        while (index >= 0)
        {
            count++;
            index = text.IndexOf(needle, index + needle.Length, StringComparison.Ordinal);
        }

        return count;
    }

    private static bool Ordered(string text, params string[] needles)
    {
        var previous = -1;
        foreach (var needle in needles)
        {
            var current = text.IndexOf(needle, StringComparison.Ordinal);
            if (current <= previous) return false;
            previous = current;
        }

        return true;
    }

    private static bool SyntaxClean(string text) => SyntaxErrors(text).Length == 0;

    private static string SyntaxErrors(string text)
    {
        return string.Join(" | ", CSharpSyntaxTree.ParseText(text).GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.Location.GetLineSpan().StartLinePosition.Line + ":" + d.GetMessage()));
    }

    private static void Record(List<string> failures, bool pass, string detail)
    {
        if (!pass) failures.Add(detail);
    }
}
