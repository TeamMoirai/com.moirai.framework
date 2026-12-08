using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Moirai.Atropos.SourceGenerators
{
    /// <summary>
    /// 诊断分析器：检查服务/处理器家族中的薄转发方法是否显式标注 <c>[MethodImpl(MethodImplOptions.AggressiveInlining)]</c>。
    /// </summary>
    /// <remarks>
    /// MA6002（Warning）：方法体只有一次转发动作（调用另一成员或读取另一成员，允许一层 <c>?.</c>/<c>??</c>/三元/强转包装），
    /// 且方法本身未标 <c>AggressiveInlining</c>——JIT 对跨方法调用没有内联承诺，薄包装会保留成一次额外栈帧与参数搬运。 <br />
    /// 分析范围收敛在框架热路径宿主：<c>[HotPath]</c> 类型、<c>HandlerBase</c>/<c>ServiceBase</c>/
    /// <c>ServiceMono&lt;T&gt;</c> 派生类型、<c>IService</c> 实现、<c>*Service</c> 静态门面，以及任意类型里的显式接口实现。 <br />
    /// 属性/事件/索引器与访问器、构造函数、运算符、析构函数、局部函数、lambda、抽象/extern/partial 声明、<c>async</c> 方法、迭代器、
    /// 已标 <c>AggressiveInlining</c> 的方法和接口成员声明均不参与判定；Unity 消息按方法名排除。
    /// </remarks>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class ForwardingInliningAnalyzer : DiagnosticAnalyzer
    {
        /// <summary>[HotPath] 特性类的完整元数据名。</summary>
        private const string HotPathAttributeFullyQualifiedName = "Moirai.Atropos.HotPathAttribute";

        /// <summary>框架命名空间前缀（宿主类型必须声明在此命名空间下才按家族判定）。</summary>
        private const string FrameworkNamespace = "Moirai.Atropos";

        /// <summary>本包程序集名前缀：MA6002 只约束本包自己的代码（插件与下游包各由自己的仓库收口）。</summary>
        private const string FrameworkAssemblyPrefix = "Moirai.Atropos";

        /// <summary>[MethodImpl] 特性类的完整元数据名。</summary>
        private const string MethodImplAttributeFullyQualifiedName = "System.Runtime.CompilerServices.MethodImplAttribute";

        /// <summary><c>MethodImplOptions.AggressiveInlining</c> 的标志位。</summary>
        private const int AggressiveInliningFlag = 0x0100;

        /// <summary>按方法名排除的 Unity 消息。</summary>
        private static readonly ImmutableHashSet<string> UnityMessageNames = ImmutableHashSet.Create(
            StringComparer.Ordinal,
            "Update",
            "FixedUpdate",
            "LateUpdate",
            "Awake",
            "Start",
            "OnEnable",
            "OnDisable",
            "OnDestroy",
            "OnApplicationPause",
            "OnApplicationFocus",
            "OnApplicationQuit",
            "OnDrawGizmos",
            "OnDrawGizmosSelected",
            "OnPointerDown",
            "OnPointerUp",
            "OnBeginDrag",
            "OnDrag",
            "OnEndDrag",
            "Reset",
            "OnValidate",
            "OnGUI");

        public static readonly DiagnosticDescriptor ForwardingWithoutInliningRule = new DiagnosticDescriptor(
            id: "MA6002",
            title: "转发方法缺显式内联",
            messageFormat: "转发方法 '{0}' 未标注 [MethodImpl(MethodImplOptions.AggressiveInlining)]：方法体只转发到 '{1}'，请在该方法上补标注，或把转发点直接内联到调用方",
            category: "Performance",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "A method whose entire body is a single forward to another member keeps an extra stack frame and argument shuffle unless the JIT inlines it. Mark such thin forwarders with [MethodImpl(MethodImplOptions.AggressiveInlining)], or inline the forward at the call site.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
            => ImmutableArray.Create(ForwardingWithoutInliningRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterCompilationStartAction(startContext =>
            {
                // 测试程序集不参与判定：测试桩不承担热路径的内联承诺
                if (IsTestAssembly(startContext.Compilation.AssemblyName))
                    return;

                startContext.RegisterSyntaxNodeAction(AnalyzeMethodDeclaration, SyntaxKind.MethodDeclaration);
            });
        }

        /// <summary>程序集名是否以 <c>Moirai.Atropos</c> 开头（本包运行时、编辑器与 UI 后端程序集）。</summary>
        private static bool IsFrameworkAssembly(IAssemblySymbol? assembly)
            => assembly?.Name is { } name && name.StartsWith(FrameworkAssemblyPrefix, StringComparison.Ordinal);

        /// <summary>程序集名任一段等于 Test/Tests（序数忽略大小写）即视为测试程序集。</summary>
        private static bool IsTestAssembly(string? assemblyName)
        {
            if (assemblyName is null)
                return false;

            foreach (var segment in assemblyName.Split('.'))
            {
                if (segment.Equals("Test", StringComparison.OrdinalIgnoreCase)
                    || segment.Equals("Tests", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static void AnalyzeMethodDeclaration(SyntaxNodeAnalysisContext context)
        {
            var declaration = (MethodDeclarationSyntax)context.Node;

            // 抽象/extern/partial 声明没有可判定的方法体；partial 的两个分部都不判，避免同一实现被报告两次
            if (declaration.Body == null && declaration.ExpressionBody == null)
                return;

            if (declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
                return;

            if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not IMethodSymbol method)
                return;

            if (!IsCandidateMethod(method))
                return;

            if (!IsInAnalyzedScope(method))
                return;

            if (HasAggressiveInlining(method))
                return;

            if (!TryGetForwardedBody(declaration, out var body))
                return;

            if (!TryMatchForwardingExpression(body, allowWrapper: true, context.SemanticModel, out var targetMember))
                return;

            context.ReportDiagnostic(Diagnostic.Create(
                ForwardingWithoutInliningRule,
                declaration.Identifier.GetLocation(),
                method.ContainingType?.Name + "." + method.Name,
                targetMember));
        }

        /// <summary>
        /// 方法形态判定：只保留普通方法（含显式接口实现），排除访问器、构造函数、运算符、析构函数、async 与接口成员声明。
        /// </summary>
        private static bool IsCandidateMethod(IMethodSymbol method)
        {
            if (method.MethodKind != MethodKind.Ordinary
                && method.MethodKind != MethodKind.ExplicitInterfaceImplementation)
                return false;

            // async 方法体是状态机，转发调用被包在 MoveNext 里，标注内联无意义
            if (method.IsAsync)
                return false;

            // 接口成员声明没有实现体可供内联
            if (method.ContainingType == null || method.ContainingType.TypeKind == TypeKind.Interface)
                return false;

            if (UnityMessageNames.Contains(method.Name))
                return false;

            return true;
        }

        /// <summary>
        /// 分析范围：热路径宿主类型上的方法，或任意类型里的显式接口实现。
        /// </summary>
        private static bool IsInAnalyzedScope(IMethodSymbol method)
        {
            // 只约束本包程序集：插件与下游包不受本规则影响（它们各自发版、各自收口）
            if (!IsFrameworkAssembly(method.ContainingAssembly))
                return false;

            if (method.MethodKind == MethodKind.ExplicitInterfaceImplementation
                || method.ExplicitInterfaceImplementations.Length > 0)
                return true;

            var type = method.ContainingType;
            if (type == null)
                return false;

            if (HasHotPathAttribute(type))
                return true;

            if (DerivesFromFrameworkLifecycle(type))
                return true;

            if (ImplementsIService(type))
                return true;

            return type.IsStatic && type.Name.EndsWith("Service", StringComparison.Ordinal);
        }

        private static bool HasHotPathAttribute(ISymbol symbol)
        {
            foreach (var attribute in symbol.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() == HotPathAttributeFullyQualifiedName)
                    return true;
            }

            return false;
        }

        /// <summary>基类链上是否出现 HandlerBase / ServiceBase / ServiceMono&lt;T&gt;。</summary>
        private static bool DerivesFromFrameworkLifecycle(INamedTypeSymbol type)
        {
            for (var baseType = type.BaseType; baseType != null; baseType = baseType.BaseType)
            {
                if (IsFrameworkType(baseType, "HandlerBase", 0)
                    || IsFrameworkType(baseType, "ServiceBase", 0)
                    || IsFrameworkType(baseType, "ServiceMono", 1))
                    return true;
            }

            return false;
        }

        private static bool ImplementsIService(INamedTypeSymbol type)
        {
            foreach (var interfaceType in type.AllInterfaces)
            {
                if (IsFrameworkType(interfaceType, "IService", 0))
                    return true;
            }

            return false;
        }

        private static bool IsFrameworkType(INamedTypeSymbol type, string name, int arity)
        {
            var definition = type.OriginalDefinition;
            return definition.Name == name
                && definition.Arity == arity
                && definition.ContainingNamespace?.ToDisplayString() == FrameworkNamespace;
        }

        /// <summary>
        /// 是否已显式标注 <c>[MethodImpl(MethodImplOptions.AggressiveInlining)]</c>（含标志位组合与命名参数写法）。
        /// </summary>
        private static bool HasAggressiveInlining(IMethodSymbol method)
        {
            foreach (var attribute in method.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() != MethodImplAttributeFullyQualifiedName)
                    continue;

                foreach (var argument in attribute.ConstructorArguments)
                {
                    if (argument.Value is int flags && (flags & AggressiveInliningFlag) != 0)
                        return true;
                }

                foreach (var argument in attribute.NamedArguments)
                {
                    if (argument.Value.Value is int flags && (flags & AggressiveInliningFlag) != 0)
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 取方法体的唯一候选表达式：表达式体本身，或单语句块体里表达式语句/return 的表达式。
        /// </summary>
        private static bool TryGetForwardedBody(MethodDeclarationSyntax declaration, out ExpressionSyntax expression)
        {
            expression = null!;

            if (declaration.ExpressionBody != null)
            {
                expression = declaration.ExpressionBody.Expression;
                return true;
            }

            var body = declaration.Body;
            if (body == null || body.Statements.Count != 1)
                return false;

            switch (body.Statements[0])
            {
                case ExpressionStatementSyntax expressionStatement:
                    expression = expressionStatement.Expression;
                    return true;
                case ReturnStatementSyntax { Expression: { } returned }:
                    expression = returned;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// 判定表达式是否构成一次转发：调用另一成员、读取另一成员，或它们被一层 <c>?.</c>/<c>??</c>/三元/强转包裹的形态。
        /// </summary>
        private static bool TryMatchForwardingExpression(
            ExpressionSyntax expression,
            bool allowWrapper,
            SemanticModel semanticModel,
            out string targetMember)
        {
            targetMember = string.Empty;

            switch (expression)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    return TryMatchForwardingExpression(parenthesized.Expression, allowWrapper, semanticModel, out targetMember);

                case CastExpressionSyntax cast:
                    return TryMatchForwardingExpression(cast.Expression, allowWrapper, semanticModel, out targetMember);

                case ConditionalExpressionSyntax conditional when allowWrapper:
                    // 三元两臂都必须是转发，否则分支里夹着真正的逻辑或常量
                    var matchTrue = TryMatchForwardingExpression(conditional.WhenTrue, allowWrapper: false, semanticModel, out var trueTarget);
                    var matchFalse = TryMatchForwardingExpression(conditional.WhenFalse, allowWrapper: false, semanticModel, out var falseTarget);
                    targetMember = matchTrue ? trueTarget : falseTarget;
                    return matchTrue && matchFalse;

                case BinaryExpressionSyntax binary when allowWrapper && binary.IsKind(SyntaxKind.CoalesceExpression):
                    // 左侧是被转发的主体，右侧只是兜底值（default / 局部变量 / 字段读）
                    return TryMatchForwardingExpression(binary.Left, allowWrapper: true, semanticModel, out targetMember)
                        && IsPureValue(binary.Right);

                case ConditionalAccessExpressionSyntax conditionalAccess:
                    return TryMatchConditionalAccess(conditionalAccess.WhenNotNull, semanticModel, out targetMember);

                case InvocationExpressionSyntax invocation:
                    return TryMatchInvocation(invocation, semanticModel, out targetMember);

                case MemberAccessExpressionSyntax memberAccess:
                    return TryMatchMemberAccess(memberAccess, semanticModel, out targetMember);

                default:
                    return false;
            }
        }

        /// <summary><c>Target?.M(...)</c> / <c>Target?.Value</c> 形态。</summary>
        private static bool TryMatchConditionalAccess(
            ExpressionSyntax whenNotNull,
            SemanticModel semanticModel,
            out string targetMember)
        {
            targetMember = string.Empty;

            switch (whenNotNull)
            {
                case InvocationExpressionSyntax invocation:
                    return TryMatchInvocation(invocation, semanticModel, out targetMember);

                case MemberBindingExpressionSyntax memberBinding:
                    return TryMatchMemberBinding(memberBinding, semanticModel, out targetMember);

                case MemberAccessExpressionSyntax memberAccess:
                    return TryMatchMemberAccess(memberAccess, semanticModel, out targetMember);

                case ConditionalAccessExpressionSyntax nested:
                    return TryMatchConditionalAccess(nested.WhenNotNull, semanticModel, out targetMember);

                case ParenthesizedExpressionSyntax parenthesized:
                    return TryMatchConditionalAccess(parenthesized.Expression, semanticModel, out targetMember);

                default:
                    return false;
            }
        }

        private static bool TryMatchInvocation(
            InvocationExpressionSyntax invocation,
            SemanticModel semanticModel,
            out string targetMember)
        {
            targetMember = string.Empty;

            if (semanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol target)
                return false;

            // 局部函数、lambda 与委托调用都不是「转发到另一成员」
            switch (target.MethodKind)
            {
                case MethodKind.LocalFunction:
                case MethodKind.AnonymousFunction:
                case MethodKind.DelegateInvoke:
                    return false;
            }

            targetMember = DescribeMember(target);
            return true;
        }

        private static bool TryMatchMemberAccess(
            MemberAccessExpressionSyntax memberAccess,
            SemanticModel semanticModel,
            out string targetMember)
        {
            targetMember = string.Empty;

            // 隐式/显式 this 的自有成员读写不算转发（对应「return Status;」不报告的判据）
            if (memberAccess.Expression is ThisExpressionSyntax || memberAccess.Expression is BaseExpressionSyntax)
                return false;

            return TryMatchMemberSymbol(memberAccess.Name, semanticModel, out targetMember);
        }

        private static bool TryMatchMemberBinding(
            MemberBindingExpressionSyntax memberBinding,
            SemanticModel semanticModel,
            out string targetMember)
            => TryMatchMemberSymbol(memberBinding.Name, semanticModel, out targetMember);

        /// <summary>
        /// 成员读判定：字段/属性且为实例成员——静态成员读取（<c>Color.white</c>）与类型名限定不算转发。
        /// </summary>
        private static bool TryMatchMemberSymbol(
            SimpleNameSyntax name,
            SemanticModel semanticModel,
            out string targetMember)
        {
            targetMember = string.Empty;

            if (!(semanticModel.GetSymbolInfo(name).Symbol is { } symbol))
                return false;

            if (symbol.Kind != SymbolKind.Field && symbol.Kind != SymbolKind.Property)
                return false;

            if (symbol.IsStatic)
                return false;

            targetMember = DescribeMember(symbol);
            return true;
        }

        private static string DescribeMember(ISymbol symbol)
            => symbol.ContainingType == null ? symbol.Name : symbol.ContainingType.Name + "." + symbol.Name;

        /// <summary>
        /// 兜底值判定：字面量、<c>default</c>、局部变量、字段/属性读及其组合——不含调用、创建、赋值、await。
        /// </summary>
        private static bool IsPureValue(ExpressionSyntax expression)
        {
            switch (expression)
            {
                case LiteralExpressionSyntax:
                case DefaultExpressionSyntax:
                case IdentifierNameSyntax:
                case ThisExpressionSyntax:
                case MemberAccessExpressionSyntax:
                    return true;

                case ParenthesizedExpressionSyntax parenthesized:
                    return IsPureValue(parenthesized.Expression);

                case CastExpressionSyntax cast:
                    return IsPureValue(cast.Expression);

                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression):
                    return IsPureValue(binary.Left) && IsPureValue(binary.Right);

                case ConditionalExpressionSyntax conditional:
                    return IsPureValue(conditional.WhenTrue) && IsPureValue(conditional.WhenFalse);

                case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                    return IsPureValue(postfix.Operand);

                default:
                    return false;
            }
        }
    }
}
