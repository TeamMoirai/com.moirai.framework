using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Moirai.Atropos.SourceGenerators
{
    /// <summary>
    /// 诊断分析器（MA2003）：编译期校验 [ServiceDependency] 声明的服务依赖图是否存在环。 <br />
    /// 运行期只会在 <c>ServiceWorld.Initialize</c> 的拓扑排序里抛 <c>GameException</c> fail-fast；本分析器把该失败提前到编译期。 <br />
    /// 建图语义与运行期读取方式一致：<c>ServiceWorld.GetDeclaredDependencies</c> 用 <c>GetCustomAttributes(..., inherit: false)</c>， <br />
    /// 只看类型自身的声明——继承来的 [ServiceDependency] 不参与建图。
    /// </summary>
    /// <remarks>
    /// 节点 = 声明了 [ServiceDependency] 的非抽象类；边 = 类型 → 其每个声明依赖的提供者。 <br />
    /// 提供者解析：类依赖取自身（抽象类取其声明了依赖的非抽象派生类）；接口依赖取可赋值到该接口、且声明了依赖的非抽象类。 <br />
    /// 解析不到提供者时不连边（MA2001 已对非法依赖类型报错，不重复）。 <br />
    /// 程序集引用关系本身无环，跨程序集不可能闭环——引用程序集里的服务类型经依赖符号按需入图（不遍历元数据程序集）， <br />
    /// 它只能出现在通往本地节点的路径上，不可能是环路成员，故候选提供者只取当前编译单元内的声明类。
    /// </remarks>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ServiceDependencyGraphAnalyzer : DiagnosticAnalyzer
    {
        /// <summary>MA2003: 服务依赖存在循环。</summary>
        public static readonly DiagnosticDescriptor CyclicServiceDependencyRule = new DiagnosticDescriptor(
            id: "MA2003",
            title: "服务依赖存在循环",
            messageFormat: "服务依赖存在循环：{0}。配置为这些后端时 ServiceWorld.Initialize 会 fail-fast 抛出 GameException，服务无法完成初始化；请拆出被依赖的能力，或删除环中的一条 [ServiceDependency] 声明",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Cyclic [ServiceDependency] declarations deadlock ServiceWorld.Initialize at runtime. Each cycle is reported once, located at the [ServiceDependency] attribute of its canonical declaring type.");

        private const string IServiceFullyQualifiedName = "Moirai.Atropos.IService";
        private const string ServiceDependencyAttributeFullyQualifiedName = "Moirai.Atropos.ServiceDependencyAttribute";

        /// <summary>单个编译最多报告的环数（防御性上限，正常服务图远达不到）。</summary>
        private const int MaxReportedCycles = 32;

        /// <summary>消息里最多展示的跳数。</summary>
        private const int MaxCycleHops = 6;

        /// <summary>单个编译的 DFS 步数预算（稀疏图远达不到，用于兜底病态输入）。</summary>
        private const int MaxSearchSteps = 200000;

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
            => ImmutableArray.Create(CyclicServiceDependencyRule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterCompilationStartAction(OnCompilationStart);
        }

        private static void OnCompilationStart(CompilationStartAnalysisContext context)
        {
            // 符号动作按类型并发执行，收集到的就是「当前编译单元里声明了依赖的非抽象类」
            var declaringClasses = new ConcurrentBag<INamedTypeSymbol>();

            context.RegisterSymbolAction(symbolContext =>
            {
                var type = (INamedTypeSymbol)symbolContext.Symbol;
                if (type.TypeKind != TypeKind.Class || type.IsAbstract)
                    return;

                if (!DeclaresDependency(type))
                    return;

                declaringClasses.Add(type);
            }, SymbolKind.NamedType);

            context.RegisterCompilationEndAction(endContext =>
            {
                if (declaringClasses.IsEmpty)
                    return;

                // 未引用框架程序集时无从判定服务依赖（MA2001 同样跳过）
                var iServiceSymbol = endContext.Compilation.GetTypeByMetadataName(IServiceFullyQualifiedName);
                if (iServiceSymbol == null)
                    return;

                var graph = new DependencyGraph(iServiceSymbol, declaringClasses);
                graph.Build();
                graph.Report(endContext);
            });
        }

        #region 依赖声明的符号读取 [DECLARATION READING]

        private static bool DeclaresDependency(INamedTypeSymbol type)
        {
            foreach (var attr in type.GetAttributes())
            {
                if (IsServiceDependencyAttribute(attr))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 读取类型自身声明的全部依赖类型（多特性、特性内多类型都展开，保持声明顺序）。
        /// </summary>
        private static ImmutableArray<INamedTypeSymbol> ReadDependencies(INamedTypeSymbol type)
        {
            ImmutableArray<INamedTypeSymbol>.Builder? builder = null;

            foreach (var attr in type.GetAttributes())
            {
                if (!IsServiceDependencyAttribute(attr))
                    continue;

                foreach (var argument in attr.ConstructorArguments)
                {
                    // params Type[] → 一个数组实参；单类型声明也可能以 Type 实参出现
                    if (argument.Kind == TypedConstantKind.Array)
                    {
                        foreach (var value in argument.Values)
                        {
                            if (value.Value is not INamedTypeSymbol dependency)
                                continue;

                            builder ??= ImmutableArray.CreateBuilder<INamedTypeSymbol>();
                            builder.Add(dependency);
                        }
                    }
                    else if (argument.Value is INamedTypeSymbol single)
                    {
                        builder ??= ImmutableArray.CreateBuilder<INamedTypeSymbol>();
                        builder.Add(single);
                    }
                }
            }

            return builder?.ToImmutable() ?? ImmutableArray<INamedTypeSymbol>.Empty;
        }

        /// <summary>依赖特性的语法位置（诊断落点）；引用程序集里的类型没有语法位置，返回 null。</summary>
        private static Location? FindDependencyLocation(INamedTypeSymbol type)
        {
            foreach (var attr in type.GetAttributes())
            {
                if (!IsServiceDependencyAttribute(attr))
                    continue;

                var syntaxReference = attr.ApplicationSyntaxReference;
                if (syntaxReference != null)
                    return syntaxReference.GetSyntax().GetLocation();
            }

            return null;
        }

        private static bool IsServiceDependencyAttribute(AttributeData attr)
            => attr.AttributeClass?.ToDisplayString() == ServiceDependencyAttributeFullyQualifiedName;

        #endregion

        #region 依赖图 [DEPENDENCY GRAPH]

        private sealed class Node
        {
            public Node(INamedTypeSymbol symbol)
            {
                Symbol = symbol;
                Key = symbol.ToDisplayString();
                Display = symbol.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                Location = FindDependencyLocation(symbol);
                Dependencies = ReadDependencies(symbol);
            }

            /// <summary>类型符号。</summary>
            public INamedTypeSymbol Symbol { get; }

            /// <summary>全限定名，用于规范化排序与环去重。</summary>
            public string Key { get; }

            /// <summary>消息里展示的短名。</summary>
            public string Display { get; }

            /// <summary>[ServiceDependency] 特性的语法位置；引用程序集里为 null。</summary>
            public Location? Location { get; }

            /// <summary>自身声明的依赖类型。</summary>
            public ImmutableArray<INamedTypeSymbol> Dependencies { get; }

            /// <summary>出边（提供者中的「声明了依赖的类」）。</summary>
            public List<Node> Edges { get; } = new List<Node>();

            public bool EdgesResolved { get; set; }
        }

        private sealed class DependencyGraph
        {
            private readonly INamedTypeSymbol _iServiceSymbol;
            private readonly List<INamedTypeSymbol> _declaringClasses;
            private readonly Dictionary<INamedTypeSymbol, Node> _nodes
                = new Dictionary<INamedTypeSymbol, Node>(SymbolEqualityComparer.Default);
            private readonly Queue<Node> _pending = new Queue<Node>();
            private readonly Dictionary<INamedTypeSymbol, List<INamedTypeSymbol>> _providers
                = new Dictionary<INamedTypeSymbol, List<INamedTypeSymbol>>(SymbolEqualityComparer.Default);
            private readonly List<Node> _path = new List<Node>();
            private readonly HashSet<Node> _onPath = new HashSet<Node>();
            private readonly HashSet<string> _seenCycles = new HashSet<string>(StringComparer.Ordinal);
            private readonly List<Diagnostic> _diagnostics = new List<Diagnostic>();
            private int _searchSteps;

            public DependencyGraph(INamedTypeSymbol iServiceSymbol, IEnumerable<INamedTypeSymbol> declaringClasses)
            {
                _iServiceSymbol = iServiceSymbol;
                _declaringClasses = declaringClasses.ToList();

                foreach (var symbol in _declaringClasses)
                    Enqueue(symbol);
            }

            /// <summary>逐个节点解析出边；解析过程中新发现的提供者会入队继续解析。</summary>
            public void Build()
            {
                while (_pending.Count > 0)
                    ResolveEdges(_pending.Dequeue());
            }

            /// <summary>按全限定名逐一 DFS，报告规范化后不重复的环。</summary>
            public void Report(CompilationAnalysisContext context)
            {
                if (_nodes.Count == 0)
                    return;

                var ordered = _nodes.Values.OrderBy(node => node.Key, StringComparer.Ordinal).ToList();
                foreach (var root in ordered)
                {
                    if (_diagnostics.Count >= MaxReportedCycles || _searchSteps >= MaxSearchSteps)
                        break;

                    _path.Clear();
                    _onPath.Clear();
                    Dfs(root, root.Key);
                }

                foreach (var diagnostic in _diagnostics)
                    context.ReportDiagnostic(diagnostic);
            }

            private void Dfs(Node node, string rootKey)
            {
                if (_searchSteps++ >= MaxSearchSteps)
                    return;

                _path.Add(node);
                _onPath.Add(node);

                foreach (var next in node.Edges)
                {
                    if (_onPath.Contains(next))
                    {
                        ReportCycle(_path.IndexOf(next));
                    }
                    else if (string.CompareOrdinal(next.Key, rootKey) >= 0)
                    {
                        // 只从「环上全限定名最小」的节点出发枚举，等价于按规范化旋转去重
                        Dfs(next, rootKey);
                    }
                }

                _path.RemoveAt(_path.Count - 1);
                _onPath.Remove(node);
            }

            private void ReportCycle(int startIndex)
            {
                int count = _path.Count - startIndex;
                var cycle = new List<Node>(count);
                for (int i = 0; i < count; i++)
                    cycle.Add(_path[startIndex + i]);

                // 规范化旋转：全限定名字典序最小的成员排在首位，保证同一个环只报一次
                int minIndex = 0;
                for (int i = 1; i < cycle.Count; i++)
                {
                    if (string.CompareOrdinal(cycle[i].Key, cycle[minIndex].Key) < 0)
                        minIndex = i;
                }

                var canonical = new List<Node>(count);
                for (int i = 0; i < count; i++)
                    canonical.Add(cycle[(minIndex + i) % count]);

                var cycleKey = string.Join("\u001f", canonical.Select(node => node.Key));
                if (!_seenCycles.Add(cycleKey))
                    return;

                if (_diagnostics.Count >= MaxReportedCycles)
                    return;

                // 诊断落点：环上全限定名最小、且在本编译单元里有 [ServiceDependency] 语法的成员
                Node? anchor = null;
                foreach (var node in canonical)
                {
                    if (node.Location == null)
                        continue;

                    if (anchor == null || string.CompareOrdinal(node.Key, anchor.Key) < 0)
                        anchor = node;
                }

                if (anchor == null)
                    return;

                _diagnostics.Add(Diagnostic.Create(
                    CyclicServiceDependencyRule, anchor.Location, FormatCycle(canonical, anchor)));
            }

            private static string FormatCycle(List<Node> canonical, Node anchor)
            {
                int start = canonical.IndexOf(anchor);
                int shown = Math.Min(canonical.Count, MaxCycleHops);

                var parts = new List<string>(shown + 1);
                for (int i = 0; i < shown; i++)
                    parts.Add(canonical[(start + i) % canonical.Count].Display);

                // 环路闭合：A -> B -> A；超过展示上限时截断，避免消息膨胀
                parts.Add(canonical.Count <= MaxCycleHops ? parts[0] : "...");
                return string.Join(" -> ", parts);
            }

            private Node Enqueue(INamedTypeSymbol symbol)
            {
                if (_nodes.TryGetValue(symbol, out var existing))
                    return existing;

                var node = new Node(symbol);
                _nodes[symbol] = node;
                _pending.Enqueue(node);
                return node;
            }

            private void ResolveEdges(Node node)
            {
                if (node.EdgesResolved)
                    return;

                node.EdgesResolved = true;

                if (node.Dependencies.IsEmpty)
                    return;

                var targets = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
                foreach (var dependency in node.Dependencies)
                {
                    var providers = ResolveProviders(dependency);
                    for (int i = 0; i < providers.Count; i++)
                    {
                        var provider = providers[i];

                        // 未声明依赖的提供者没有出边，不可能落在环上，不入图
                        if (!IsDeclaringClass(provider))
                            continue;

                        if (!targets.Add(provider))
                            continue;

                        node.Edges.Add(Enqueue(provider));
                    }
                }
            }

            /// <summary>
            /// 解析依赖类型的提供者集合：类 → 自身（抽象类 → 声明依赖的非抽象派生类）；接口 → 可赋值且声明依赖的非抽象类。 <br />
            /// [ProviderHandlerHost] 的默认实现参数无需单独扫描：它若声明了依赖，已落在「可赋值到契约 + 声明依赖」集合里； <br />
            /// 若未声明依赖则没有出边，不可能落在环上。
            /// </summary>
            private List<INamedTypeSymbol> ResolveProviders(INamedTypeSymbol dependency)
            {
                if (_providers.TryGetValue(dependency, out var cached))
                    return cached;

                var providers = new List<INamedTypeSymbol>();

                switch (dependency.TypeKind)
                {
                    case TypeKind.Class:
                        // 非服务类型由 MA2001 负责，不连边
                        if (Implements(dependency, _iServiceSymbol))
                        {
                            if (dependency.IsAbstract)
                            {
                                foreach (var candidate in _declaringClasses)
                                {
                                    if (!candidate.IsAbstract && DerivesFrom(candidate, dependency))
                                        providers.Add(candidate);
                                }
                            }
                            else
                            {
                                providers.Add(dependency);
                            }
                        }

                        break;

                    case TypeKind.Interface:
                        foreach (var candidate in _declaringClasses)
                        {
                            if (!candidate.IsAbstract && Implements(candidate, dependency))
                                providers.Add(candidate);
                        }

                        break;
                }

                _providers[dependency] = providers;
                return providers;
            }

            private static bool IsDeclaringClass(INamedTypeSymbol type)
                => type.TypeKind == TypeKind.Class && !type.IsAbstract && DeclaresDependency(type);

            private static bool Implements(ITypeSymbol type, INamedTypeSymbol contract)
            {
                foreach (var implemented in type.AllInterfaces)
                {
                    if (SymbolEqualityComparer.Default.Equals(implemented, contract))
                        return true;
                }

                return false;
            }

            private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol baseType)
            {
                for (var current = type.BaseType; current != null; current = current.BaseType)
                {
                    if (SymbolEqualityComparer.Default.Equals(current, baseType))
                        return true;
                }

                return false;
            }
        }

        #endregion
    }
}
