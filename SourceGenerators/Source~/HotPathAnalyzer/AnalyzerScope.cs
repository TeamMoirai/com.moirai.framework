using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Moirai.Atropos.SourceGenerators
{
    /// <summary>
    /// 分析器共享的作用域判定：被分析程序集（可配置）、测试程序集与「0-Alloc 面宿主」家族。
    /// </summary>
    /// <remarks>
    /// 被分析程序集经 <c>.editorconfig</c> 的 <c>moirai_analyzed_assemblies</c> 配置（分号或逗号分隔，条目以 <c>*</c> 结尾按前缀匹配），
    /// 由 <c>GameAppSettings</c> 的「静态分析」分组写入；未配置时默认只分析本框架 <c>Moirai.Atropos*</c> 且排除测试程序集。 <br />
    /// 之所以不读 <c>GameAppSettings</c> 资产本体：分析器运行在编译器进程里，看不到 Unity 资产；<c>.editorconfig</c> 是唯一跨进程的编译期通道。
    /// </remarks>
    internal static class AnalyzerScope
    {
        /// <summary>配置项键名（.editorconfig）。</summary>
        internal const string AnalyzedAssembliesOption = "moirai_analyzed_assemblies";

        /// <summary>未配置时的默认分析范围（本框架，前缀匹配）。</summary>
        internal const string DefaultAnalyzedAssemblies = "Moirai.Atropos*";

        /// <summary>框架命名空间（宿主类型必须声明在此命名空间下才按家族判定）。</summary>
        internal const string FrameworkNamespace = "Moirai.Atropos";

        /// <summary>
        /// 是否分析该程序集：先读配置项（全局，其次按语法树所属文件），未配置时退回默认范围。
        /// </summary>
        internal static bool IsAnalyzedAssembly(
            IAssemblySymbol? assembly,
            AnalyzerConfigOptionsProvider provider,
            SyntaxTree? tree)
        {
            if (assembly?.Name is not { } name)
                return false;

            if (TryGetConfigured(provider, tree, out var configured))
                return Matches(name, configured);

            // 未配置：默认本框架，测试程序集不参与
            return !IsTestAssembly(name) && Matches(name, DefaultAnalyzedAssemblies);
        }

        /// <summary>程序集名任一段等于 Test/Tests（序数忽略大小写）即视为测试程序集。</summary>
        internal static bool IsTestAssembly(string? assemblyName)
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

        /// <summary>
        /// 是否 0-Alloc 面宿主上的方法：服务/处理器家族、门面静态类，或任意类型里的显式接口实现（按声明类型判定，不看方法实际调用频率）。
        /// </summary>
        internal static bool IsAnalyzedHost(IMethodSymbol method)
        {
            if (method.MethodKind == MethodKind.ExplicitInterfaceImplementation
                || method.ExplicitInterfaceImplementations.Length > 0)
                return true;

            var type = method.ContainingType;
            if (type == null)
                return false;

            if (DerivesFromFrameworkLifecycle(type))
                return true;

            if (ImplementsIService(type))
                return true;

            return type.IsStatic && type.Name.EndsWith("Service", StringComparison.Ordinal);
        }

        /// <summary>基类链上是否出现 HandlerBase / ServiceBase / ServiceMono&lt;T&gt;。</summary>
        internal static bool DerivesFromFrameworkLifecycle(INamedTypeSymbol type)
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

        /// <summary>类型是否实现 <c>Moirai.Atropos.IService</c>。</summary>
        internal static bool ImplementsIService(INamedTypeSymbol type)
        {
            foreach (var interfaceType in type.AllInterfaces)
            {
                if (IsFrameworkType(interfaceType, "IService", 0))
                    return true;
            }

            return false;
        }

        /// <summary>按名字、元数与命名空间匹配框架类型。</summary>
        internal static bool IsFrameworkType(INamedTypeSymbol type, string name, int arity)
        {
            var definition = type.OriginalDefinition;
            return definition.Name == name
                && definition.Arity == arity
                && definition.ContainingNamespace?.ToDisplayString() == FrameworkNamespace;
        }

        private static bool TryGetConfigured(
            AnalyzerConfigOptionsProvider provider,
            SyntaxTree? tree,
            out string value)
        {
            if (provider.GlobalOptions.TryGetValue(AnalyzedAssembliesOption, out var global)
                && !string.IsNullOrWhiteSpace(global))
            {
                value = global!;
                return true;
            }

            if (tree != null)
            {
                var options = provider.GetOptions(tree);
                if (options.TryGetValue(AnalyzedAssembliesOption, out var scoped)
                    && !string.IsNullOrWhiteSpace(scoped))
                {
                    value = scoped!;
                    return true;
                }
            }

            value = string.Empty;
            return false;
        }

        /// <summary>多个条目（<c>;</c> 或 <c>,</c> 分隔）；以 <c>*</c> 结尾按前缀匹配，其余按全名精确匹配。</summary>
        private static bool Matches(string assemblyName, string configured)
        {
            foreach (var raw in configured.Split(';', ','))
            {
                var entry = raw.Trim();
                if (entry.Length == 0)
                    continue;

                if (entry.EndsWith("*", StringComparison.Ordinal))
                {
                    if (assemblyName.StartsWith(entry.Substring(0, entry.Length - 1), StringComparison.Ordinal))
                        return true;
                }
                else if (string.Equals(entry, assemblyName, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
