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
using Moirai.Atropos.SourceGenerators;

namespace Moirai.Atropos.Roslyn.Probe;

/// <summary>
/// ServiceDependency MA2003（服务依赖环）自检 Probe：内存编译 + WithAnalyzers，逐场景断言诊断计数。 <br />
/// 框架桩源码自写（IService / ServiceBase / ServiceDependencyAttribute / ProviderHandlerHostAttribute / GameException 最小定义）， <br />
/// 同时跑既有 MA2001/MA2002 分析器，确认新增环校验没有让它们回归。
/// </summary>
internal static class Program
{
    private const string FrameworkSource = @"
namespace Moirai.Atropos
{
    public interface IService { }

    public abstract class ServiceBase : IService { }

    public class GameException : System.Exception
    {
        public GameException(string message) : base(message) { }
    }

    [System.AttributeUsage(System.AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class ServiceDependencyAttribute : System.Attribute
    {
        public System.Type[] DependencyTypes { get; }

        public ServiceDependencyAttribute(params System.Type[] dependencyTypes)
        {
            DependencyTypes = dependencyTypes ?? new System.Type[0];
        }
    }

    [System.AttributeUsage(System.AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
    public sealed class ProviderHandlerHostAttribute : System.Attribute
    {
        public System.Type HandlerType { get; }

        public System.Type DefaultHandlerType { get; }

        public ProviderHandlerHostAttribute(System.Type handlerType)
            : this(handlerType, null) { }

        public ProviderHandlerHostAttribute(System.Type handlerType, System.Type defaultHandlerType)
        {
            HandlerType = handlerType;
            DefaultHandlerType = defaultHandlerType;
        }
    }
}
";

    private static int Main()
    {
        var failures = new List<string>();

        CheckDescriptors(failures);

        var references = BuildReferences(failures);
        var scenarios = BuildScenarios();

        var totalMa2003 = 0;
        foreach (var scenario in scenarios)
        {
            var count = RunScenario(scenario, references, failures);
            totalMa2003 += count;
        }

        if (failures.Count > 0)
        {
            Console.Error.WriteLine("==== ServiceDependency.Probe 失败 ====");
            foreach (var failure in failures)
                Console.Error.WriteLine(" - " + failure);
            return 1;
        }

        Console.WriteLine("==== ServiceDependency.Probe 全部通过 ====");
        Console.WriteLine("场景数：" + scenarios.Count + "，MA2003 命中合计：" + totalMa2003);
        return 0;
    }

    private static void CheckDescriptors(List<string> failures)
    {
        var rule = ServiceDependencyGraphAnalyzer.CyclicServiceDependencyRule;

        Record(failures, rule.Id == "MA2003", "描述符 ID 应为 MA2003，实际 " + rule.Id);
        Record(failures, rule.Category == "Usage", "MA2003 category 应为 Usage，实际 " + rule.Category);
        Record(failures, rule.DefaultSeverity == DiagnosticSeverity.Warning,
            "MA2003 defaultSeverity 应为 Warning，实际 " + rule.DefaultSeverity);
        Record(failures, rule.IsEnabledByDefault, "MA2003 应默认启用");
        Record(failures, !rule.CustomTags.Contains(WellKnownDiagnosticTags.NotConfigurable),
            "MA2003 不应带 NotConfigurable（设置项会在多个后端间选择）");
        Record(failures, rule.Title.ToString().Contains("服务依赖存在循环"),
            "MA2003 title 应含「服务依赖存在循环」，实际 " + rule.Title);
        Record(failures, rule.MessageFormat.ToString().Contains("ServiceWorld.Initialize"),
            "MA2003 消息应说明 ServiceWorld.Initialize 会 fail-fast");

        var supported = new ServiceDependencyGraphAnalyzer().SupportedDiagnostics;
        Record(failures, supported.Length == 1 && supported[0].Id == "MA2003",
            "MA2003 分析器应只提供 1 条诊断，实际 " + string.Join(",", supported.Select(d => d.Id)));

        var existing = new ServiceDependencyAnalyzer().SupportedDiagnostics;
        Record(failures, existing.Any(d => d.Id == "MA2001") && existing.Any(d => d.Id == "MA2002"),
            "既有 MA2001/MA2002 描述符不应消失，实际 " + string.Join(",", existing.Select(d => d.Id)));
    }

    /// <summary>单场景：一次独立的内存编译，断言 MA2003/MA2001/MA2002 计数。</summary>
    private sealed class Scenario
    {
        public required string Name { get; init; }

        public required string Source { get; init; }

        public required int ExpectedMa2003 { get; init; }

        public int ExpectedMa2001 { get; init; }

        public bool Ma2001AtLeastOne { get; init; }

        public int ExpectedMa2002 { get; init; }

        public string? MessageContains { get; init; }
    }

    private static List<Scenario> BuildScenarios()
    {
        return new List<Scenario>
        {
            new Scenario
            {
                Name = "1-cycle-two-nodes",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    public interface IA { }
    public interface IB { }

    [ProviderHandlerHost(typeof(IA), typeof(A))]
    public static class AFacade { }

    [ProviderHandlerHost(typeof(IB), typeof(B))]
    public static class BFacade { }

    // A 提供 IA、B 提供 IB；A→IB、B→IA
    [ServiceDependency(typeof(IB))]
    public class A : ServiceBase, IA { }

    [ServiceDependency(typeof(IA))]
    public class B : ServiceBase, IB { }
}
",
                ExpectedMa2003 = 1,
                MessageContains = "A -> B -> A",
            },
            new Scenario
            {
                Name = "2-no-cycle",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    public interface IA { }
    public interface IB { }

    [ProviderHandlerHost(typeof(IB), typeof(B))]
    public static class BFacade { }

    [ServiceDependency(typeof(IB))]
    public class A : ServiceBase, IA { }

    public class B : ServiceBase, IB { }
}
",
                ExpectedMa2003 = 0,
            },
            new Scenario
            {
                Name = "3-self-dependency",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    public interface IA { }

    [ProviderHandlerHost(typeof(IA), typeof(A))]
    public static class AFacade { }

    [ServiceDependency(typeof(IA))]
    public class A : ServiceBase, IA { }
}
",
                ExpectedMa2003 = 1,
                MessageContains = "A -> A",
            },
            new Scenario
            {
                Name = "4-missing-provider",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    public interface IMissing { }

    [ServiceDependency(typeof(IMissing))]
    public class A : ServiceBase { }
}
",
                ExpectedMa2003 = 0,
                ExpectedMa2001 = 1,
            },
            new Scenario
            {
                Name = "5-two-disjoint-cycles",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    public interface IA { }
    public interface IB { }
    public interface IC { }
    public interface ID { }

    [ProviderHandlerHost(typeof(IA), typeof(A))]
    public static class AFacade { }

    [ProviderHandlerHost(typeof(IB), typeof(B))]
    public static class BFacade { }

    [ProviderHandlerHost(typeof(IC), typeof(C))]
    public static class CFacade { }

    [ProviderHandlerHost(typeof(ID), typeof(D))]
    public static class DFacade { }

    [ServiceDependency(typeof(IB))]
    public class A : ServiceBase, IA { }

    [ServiceDependency(typeof(IA))]
    public class B : ServiceBase, IB { }

    [ServiceDependency(typeof(ID))]
    public class C : ServiceBase, IC { }

    [ServiceDependency(typeof(IC))]
    public class D : ServiceBase, ID { }
}
",
                ExpectedMa2003 = 2,
            },
            new Scenario
            {
                Name = "6-abstract-base-declaration-only",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    public interface ICore { }
    public interface ILeft { }
    public interface IRight { }

    [ProviderHandlerHost(typeof(ICore), typeof(LeftService))]
    public static class CoreFacade { }

    [ProviderHandlerHost(typeof(ILeft), typeof(LeftService))]
    public static class LeftFacade { }

    [ProviderHandlerHost(typeof(IRight), typeof(RightService))]
    public static class RightFacade { }

    // 抽象基类声明依赖；两个具体派生类自己未声明 → 不是节点（Inherited = false 的声明-only 语义）
    [ServiceDependency(typeof(ILeft), typeof(IRight))]
    public abstract class BaseService : ServiceBase, ICore { }

    public class LeftService : BaseService, ILeft { }

    public class RightService : BaseService, IRight { }

    // 若把继承来的声明误当成本类型声明，Left/Right 会各自成环；此处应一条都不报
    [ServiceDependency(typeof(ICore))]
    public class CoreConsumer : ServiceBase { }
}
",
                ExpectedMa2003 = 0,
            },
            new Scenario
            {
                Name = "7-empty-dependency",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    [ServiceDependency]
    public class EmptyService : ServiceBase { }
}
",
                ExpectedMa2003 = 0,
                ExpectedMa2002 = 1,
            },
            new Scenario
            {
                Name = "8-abstract-provider-cycle",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    public interface IConsumer { }

    [ProviderHandlerHost(typeof(IConsumer), typeof(Consumer))]
    public static class ConsumerFacade { }

    // Consumer 依赖抽象基类：提供者取其「声明了依赖的非抽象派生类」LeftService
    [ServiceDependency(typeof(BaseService))]
    public class Consumer : ServiceBase, IConsumer { }

    [ServiceDependency(typeof(IConsumer))]
    public abstract class BaseService : ServiceBase { }

    [ServiceDependency(typeof(IConsumer))]
    public class LeftService : BaseService { }
}
",
                ExpectedMa2003 = 1,
            },
            new Scenario
            {
                Name = "9-non-service-class-dependency",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    public class PlainClass { }

    [ServiceDependency(typeof(PlainClass))]
    public class A : ServiceBase { }
}
",
                ExpectedMa2003 = 0,
                ExpectedMa2001 = 1,
            },
            new Scenario
            {
                Name = "10-multi-type-attribute",
                Source = @"
using Moirai.Atropos;

namespace Game
{
    public interface IA { }
    public interface IC { }

    [ProviderHandlerHost(typeof(IA), typeof(A))]
    public static class AFacade { }

    public class A : ServiceBase, IA { }

    // 单特性多类型：IA 合法、IC 非法 → MA2001 只报 IC，MA2003 不连边
    [ServiceDependency(typeof(IA), typeof(IC))]
    public class Consumer : ServiceBase { }
}
",
                ExpectedMa2003 = 0,
                ExpectedMa2001 = 1,
            },
        };
    }

    private static int RunScenario(Scenario scenario, List<MetadataReference> references, List<string> failures)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp9);

        var compilation = CSharpCompilation.Create(
            "Scenario_" + scenario.Name,
            new[]
            {
                SyntaxFactory.ParseSyntaxTree(FrameworkSource, parseOptions, path: "Framework.g.cs"),
                SyntaxFactory.ParseSyntaxTree(scenario.Source, parseOptions, path: "User.cs"),
            },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var compileErrors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();

        if (compileErrors.Count > 0)
        {
            failures.Add(scenario.Name + "：样例源码自身存在编译错误：\n"
                + string.Join("\n", compileErrors.Select(d => d.ToString())));
            return 0;
        }

        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(
            new ServiceDependencyAnalyzer(),
            new ServiceDependencyGraphAnalyzer());

        var diagnostics = compilation
            .WithAnalyzers(analyzers)
            .GetAllDiagnosticsAsync(CancellationToken.None).Result
            .Where(d => d.Id.StartsWith("MA", StringComparison.Ordinal))
            .ToList();

        var ma2003 = diagnostics.Where(d => d.Id == "MA2003").ToList();
        var ma2001 = diagnostics.Where(d => d.Id == "MA2001").ToList();
        var ma2002 = diagnostics.Where(d => d.Id == "MA2002").ToList();

        Record(failures, ma2003.Count == scenario.ExpectedMa2003,
            $"{scenario.Name}：MA2003 期望 {scenario.ExpectedMa2003} 条，实际 {ma2003.Count} 条"
            + (ma2003.Count == scenario.ExpectedMa2003
                ? ""
                : " → " + string.Join(" | ", ma2003.Select(d => d.GetMessage()))));

        if (scenario.Ma2001AtLeastOne)
        {
            Record(failures, ma2001.Count >= 1,
                $"{scenario.Name}：MA2001 期望至少 1 条，实际 {ma2001.Count} 条");
        }
        else
        {
            Record(failures, ma2001.Count == scenario.ExpectedMa2001,
                $"{scenario.Name}：MA2001 期望 {scenario.ExpectedMa2001} 条，实际 {ma2001.Count} 条"
                + (ma2001.Count == scenario.ExpectedMa2001
                    ? ""
                    : " → " + string.Join(" | ", ma2001.Select(d => d.GetMessage()))));
        }

        Record(failures, ma2002.Count == scenario.ExpectedMa2002,
            $"{scenario.Name}：MA2002 期望 {scenario.ExpectedMa2002} 条，实际 {ma2002.Count} 条");

        if (scenario.MessageContains != null)
        {
            Record(failures, ma2003.Any(d => d.GetMessage().Contains(scenario.MessageContains)),
                $"{scenario.Name}：MA2003 消息应包含「{scenario.MessageContains}」，实际 "
                + string.Join(" | ", ma2003.Select(d => d.GetMessage())));
        }

        foreach (var diagnostic in ma2003)
        {
            Record(failures, diagnostic.Location.IsInSource,
                scenario.Name + "：MA2003 应落在 [ServiceDependency] 的语法位置，实际 " + diagnostic.Location);
        }

        Console.WriteLine($"[PASS] {scenario.Name}: MA2003={ma2003.Count} MA2001={ma2001.Count} MA2002={ma2002.Count}");
        return ma2003.Count;
    }

    private static void Record(List<string> failures, bool pass, string detail)
    {
        if (!pass)
            failures.Add(detail);
    }

    private static List<MetadataReference> BuildReferences(List<string> failures)
    {
        var references = new List<MetadataReference>();
        var runtimeDir = RuntimeEnvironment.GetRuntimeDirectory();

        foreach (var name in new[] { "System.Private.CoreLib.dll", "System.Runtime.dll", "System.Collections.dll" })
        {
            var path = Path.Combine(runtimeDir, name);
            if (File.Exists(path))
                references.Add(MetadataReference.CreateFromFile(path));
            else
                failures.Add("缺少引用程序集：" + path);
        }

        return references;
    }
}
