using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Moirai.Atropos.SourceGenerators;

namespace Moirai.HotPath.Roslyn.Probe;

/// <summary>
/// HotPathAnalyzer 自检 Probe：以内存编译验证 MA6000（值类型装箱）、MA6001（匿名函数）、MA6002（转发方法缺显式内联）的触发面与排除面。
/// 通过标准：每个用例的诊断计数精确匹配、诊断落点为方法标识符（可选）、描述符属性符合约定。
/// </summary>
internal static class Program
{
    /// <summary>框架侧最小桩：只保留分析器判定所需的名字与继承关系。</summary>
    private const string FrameworkSource = @"
using System;

namespace Moirai.Atropos
{
    public interface IService { void OnInit(); }

    public abstract class HandlerBase { }

    public abstract class ServiceBase : HandlerBase, IService
    {
        public virtual void OnInit() { }
    }

    public abstract class ServiceMono<TScope> : IService where TScope : class, new()
    {
        public virtual void OnInit() { }
    }
}
";

    /// <summary>UniTask 最小桩（含 async 方法构建器），供 async 转发用例编译。</summary>
    private const string UniTaskSource = @"
namespace Cysharp.Threading.Tasks
{
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(UniTaskMethodBuilder))]
    public struct UniTask
    {
        public System.Runtime.CompilerServices.TaskAwaiter GetAwaiter()
            => System.Threading.Tasks.Task.CompletedTask.GetAwaiter();
    }

    public struct UniTaskMethodBuilder
    {
        public static UniTaskMethodBuilder Create() => default;

        public void Start<TStateMachine>(ref TStateMachine stateMachine)
            where TStateMachine : System.Runtime.CompilerServices.IAsyncStateMachine
            => stateMachine.MoveNext();

        public void SetStateMachine(System.Runtime.CompilerServices.IAsyncStateMachine stateMachine) { }

        public void SetResult() { }

        public void SetException(System.Exception exception) { }

        public UniTask Task => default;

        public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : System.Runtime.CompilerServices.INotifyCompletion
            where TStateMachine : System.Runtime.CompilerServices.IAsyncStateMachine { }

        public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : System.Runtime.CompilerServices.ICriticalNotifyCompletion
            where TStateMachine : System.Runtime.CompilerServices.IAsyncStateMachine { }
    }
}
";

    /// <summary>每个用例共用的被转发目标与接口。</summary>
    private const string HelpersSource = @"
namespace Game
{
    public class Target
    {
        public int Value { get; set; }
        public void M() { }
        public int Compute() => 0;
        public int? TryCompute() => 0;
        public Cysharp.Threading.Tasks.UniTask ComputeAsync() => default;
    }

    public class Other
    {
        public int Value { get; set; }
        public void M() { }
    }

    public static class Handler
    {
        public static void M() { }
    }

    public interface IThing { void M(); }

    public interface IFoo { int M(); }

    public sealed class Thing : IThing
    {
        public void M() { }
    }
}
";

    private static readonly List<string> Failures = new List<string>();

    private static int s_CaseCount;

    public static int Main()
    {
        CheckDescriptor();
        CheckHotPathDescriptors();

        // —— 任务书要求的 8 条 ——
        Check(1, "门面静态类转发（*Service static）", Expect.Hit("X"), @"
using Moirai.Atropos;

namespace Game
{
    public static class PumpService
    {
        public static void X() => Handler.M();
    }
}
");

        Check(2, "已标 AggressiveInlining", Expect.None(), @"
using System.Runtime.CompilerServices;
using Moirai.Atropos;

namespace Game
{
    public static class PumpInlinedService
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void X() => Handler.M();
    }
}
");

        Check(3, "带逻辑的块体（两条语句）", Expect.None(), @"
using Moirai.Atropos;

namespace Game
{
    public class LogicService : ServiceBase
    {
        private int _count;

        public void Tick()
        {
            _count++;
            Handler.M();
        }
    }
}
");

        Check(4, "字段赋值 Status = X", Expect.None(), @"
using Moirai.Atropos;

namespace Game
{
    public class StatusService : ServiceBase
    {
        private int _status;

        public int Status
        {
            get => _status;
            set => _status = value;
        }

        public void SetStatus(int value) => Status = value;
    }
}
");

        Check(5, "async UniTask 转发", Expect.None(), @"
using Cysharp.Threading.Tasks;
using Moirai.Atropos;

namespace Game
{
    public class AsyncService : ServiceBase
    {
        private readonly Target _target = new Target();

#pragma warning disable CS1998
        public async UniTask ForwardAsync() => _target.ComputeAsync();
#pragma warning restore CS1998
    }
}
");

        Check(6, "Unity 消息 Update", Expect.None(), @"
using Moirai.Atropos;

namespace Game
{
    public class UnityMessageService : ServiceBase
    {
        private void Pump() { }

        public void Update() => Pump();
    }
}
");

        Check(7, "普通 POCO 里的转发", Expect.None(), @"
namespace Game
{
    public class PlainPoco
    {
        private readonly Target _target = new Target();

        public void Forward() => _target.M();
    }
}
");

        Check(8, "普通类型里的显式接口实现", Expect.Hit("M"), @"
namespace Game
{
    public class ExplicitImpl : IFoo
    {
        private readonly Target _x = new Target();

        int IFoo.M() => _x.Compute();
    }
}
");

        // —— 触发形态与排除项的补充覆盖 ——
        Check(9, "?. 调用 + ?? 兜底", Expect.Hit("Try"), @"
using Moirai.Atropos;

namespace Game
{
    public class NullableService : ServiceBase
    {
        private readonly Target _target = new Target();

        public int Try() => _target?.TryCompute() ?? 0;
    }
}
");

        Check(10, "三元两臂都是转发", Expect.Hit("Run"), @"
using Moirai.Atropos;

namespace Game
{
    public class BranchService : ServiceBase
    {
        private readonly Target _a = new Target();
        private readonly Target _b = new Target();
        private bool _flag;

        public bool Flag
        {
            get => _flag;
            set => _flag = value;
        }

        public int Run() => Flag ? _a.Compute() : _b.Compute();
    }
}
");

        Check(11, "强转包装的转发调用", Expect.Hit("Run"), @"
using Moirai.Atropos;

namespace Game
{
    public class CastService : ServiceBase
    {
        private readonly object _boxed = new Thing();

        public void Run() => ((IThing)_boxed).M();
    }
}
");

        Check(12, "单语句 return 块体 + ?? 兜底", Expect.Hit("Try"), @"
using Moirai.Atropos;

namespace Game
{
    public class BlockReturnService : ServiceBase
    {
        private readonly Target _target = new Target();

        public int Try()
        {
            return _target?.TryCompute() ?? 0;
        }
    }
}
");

        Check(13, "实例成员读（属性声明不参与）", Expect.Hit("Read"), @"
using Moirai.Atropos;

namespace Game
{
    public class MemberReadService : ServiceBase
    {
        private readonly Other _other = new Other();

        public int Value => _other.Value;

        public int Read() => _other.Value;
    }
}
");

        Check(14, "自有字段读（return Status）", Expect.None(), @"
using Moirai.Atropos;

namespace Game
{
    public class OwnStateService : ServiceBase
    {
        private int _status;

        public int Read() => _status;
    }
}
");

        Check(15, "new 创建", Expect.None(), @"
using Moirai.Atropos;

namespace Game
{
    public class CreationService : ServiceBase
    {
        public Target Create() => new Target();
    }
}
");

        Check(16, "HandlerBase 派生类型（作用域不靠标注）", Expect.Hit("Forward"), @"
using Moirai.Atropos;

namespace Game
{
    public class LoopType : HandlerBase
    {
        private readonly Target _target = new Target();

        public void Forward() => _target.M();
    }
}
");

        Check(17, "ServiceMono<T> 派生类型", Expect.Hit("Forward"), @"
using Moirai.Atropos;

namespace Game
{
    public sealed class Scope { }

    public class MonoService : ServiceMono<Scope>
    {
        private readonly Target _target = new Target();

        public void Forward() => _target.M();
    }
}
");

        Check(18, "IService 实现", Expect.Hit("OnInit"), @"
using Moirai.Atropos;

namespace Game
{
    public class ContractImpl : IService
    {
        private readonly Target _target = new Target();

        public void OnInit() => _target.M();
    }
}
");

        Check(19, "非本包程序集（其他包同形门面不参与）", Expect.None(), @"
using Game;
using Moirai.Atropos;

namespace Other.Package
{
    public static class WidgetService
    {
        public static void X() => Handler.M();
    }
}
", assemblyName: "Other.Package");

        Check(20, "本包测试程序集不参与", Expect.None(), @"
using Moirai.Atropos;

namespace Game
{
    public static class PumpService
    {
        public static void X() => Handler.M();
    }
}
", assemblyName: "Moirai.Atropos.Tests.EditorMode");

        // —— MA6000 值类型装箱 ——
        Check(21, "enum 实参 → System.Enum 形参（装箱）", Expect.Hit("EKey.A"), @"
using Moirai.Atropos;

namespace Game
{
    public enum EKey { A, B }

    public static class ParameterSink
    {
        public static void Add(System.Enum key, object value) { }
    }

    public class KeyService : ServiceBase
    {
        public void Configure() => ParameterSink.Add(EKey.A, null);
    }
}
", new HotPathAnalyzer(), "MA6000");

        Check(22, "int 实参 → object 形参（装箱）", Expect.Hit("42"), @"
using Moirai.Atropos;

namespace Game
{
    public static class ObjectSink
    {
        public static void Take(object value) { }
    }

    public class BoxService : ServiceBase
    {
        public void Write() => ObjectSink.Take(42);
    }
}
", new HotPathAnalyzer(), "MA6000");

        Check(23, "int 实参 → 接口形参（装箱）", Expect.Hit("42"), @"
using Moirai.Atropos;

namespace Game
{
    public static class ComparableSink
    {
        public static void Take(System.IComparable value) { }
    }

    public class InterfaceBoxService : ServiceBase
    {
        public void Write() => ComparableSink.Take(42);
    }
}
", new HotPathAnalyzer(), "MA6000");

        Check(24, "泛型类型参数 → object（不报）", Expect.None(), @"
using Moirai.Atropos;

namespace Game
{
    public static class ObjectSink
    {
        public static void Take(object value) { }
    }

    public class GenericBoxService<T> : ServiceBase where T : struct
    {
        public void Write(T value) => ObjectSink.Take(value);
    }
}
", new HotPathAnalyzer(), "MA6000");

        Check(25, "引用类型实参 → object（不装箱）", Expect.None(), @"
using Moirai.Atropos;

namespace Game
{
    public static class ObjectSink
    {
        public static void Take(object value) { }
    }

    public class RefBoxService : ServiceBase
    {
        public void Write(string value) => ObjectSink.Take(value);
    }
}
", new HotPathAnalyzer(), "MA6000");

        Check(26, "非宿主类型里的装箱", Expect.None(), @"
namespace Game
{
    public static class ObjectSink
    {
        public static void Take(object value) { }
    }

    public class PlainBox
    {
        public void Write() => ObjectSink.Take(42);
    }
}
", new HotPathAnalyzer(), "MA6000");

        // —— MA6001 匿名函数 ——
        Check(27, "宿主方法内的 lambda", Expect.HitCount(1), @"
using Moirai.Atropos;

namespace Game
{
    public class LambdaService : ServiceBase
    {
        public void Run()
        {
            System.Action action = () => { };
            action();
        }
    }
}
", new HotPathAnalyzer(), "MA6001");

        Check(28, "非宿主类型里的 lambda", Expect.None(), @"
namespace Game
{
    public class PlainLambda
    {
        public void Run()
        {
            System.Action action = () => { };
            action();
        }
    }
}
", new HotPathAnalyzer(), "MA6001");

        Check(29, "捕获变量的闭包", Expect.HitCount(1), @"
using Moirai.Atropos;

namespace Game
{
    public class ClosureService : ServiceBase
    {
        public void Run(int seed)
        {
            System.Action action = () => { int copy = seed; };
            action();
        }
    }
}
", new HotPathAnalyzer(), "MA6001");

        return Report();
    }

    private static void CheckDescriptor()
    {
        var descriptor = ForwardingInliningAnalyzer.ForwardingWithoutInliningRule;
        var analyzer = new ForwardingInliningAnalyzer();

        Record(descriptor.Id == "MA6002", "ID 期望 MA6002，实际 " + descriptor.Id);
        Record(descriptor.Category == "Performance", "category 期望 Performance，实际 " + descriptor.Category);
        Record(descriptor.DefaultSeverity == DiagnosticSeverity.Warning,
            "defaultSeverity 期望 Warning，实际 " + descriptor.DefaultSeverity);
        Record(descriptor.IsEnabledByDefault, "isEnabledByDefault 期望 true");
        Record(!(descriptor.CustomTags ?? ImmutableArray<string>.Empty).Contains(WellKnownDiagnosticTags.NotConfigurable),
            "MA6002 不应带 NotConfigurable");
        var messageFormat = descriptor.MessageFormat.ToString();
        Record(messageFormat.Contains("{0}") && messageFormat.Contains("{1}"),
            "messageFormat 应同时占位方法名与目标成员");
        Record(analyzer.SupportedDiagnostics.Length == 1,
            "SupportedDiagnostics 只应暴露 MA6002，实际 " + analyzer.SupportedDiagnostics.Length);
    }

    private static void CheckHotPathDescriptors()
    {
        var analyzer = new HotPathAnalyzer();

        Record(analyzer.SupportedDiagnostics.Length == 2,
            "HotPathAnalyzer 只应暴露 MA6000/MA6001，实际 " + analyzer.SupportedDiagnostics.Length);

        CheckHotPathDescriptor(HotPathAnalyzer.BoxingRule, "MA6000", 3);
        CheckHotPathDescriptor(HotPathAnalyzer.AnonymousFunctionRule, "MA6001", 1);
    }

    private static void CheckHotPathDescriptor(DiagnosticDescriptor descriptor, string id, int placeholderCount)
    {
        Record(descriptor.Id == id, "ID 期望 " + id + "，实际 " + descriptor.Id);
        Record(descriptor.Category == "Performance",
            id + " category 期望 Performance，实际 " + descriptor.Category);
        Record(descriptor.DefaultSeverity == DiagnosticSeverity.Warning,
            id + " defaultSeverity 期望 Warning，实际 " + descriptor.DefaultSeverity);
        Record(descriptor.IsEnabledByDefault, id + " isEnabledByDefault 期望 true");
        Record(!(descriptor.CustomTags ?? ImmutableArray<string>.Empty).Contains(WellKnownDiagnosticTags.NotConfigurable),
            id + " 不应带 NotConfigurable（与 MA6002 同口径：性能告警可调级/关闭）");

        var messageFormat = descriptor.MessageFormat.ToString();
        Record(!messageFormat.Contains("热路径"),
            id + " messageFormat 不应再称「热路径」：命中的是声明类型的 0-Alloc 面，不测调用频率");
        Record(messageFormat.Contains("0-Alloc"),
            id + " messageFormat 应以「0-Alloc 面」表述命中判据");

        for (var i = 0; i < placeholderCount; i++)
        {
            Record(messageFormat.Contains("{" + i + "}"),
                id + " messageFormat 缺占位符 {" + i + "}");
        }
    }

    private static void Check(int number, string label, Expect expect, string caseSource,
        DiagnosticAnalyzer? analyzer = null, string diagnosticId = "MA6002", string? assemblyName = null)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        var caseTree = SyntaxFactory.ParseSyntaxTree(caseSource, parseOptions, path: "Case.cs");

        var trees = new[]
        {
            SyntaxFactory.ParseSyntaxTree(FrameworkSource, parseOptions, path: "Framework.cs"),
            SyntaxFactory.ParseSyntaxTree(UniTaskSource, parseOptions, path: "UniTask.cs"),
            SyntaxFactory.ParseSyntaxTree(HelpersSource, parseOptions, path: "Helpers.cs"),
            caseTree,
        };

        var compilation = CSharpCompilation.Create(
            assemblyName ?? "Moirai.Atropos.Probe.Case" + number,
            trees,
            BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var compileErrors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();

        if (compileErrors.Count > 0)
        {
            Failures.Add($"用例 {number}「{label}」样例源码自身编译失败：\n"
                + string.Join("\n", compileErrors.Select(d => d.ToString())));
            Print(number, label, false, $"编译失败 {compileErrors.Count} 项");
            return;
        }

        var diagnostics = compilation
            .WithAnalyzers(ImmutableArray.Create(analyzer ?? new ForwardingInliningAnalyzer()))
            .GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult()
            .Where(d => d.Id == diagnosticId)
            .ToList();

        var pass = diagnostics.Count == expect.Count;
        var detail = $"期望 {expect.Count} 条，实际 {diagnostics.Count} 条";

        if (pass && expect.Identifier != null)
        {
            var texts = diagnostics
                .Select(d => caseTree.GetText().ToString(d.Location.SourceSpan))
                .ToList();

            pass = texts.All(t => t == expect.Identifier);
            if (!pass)
                detail += "；落点文本应为 '" + expect.Identifier + "'，实际 " + string.Join("/", texts);
        }

        if (!pass)
            Failures.Add($"用例 {number}「{label}」：{detail}");

        Print(number, label, pass, detail);
    }

    private static void Print(int number, string label, bool pass, string detail)
    {
        s_CaseCount++;
        Console.WriteLine($"{(pass ? "PASS" : "FAIL")}  #{number} {label} —— {detail}");
    }

    private static int Report()
    {
        if (Failures.Count > 0)
        {
            Console.Error.WriteLine("==== HotPathAnalyzer.Probe (MA6000/MA6001/MA6002) 失败 ====");
            foreach (var failure in Failures)
                Console.Error.WriteLine(" - " + failure);

            return 1;
        }

        Console.WriteLine($"==== HotPathAnalyzer.Probe (MA6000/MA6001/MA6002) 全部通过：{s_CaseCount} 个用例 ====");
        Console.WriteLine("判据：装箱/匿名函数限 0-Alloc 面（声明类型命中面），转发内联限本包程序集；三条规则均为可配置 Warning");
        return 0;
    }

    private static void Record(bool pass, string detail)
    {
        if (!pass)
            Failures.Add("描述符：" + detail);
    }

    private static List<MetadataReference> BuildReferences()
    {
        var references = new List<MetadataReference>();
        var runtimeDirectory = RuntimeEnvironment.GetRuntimeDirectory();

        foreach (var name in new[]
                 {
                     "System.Private.CoreLib.dll",
                     "System.Runtime.dll",
                     "System.Collections.dll",
                     "System.Threading.Tasks.dll",
                     "netstandard.dll",
                 })
        {
            var path = Path.Combine(runtimeDirectory, name);
            if (File.Exists(path))
                references.Add(MetadataReference.CreateFromFile(path));
        }

        return references;
    }

    /// <summary>期望结果：命中条数（可选校验落点标识符文本）。</summary>
    private sealed class Expect
    {
        private Expect(int count, string? identifier)
        {
            Count = count;
            Identifier = identifier;
        }

        public int Count { get; }

        public string? Identifier { get; }

        public static Expect Hit(string identifier) => new Expect(1, identifier);

        public static Expect HitCount(int count) => new Expect(count, null);

        public static Expect None() => new Expect(0, null);
    }
}
