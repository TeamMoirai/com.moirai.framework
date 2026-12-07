using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Moirai.Atropos.SourceGenerators
{
    /// <summary>
    /// 诊断分析器：检查 <c>[ProviderHandlerHost]</c> 标记的类的 Handler 工厂方法契约与默认处理器声明。
    /// </summary>
    /// <remarks>
    /// MA1001（Warning）：默认工厂与 settings 来源均缺——懒加载无来源。 <br />
    /// MA1002（Info）：仅提供 <c>GetHandlerFromSettings</c>（settings-only）——懒加载依赖其返回非空值。 <br />
    /// MA1003（Error）：声明的默认处理器不可实例化（未实现契约/生命周期基座不符/抽象/无可访问无参构造）。 <br />
    /// MA1004（Info）：声明默认与手写工厂并存——手写生效、声明不生成，提示删除其一。 <br />
    /// MA1005（Warning）：静态门面引用具体 Handler/Settings 类型（号位复用——原 FrameworkHandler 过渡提示已退役改判 MA1003）。
    /// </remarks>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class ProviderHandlerHostAnalyzer : DiagnosticAnalyzer
    {
        public static readonly DiagnosticDescriptor MissingHandlerFactoryRule = new DiagnosticDescriptor(
            id: "MA1001",
            title: "缺少 Handler 工厂来源",
            messageFormat: "[ProviderHandlerHost] 标记的类 '{0}' 未声明默认处理器（第二构造参数）、未提供 'internal static {1} CreateDefaultHandler()'，也未提供 'private static {1} GetHandlerFromSettings()'，未显式设置 Handler 前访问将抛出运行时异常",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Provide at least one handler factory source: a declared default handler type (second constructor argument, the generator emits CreateDefaultHandler), a hand-written CreateDefaultHandler, or GetHandlerFromSettings. Without any, Handler.get throws InvalidOperationException at runtime.",
            customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });

        public static readonly DiagnosticDescriptor SettingsOnlyHandlerRule = new DiagnosticDescriptor(
            id: "MA1002",
            title: "Handler 懒加载依赖 GetHandlerFromSettings",
            messageFormat: "[ProviderHandlerHost] 标记的类 '{0}' 仅提供 GetHandlerFromSettings（未声明默认处理器也未提供 CreateDefaultHandler）：Handler 懒加载将调用它并要求返回非空值，settings 未配置或返回 null 时访问 Handler 将抛出运行时异常",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Info,
            isEnabledByDefault: true,
            description: "Settings-only ProviderHandlerHost: lazy loading resolves the handler exclusively via GetHandlerFromSettings. A null return (e.g. settings field not configured) fails fast with InvalidOperationException. Declaring a default handler type or adding a CreateDefaultHandler turns this into a settings-first / code-fallback contract.",
            customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });

        public static readonly DiagnosticDescriptor InvalidDeclaredDefaultRule = new DiagnosticDescriptor(
            id: "MA1003",
            title: "声明的默认处理器不可实例化",
            messageFormat: "[ProviderHandlerHost] 声明的默认处理器 '{0}' 不能作为 '{1}' 的兜底工厂：{2}；生成器不会为它生成 CreateDefaultHandler",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "The declared default handler type must implement the handler contract, carry the "
                + "matching lifecycle base (interface contract: ServiceBase, class contract: FrameworkHandler), "
                + "be a concrete class, and expose an accessible parameterless constructor. Otherwise no "
                + "CreateDefaultHandler is generated and lazy loading falls back to the remaining sources.",
            customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });

        public static readonly DiagnosticDescriptor RedundantDeclaredDefaultRule = new DiagnosticDescriptor(
            id: "MA1004",
            title: "声明默认处理器与手写工厂冗余",
            messageFormat: "[ProviderHandlerHost] 标记的类 '{0}' 同时声明默认处理器 '{1}' 与手写 CreateDefaultHandler——手写工厂生效、声明不会生成兜底工厂，请删除其一",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Info,
            isEnabledByDefault: true,
            description: "A hand-written CreateDefaultHandler takes precedence over the declared default handler type. Keep the declaration (for generated factory) or the hand-written method (for engine-define dispatch), not both.",
            customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });

        public static readonly DiagnosticDescriptor FacadeConcreteTypeReferenceRule = new DiagnosticDescriptor(
            id: "MA1005",
            title: "静态门面引用具体 Handler/Settings 类型",
            messageFormat: "静态门面 '{0}' 引用了具体类型 '{1}'——门面只面向契约接口；按设计豁免 [ProviderHandlerHost] 特性参数与 CreateDefaultHandler/GetHandlerFromSettings 工厂体",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Static *Service facades must only reference contract interfaces. Concrete Handler/Settings classes belong to the host assembly path: the [ProviderHandlerHost] attribute arguments and the CreateDefaultHandler / GetHandlerFromSettings factory bodies are exempt by design; every other reference inside a static facade is reported so the dependency points stay visible.",
            customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });

        public static readonly DiagnosticDescriptor ServiceSuffixReservationRule = new DiagnosticDescriptor(
            id: "MA1006",
            title: "Service 后缀保留给静态门面",
            messageFormat: "类型 '{0}' 以 Service 结尾但不是 App 服务静态门面——该后缀只保留给带 [ProviderHandlerHost] 的 static partial class；机制类改用 Registry / Controller / StateMachine / Utility 等既有词汇",
            category: "Naming",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "The *Service suffix is reserved for static App-service facades: a static partial class carrying [ProviderHandlerHost] with an interface contract. Instances, registries, controllers and utilities must use their own vocabulary so that XxxService.Foo() always reads as the product-facing facade.",
            customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
            => ImmutableArray.Create(MissingHandlerFactoryRule, SettingsOnlyHandlerRule,
                InvalidDeclaredDefaultRule, RedundantDeclaredDefaultRule, FacadeConcreteTypeReferenceRule,
                ServiceSuffixReservationRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterSymbolAction(AnalyzeTypeSymbol, SymbolKind.NamedType);

            context.RegisterSyntaxNodeAction(AnalyzeFacadeTypeReference, SyntaxKind.IdentifierName);
        }

        private static void AnalyzeTypeSymbol(SymbolAnalysisContext context)
        {
            var typeSymbol = (INamedTypeSymbol)context.Symbol;

            // 仅检查 class
            if (typeSymbol.TypeKind != TypeKind.Class)
                return;

            // MA1006：Service 后缀只保留给 App 服务静态门面（static + [ProviderHandlerHost]）
            ReportServiceSuffixMisuse(context, typeSymbol);

            // 查找 [ProviderHandlerHost] attribute
            var handlerHostAttr = typeSymbol.GetAttributes()
                .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == Constants.AttributeFullyQualifiedName);

            if (handlerHostAttr == null)
                return;

            // 从 attribute 获取 HandlerType
            if (handlerHostAttr.ConstructorArguments.Length == 0)
                return;

            var handlerType = handlerHostAttr.ConstructorArguments[0].Value as INamedTypeSymbol;
            if (handlerType == null)
                return;

            var declaredDefault = handlerHostAttr.ConstructorArguments.Length >= 2
                ? handlerHostAttr.ConstructorArguments[1].Value as INamedTypeSymbol
                : null;

            // 工厂契约检查：CreateDefaultHandler（手写兜底）/ 声明默认（生成兜底）/ GetHandlerFromSettings（settings 来源）至少其一。
            // 分析器跑在生成代码并入之后的编译上，生成器发的 CreateDefaultHandler 也在 GetMembers 里——须按源文件排除，只认手写
            var hasFactory = HasUserHandlerFactoryMethod(typeSymbol, Constants.CreateDefaultHandlerMethodName, handlerType);
            var hasSettingsSource = HasUserHandlerFactoryMethod(typeSymbol, Constants.GetHandlerFromSettingsMethodName, handlerType);

            // 诊断定位到 [ProviderHandlerHost] 特性处（partial 类的 typeSymbol.Locations 可能落在无关分部文件，用户难以对应到自己的修改）
            var location = handlerHostAttr.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation()
                ?? typeSymbol.Locations.FirstOrDefault();
            if (location == null)
                return;

            if (declaredDefault != null)
            {
                // 与宿主同程序集时 internal/protected internal 亦可见；跨程序集仅 public 可实例化
                var sameAssembly = SymbolEqualityComparer.Default.Equals(declaredDefault.ContainingAssembly, typeSymbol.ContainingAssembly);
                if (!HandlerContract.IsValidDefaultHandler(declaredDefault, handlerType, sameAssembly, out var reasons))
                {
                    // 非法声明：报 103 即可，工厂缺失（101）与 settings-only（102）不再叠报
                    context.ReportDiagnostic(Diagnostic.Create(
                        InvalidDeclaredDefaultRule,
                        location,
                        ImmutableDictionary<string, string?>.Empty
                            .Add("HandlerTypeName", handlerType.Name)
                            .Add("DeclaredDefaultTypeName", declaredDefault.Name),
                        declaredDefault.Name,
                        handlerType.Name,
                        reasons));
                    return;
                }

                if (hasFactory)
                {
                    // 手写工厂生效、声明默认不生成兜底工厂——提示删除其一
                    context.ReportDiagnostic(Diagnostic.Create(
                        RedundantDeclaredDefaultRule,
                        location,
                        ImmutableDictionary<string, string?>.Empty
                            .Add("HandlerTypeName", handlerType.Name)
                            .Add("DeclaredDefaultTypeName", declaredDefault.Name),
                        typeSymbol.Name,
                        declaredDefault.Name));
                    return;
                }

                // 声明默认合法且无手写：生成器提供兜底工厂，无诊断
                return;
            }

            if (hasFactory)
            {
                // 手写代码工厂：懒加载走 CreateDefaultHandler，无诊断
                return;
            }

            if (hasSettingsSource)
            {
                // settings-only：懒加载唯一来源是 GetHandlerFromSettings，提示其非空契约
                var settingsOnlyDiagnostic = Diagnostic.Create(
                    SettingsOnlyHandlerRule,
                    location,
                    ImmutableDictionary<string, string?>.Empty.Add("HandlerTypeName", handlerType.Name),
                    typeSymbol.Name,
                    handlerType.Name);

                context.ReportDiagnostic(settingsOnlyDiagnostic);
                return;
            }

            // 工厂来源全缺：懒加载无来源，报告警告
            var diagnostic = Diagnostic.Create(
                MissingHandlerFactoryRule,
                location,
                ImmutableDictionary<string, string?>.Empty.Add("HandlerTypeName", handlerType.Name),
                typeSymbol.Name,
                handlerType.Name);

            context.ReportDiagnostic(diagnostic);
        }

        /// <summary>
        /// MA1006：Service 后缀只保留给静态门面（static partial class + <c>[ProviderHandlerHost]</c>）。
        /// </summary>
        /// <remarks>
        /// 射程：命名空间以 <c>Moirai.Atropos</c> 开头的类型，跳过测试程序集（测试替身按被测服务命名，不属产品面）。 <br />
        /// 放行面：① 静态类且带 <c>[ProviderHandlerHost]</c>——生成器与 MA1001–MA1005 的前提形状； <br />
        /// ② 实现自身契约 <c>I&lt;类型名&gt;</c> 的服务后端（含 UI 特性服务与三方适配器）——契约名决定类型名，不属「伪门面」。
        /// </remarks>
        /// <param name="context">符号分析上下文。</param>
        /// <param name="typeSymbol">当前命名类型。</param>
        private static void ReportServiceSuffixMisuse(SymbolAnalysisContext context, INamedTypeSymbol typeSymbol)
        {
            if (!typeSymbol.Name.EndsWith("Service", StringComparison.Ordinal))
                return;

            string? ns = typeSymbol.ContainingNamespace?.ToDisplayString();
            if (ns == null || !ns.StartsWith("Moirai.Atropos", StringComparison.Ordinal))
                return;

            string? assemblyName = context.Compilation.AssemblyName;
            if (assemblyName != null && assemblyName.Contains("Tests"))
                return;

            // 契约驱动命名：实现自身契约 I<类型名> 的服务后端合法（UI 特性服务、三方适配器均为此形）
            if (typeSymbol.AllInterfaces.Any(i => i.Name == "I" + typeSymbol.Name))
                return;

            bool isFacade = typeSymbol.IsStatic
                && typeSymbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == Constants.AttributeFullyQualifiedName);
            if (isFacade)
                return;

            var location = typeSymbol.Locations.FirstOrDefault(l => l.IsInSource);
            if (location == null)
                return;

            context.ReportDiagnostic(Diagnostic.Create(ServiceSuffixReservationRule, location, typeSymbol.Name));
        }

        private static bool HasUserHandlerFactoryMethod(INamedTypeSymbol typeSymbol, string methodName, INamedTypeSymbol handlerType)
        {
            return typeSymbol.GetMembers(methodName)
                .OfType<IMethodSymbol>()
                .Where(m => m.IsStatic
                    && !m.IsAbstract
                    && SymbolEqualityComparer.Default.Equals(m.ReturnType, handlerType)
                    && m.Parameters.IsEmpty)
                .Any(m => !IsInGeneratedSource(m));
        }

        /// <summary>
        /// MA1005：静态 <c>XxxService</c> 门面内的具体 Handler/Settings 类型引用。
        /// </summary>
        /// <remarks>
        /// 豁免面（按设计）：① <c>[ProviderHandlerHost]</c> 特性参数——宿主声明契约本身要点名 Handler 类型； <br />
        /// ② <c>CreateDefaultHandler</c> / <c>GetHandlerFromSettings</c> 方法体——宿主工厂是 Handler/Settings 类型的合法装配点； <br />
        /// ③ using 指令与泛型参数名（类型参数不是具体类型引用）； <br />
        /// ④ XML 文档注释里的 <c>cref</c> / <c>name</c>——文档引用不是代码依赖。生成代码不分析（GeneratedCodeAnalysisFlags.None）。
        /// </remarks>
        private static void AnalyzeFacadeTypeReference(SyntaxNodeAnalysisContext context)
        {
            var identifier = (IdentifierNameSyntax)context.Node;
            string text = identifier.Identifier.ValueText;
            if (!text.EndsWith("Handler", StringComparison.Ordinal) && !text.EndsWith("Settings", StringComparison.Ordinal))
                return;

            for (SyntaxNode? ancestor = identifier.Parent; ancestor != null; ancestor = ancestor.Parent)
            {
                if (ancestor is AttributeSyntax
                    || ancestor is XmlCrefAttributeSyntax
                    || ancestor is XmlNameAttributeSyntax
                    || ancestor is UsingDirectiveSyntax)
                {
                    return;
                }
            }

            var referenced = context.SemanticModel.GetSymbolInfo(identifier).Symbol as INamedTypeSymbol;
            if (referenced == null
                || referenced.TypeKind != TypeKind.Class
                || referenced.IsAbstract
                || referenced.IsStatic)
            {
                return;
            }

            if (referenced.ContainingNamespace == null
                || !referenced.ContainingNamespace.ToDisplayString().StartsWith("Moirai", StringComparison.Ordinal))
            {
                return;
            }

            var enclosing = context.SemanticModel.GetEnclosingSymbol(identifier.SpanStart);
            INamedTypeSymbol? containingType = enclosing switch
            {
                IMethodSymbol method => method.ContainingType,
                INamedTypeSymbol type => type,
                _ => null,
            };

            if (containingType == null
                || !containingType.IsStatic
                || !containingType.Name.EndsWith("Service", StringComparison.Ordinal)
                || containingType.ContainingNamespace == null
                || !containingType.ContainingNamespace.ToDisplayString().StartsWith("Moirai", StringComparison.Ordinal))
            {
                return;
            }

            if (enclosing is IMethodSymbol factory
                && (factory.Name == Constants.CreateDefaultHandlerMethodName
                    || factory.Name == Constants.GetHandlerFromSettingsMethodName))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                FacadeConcreteTypeReferenceRule,
                identifier.GetLocation(),
                ImmutableDictionary<string, string?>.Empty
                    .Add("FacadeTypeName", containingType.Name)
                    .Add("ReferencedTypeName", referenced.Name),
                containingType.Name,
                referenced.Name));
        }

        /// <summary>
        /// 生成代码经源生成器产出、文件名以 .g.cs 结尾；手写工厂判定须排除它们，否则生成兜底会被误认成手写。
        /// </summary>
        private static bool IsInGeneratedSource(IMethodSymbol method)
        {
            var location = method.Locations.FirstOrDefault();
            return location?.SourceTree != null
                && location.SourceTree.FilePath.EndsWith(".g.cs", StringComparison.Ordinal);
        }
    }
}
