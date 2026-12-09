using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Moirai.Atropos.SourceGenerators
{
    /// <summary>
    /// 诊断分析器：检查本包 0-Alloc 面宿主的铁律（装箱与匿名函数），作用域见 <see cref="AnalyzerScope"/>。
    /// </summary>
    /// <remarks>
    /// MA6000（Warning）：0-Alloc 面方法内值类型装箱进 object/接口/System.ValueType/System.Enum 目标——每次装箱都是一次 GC 堆分配，打破 0-Alloc 契约。 <br />
    /// MA6001（Warning）：0-Alloc 面方法体出现匿名函数——委托实例与闭包展示类按次分配，且绕过方法组缓存；改用宿主外缓存的静态委托。 <br />
    /// 判据是声明类型的命中面（服务门面/服务与处理器家族/IService 实现/显式接口实现），不测方法实际调用频率——初始化期方法同样计入。 <br />
    /// 匿名函数自身的块由外层遍历覆盖，已跳过避免重复报告；作用域不靠标注——<c>[HotPath]</c> 已退场。 <br />
    /// 两条规则与 MA6002 同口径：可配置 Warning（<c>.editorconfig</c> / <c>#pragma</c> 可调级或关闭），确有必要的冷路径装箱/闭包在该调用点压制。
    /// </remarks>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class HotPathAnalyzer : DiagnosticAnalyzer
    {
        public static readonly DiagnosticDescriptor BoxingRule = new DiagnosticDescriptor(
            id: "MA6000",
            title: "0-Alloc 面内禁止值类型装箱",
            messageFormat: "方法 '{0}' 属 0-Alloc 面：值类型 '{1}' 装箱到 '{2}'，每次调用产生一次 GC 堆分配；改用泛型/值类型专用重载直传，无法避免时把装箱实例缓存到方法外或在该调用点压制",
            category: "Performance",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Boxing a value type in a method on the 0-Alloc surface allocates a boxed instance on the GC heap per call, defeating the zero-allocation contract. The surface is selected by declaring type (service facades, service/handler families, IService implementers, explicit interface implementations), not by measured call frequency, so initialization-only methods are included. Pass value types through generic or struct-specific overloads; when a boxed value is unavoidable, cache the box outside the method or suppress the diagnostic at that call site.");

        public static readonly DiagnosticDescriptor AnonymousFunctionRule = new DiagnosticDescriptor(
            id: "MA6001",
            title: "0-Alloc 面内禁止匿名函数",
            messageFormat: "方法 '{0}' 属 0-Alloc 面：出现匿名函数，委托实例与闭包按次分配；改用缓存的方法组或静态委托，冷路径在该调用点压制",
            category: "Performance",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Anonymous functions in a method on the 0-Alloc surface allocate a delegate (and a closure display class when capturing) per execution. The surface is selected by declaring type, not by measured call frequency, so initialization-only methods are included. Replace them with cached method groups or static delegates, or suppress the diagnostic on a cold path.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
            => ImmutableArray.Create(BoxingRule, AnonymousFunctionRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterOperationBlockAction(AnalyzeOperationBlock);
        }

        private static void AnalyzeOperationBlock(OperationBlockAnalysisContext context)
        {
            if (context.OwningSymbol is not IMethodSymbol method)
                return;

            // 匿名函数自身的块已由外层方法体遍历覆盖，跳过避免重复报告
            if (method.MethodKind == MethodKind.AnonymousFunction)
                return;

            // 被分析程序集由 GameAppSettings 写入 .editorconfig（未配置时默认本框架）；
            // 命中面收在服务门面/服务与处理器家族——全程序集口径会把编辑器工具与冷路径一并报出来
            var tree = context.OperationBlocks.Length > 0 ? context.OperationBlocks[0].Syntax.SyntaxTree : null;
            if (!AnalyzerScope.IsAnalyzedAssembly(
                    method.ContainingAssembly, context.Options.AnalyzerConfigOptionsProvider, tree))
                return;

            if (!AnalyzerScope.IsAnalyzedHost(method))
                return;

            var visitor = new HotPathVisitor(method, context.ReportDiagnostic);
            foreach (var block in context.OperationBlocks)
            {
                // 匿名函数会作为额外顶层块出现，外层方法体遍历已覆盖，跳过避免重复报告
                if (block is IAnonymousFunctionOperation)
                    continue;

                visitor.Visit(block);
            }
        }

        /// <summary>
        /// 0-Alloc 面方法体遍历器：装箱转换与匿名函数节点。
        /// </summary>
        private sealed class HotPathVisitor : OperationWalker
        {
            private readonly IMethodSymbol _method;
            private readonly Action<Diagnostic> _report;

            public HotPathVisitor(IMethodSymbol method, Action<Diagnostic> report)
            {
                _method = method;
                _report = report;
            }

            public override void VisitConversion(IConversionOperation operation)
            {
                var targetType = operation.Type;
                var sourceType = operation.Operand?.Type;

                // 值类型 → object/接口/System.ValueType/System.Enum 在 C# 里只有装箱一种转换形态
                if (targetType != null
                    && sourceType != null
                    && IsBoxTarget(targetType)
                    && IsReportableValueType(sourceType))
                {
                    _report(Diagnostic.Create(
                        BoxingRule,
                        operation.Syntax.GetLocation(),
                        _method.ToDisplayString(),
                        sourceType.ToDisplayString(),
                        targetType.ToDisplayString()));
                }

                base.VisitConversion(operation);
            }

            public override void VisitAnonymousFunction(IAnonymousFunctionOperation operation)
            {
                _report(Diagnostic.Create(
                    AnonymousFunctionRule,
                    operation.Syntax.GetLocation(),
                    _method.ToDisplayString()));

                // 继续下钻：闭包体内的装箱也属于 0-Alloc 面
                base.VisitAnonymousFunction(operation);
            }

            private static bool IsBoxTarget(ITypeSymbol targetType)
            {
                return targetType.SpecialType == SpecialType.System_Object
                    || targetType.SpecialType == SpecialType.System_ValueType
                    || targetType.SpecialType == SpecialType.System_Enum
                    || targetType.TypeKind == TypeKind.Interface;
            }

            private static bool IsReportableValueType(ITypeSymbol sourceType)
            {
                // 泛型参数的装箱形态取决于运行时的共享实例化，先不报告
                if (sourceType.TypeKind == TypeKind.TypeParameter)
                    return false;

                return sourceType.IsValueType
                    && sourceType.SpecialType != SpecialType.System_Void;
            }
        }
    }
}
