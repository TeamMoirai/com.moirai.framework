using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Moirai.Atropos.SourceGenerators
{
    /// <summary>
    /// 诊断分析器：检查 [ServiceDependency] 声明的依赖类型是否实现了 IService。
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class ServiceDependencyAnalyzer : DiagnosticAnalyzer
    {
        /// <summary>MA2001: ServiceDependency 依赖类型既未实现 IService，也不是任何服务自报的契约接口。</summary>
        public static readonly DiagnosticDescriptor DependencyMustImplementIServiceRule = new DiagnosticDescriptor(
            id: "MA2001",
            title: "ServiceDependency 依赖类型未实现 IService",
            messageFormat: "[ServiceDependency] 声明的类型 '{0}' 既未实现 'Moirai.Atropos.IService'，也不是任何 [ProviderHandlerHost] 自报的契约接口，无法作为服务依赖注册",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Dependency types must either implement IService (registered as the concrete service) or be a contract interface self-reported via [ProviderHandlerHost(typeof(I{Service}), ...)] (bound as an additional contract at registration).",
            customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });

        /// <summary>MA2002: ServiceDependency 未声明任何依赖类型。</summary>
        public static readonly DiagnosticDescriptor EmptyDependencyRule = new DiagnosticDescriptor(
            id: "MA2002",
            title: "ServiceDependency 未声明依赖类型",
            messageFormat: "[ServiceDependency] 未声明任何依赖类型，至少需要一个实现 IService 的类型",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "At least one dependency type must be specified.",
            customTags: new[] { WellKnownDiagnosticTags.NotConfigurable });

        private const string IServiceFullyQualifiedName = "Moirai.Atropos.IService";
        private const string ProviderHandlerHostFullyQualifiedName = "Moirai.Atropos.ProviderHandlerHostAttribute";
        private const string ServiceDependencyAttributeFullyQualifiedName = "Moirai.Atropos.ServiceDependencyAttribute";

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
            => ImmutableArray.Create(DependencyMustImplementIServiceRule, EmptyDependencyRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            // 契约接口白名单按编译实例保存在 compilation start 里（首次遇到接口依赖时才遍历程序集）
            context.RegisterCompilationStartAction(startContext =>
            {
                var contractInterfaces = new System.Lazy<System.Collections.Generic.HashSet<string>>(
                    () => BuildContractInterfaces(startContext.Compilation));

                startContext.RegisterSymbolAction(
                    symbolContext => AnalyzeTypeSymbol(symbolContext, contractInterfaces), SymbolKind.NamedType);
            });
        }

        private static void AnalyzeTypeSymbol(
            SymbolAnalysisContext context,
            System.Lazy<System.Collections.Generic.HashSet<string>> contractInterfaces)
        {
            var typeSymbol = (INamedTypeSymbol)context.Symbol;

            if (typeSymbol.TypeKind != TypeKind.Class)
                return;

            // 查找所有 [ServiceDependency] 特性
            var attrs = typeSymbol.GetAttributes()
                .Where(a => a.AttributeClass?.ToDisplayString() == ServiceDependencyAttributeFullyQualifiedName)
                .ToList();

            if (attrs.Count == 0)
                return;

            // IService 符号（用于 IsAssignable 检查）
            INamedTypeSymbol? iServiceSymbol = null;

            foreach (var attr in attrs)
            {
                if (attr.ConstructorArguments.Length == 0)
                {
                    ReportDiagnostic(context, attr, typeSymbol, EmptyDependencyRule, "<none>");
                    continue;
                }

                // params Type[] → ConstructorArguments[0] 是数组
                var arg = attr.ConstructorArguments[0];

                // 单个类型：arg.Kind == TypedConstantKind.Type
                // 多个类型：arg.Kind == TypedConstantKind.Array
                if (arg.Kind == TypedConstantKind.Array)
                {
                    if (arg.Values.IsEmpty)
                    {
                        ReportDiagnostic(context, attr, typeSymbol, EmptyDependencyRule, "<none>");
                        continue;
                    }

                    foreach (var element in arg.Values)
                    {
                        CheckType(context, attr, typeSymbol, element, ref iServiceSymbol, contractInterfaces);
                    }
                }
                else if (arg.Kind == TypedConstantKind.Type)
                {
                    CheckType(context, attr, typeSymbol, arg, ref iServiceSymbol, contractInterfaces);
                }
            }
        }

        private static void CheckType(
            SymbolAnalysisContext context,
            AttributeData attr,
            INamedTypeSymbol typeSymbol,
            TypedConstant element,
            ref INamedTypeSymbol? iServiceSymbol,
            System.Lazy<System.Collections.Generic.HashSet<string>> contractInterfaces)
        {
            if (element.Value is not INamedTypeSymbol depType)
                return;

            // 懒加载 IService 符号
            if (iServiceSymbol == null)
            {
                iServiceSymbol = context.Compilation.GetTypeByMetadataName(IServiceFullyQualifiedName);
                if (iServiceSymbol == null)
                    return; // 找不到 IService 定义，跳过（可能未引用框架程序集）
            }

            // 检查 depType 是否实现了 IService
            bool implementsIService = ImplementsInterface(depType, iServiceSymbol);
            if (!implementsIService && depType.TypeKind != TypeKind.Interface)
            {
                ReportDiagnostic(context, attr, typeSymbol, DependencyMustImplementIServiceRule, depType.ToDisplayString());
                return;
            }

            if (!implementsIService)
            {
                // 接口依赖：必须是某服务 [ProviderHandlerHost(typeof(I{Service}), ...)] 自报的契约接口（注册时附加契约绑定）
                if (!contractInterfaces.Value.Contains(depType.ToDisplayString()))
                {
                    ReportDiagnostic(context, attr, typeSymbol, DependencyMustImplementIServiceRule, depType.ToDisplayString());
                }
            }
        }

        /// <summary>
        /// 收集编译单元内的合法契约接口全名（Phase 2 注入互调——依赖声明允许指契约接口）： <br />
        /// [ProviderHandlerHost(typeof(I{Service}), ...)] 自报的契约接口。 <br />
        /// 特例注册的服务（如 UIService 双轨）不经本白名单——依赖声明以实现 IService 的具体后端类型为准。
        /// </summary>
        private static System.Collections.Generic.HashSet<string> BuildContractInterfaces(Compilation compilation)
        {
            var set = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
            CollectContractInterfaces(compilation.Assembly.GlobalNamespace, set);
            // 引用程序集（含框架本体）也要收集——依赖声明可能指向其他程序集的服务契约
            foreach (var referenced in compilation.SourceModule.ReferencedAssemblySymbols)
            {
                CollectContractInterfaces(referenced.GlobalNamespace, set);
            }

            return set;
        }

        private static void CollectContractInterfaces(INamespaceSymbol ns, System.Collections.Generic.HashSet<string> set)
        {
            foreach (var member in ns.GetMembers())
            {
                if (member is INamedTypeSymbol type)
                {
                    foreach (var attr in type.GetAttributes())
                    {
                        var attrName = attr.AttributeClass?.ToDisplayString();
                        if (attrName == ProviderHandlerHostFullyQualifiedName)
                        {
                            if (attr.ConstructorArguments.Length != 0 &&
                                attr.ConstructorArguments[0].Value is INamedTypeSymbol contract &&
                                contract.TypeKind == TypeKind.Interface)
                            {
                                set.Add(contract.ToDisplayString());
                            }
                        }
                    }

                    if (type.ContainingNamespace != null && type.IsStatic)
                        CollectContractInterfaces(type, set); // 静态类内的嵌套类型
                }
                else if (member is INamespaceSymbol nested)
                {
                    CollectContractInterfaces(nested, set);
                }
            }
        }

        private static void CollectContractInterfaces(INamedTypeSymbol type, System.Collections.Generic.HashSet<string> set)
        {
            foreach (var nested in type.GetTypeMembers())
            {
                CollectContractInterfaces(nested, set);
            }
        }

        private static bool ImplementsInterface(ITypeSymbol typeSymbol, INamedTypeSymbol interfaceSymbol)
        {
            if (SymbolEqualityComparer.Default.Equals(typeSymbol, interfaceSymbol))
                return true;

            if (typeSymbol.BaseType != null && ImplementsInterface(typeSymbol.BaseType, interfaceSymbol))
                return true;

            foreach (var iface in typeSymbol.AllInterfaces)
            {
                if (SymbolEqualityComparer.Default.Equals(iface, interfaceSymbol))
                    return true;
            }

            return false;
        }

        private static void ReportDiagnostic(
            SymbolAnalysisContext context,
            AttributeData attr,
            INamedTypeSymbol typeSymbol,
            DiagnosticDescriptor rule,
            string argName)
        {
            var location = attr.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation()
                            ?? typeSymbol.Locations.FirstOrDefault();

            if (location == null)
                return;

            context.ReportDiagnostic(Diagnostic.Create(rule, location, argName));
        }
    }
}
