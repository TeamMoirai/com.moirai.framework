using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Moirai.Atropos.SourceGenerators
{
    /// <summary>
    /// 为标记 <c>[ProviderHandlerHost(typeof(THandler))]</c> 的 partial class 生成处理器装配成员。 <br />
    /// 服务契约（接口）：读面走 <c>AppServiceCache&lt;T&gt;</c> + 懒装配冷路径，装配即容器注册； <br />
    /// 类契约（工具处理器）：沿用 <c>s_Handler</c> 静态槽与直驱生命周期（Internal_Init/Internal_Shutdown）。
    /// </summary>
    /// <remarks>
    /// 生成的成员均为 static，但类声明沿用源类的修饰符（static 或非 static）。 <br />
    /// 默认工厂三档：声明默认处理器且结构合法时生成 <c>CreateDefaultHandler</c>（宿主手写工厂存在时跳过生成——手写生效，MA1004 提示冗余）； <br />
    /// 非法声明（未继承契约/抽象/无可访问无参构造）不生成工厂（MA1003 由分析器报告）；懒加载先调 <c>GetHandlerFromSettings</c>、返回 null 回退默认工厂； <br />
    /// 工厂链末端 null 抛 <see cref="System.InvalidOperationException"/>；工厂全缺（MA1001）时 <c>Handler.get</c> 抛该异常； <br />
    /// 仅声明 <c>GetHandlerFromSettings</c>（MA1002）时要求返回非空值。 <br />
    /// <see cref="Moirai.Atropos.ServiceBase"/> 后端（接口契约）：绑定即注册——冷路径构建实例后注册进 <br />
    /// <see cref="Moirai.Atropos.GameServices"/>（契约绑定）， <br />
    /// 读面只认 <c>AppServiceCache&lt;T&gt;</c>（默认世界引用 + <c>AppBindingVersion</c> 判失效），服务门面不再持有任何静态槽； <br />
    /// 服务门面的懒装配受 <c>GameServices.EnsureFacadeAssemblyAllowed</c> 约束（世界关闭中拒绝）， <br />
    /// <c>WarmHandler</c> 为免闸的组合根入口，只构建 + 注册、不回填槽。 <br />
    /// FrameworkHandler 后端（类契约，工具处理器）：不进容器，槽位一致性由 <c>Internal_UseHandler</c> 换入换出与 <c>ResetGeneratedStatics</c> 兜底。 <br />
    /// <c>Internal_UseHandler</c>（两族签名一致）：服务契约委托 <c>GameServices.SetAppServiceForTests</c>（默认世界 App 单契约替换）；类契约仍是纯槽位交换。
    /// </remarks>
    [Generator]
    public class ProviderHandlerHostGenerator : IIncrementalGenerator
    {
        /// <summary>生成代码里 new 声明默认处理器用的全限定显示格式（global:: 前缀防宿主命名空间遮蔽）。</summary>
        private static readonly SymbolDisplayFormat GlobalQualifiedNameFormat = new(
            globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Included,
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var provider = context.SyntaxProvider
                .ForAttributeWithMetadataName(
                    Constants.AttributeFullyQualifiedName,
                    predicate: static (node, _) => node is ClassDeclarationSyntax,
                    transform: static (ctx, _) =>
                    {
                        var classDecl = (ClassDeclarationSyntax)ctx.TargetNode;
                        var classSymbol = (INamedTypeSymbol)ctx.SemanticModel.GetDeclaredSymbol(classDecl)!;

                        // 特性 AllowMultiple=false，命中即唯一
                        var attributeData = ctx.Attributes[0];
                        var handlerType = (INamedTypeSymbol)attributeData.ConstructorArguments[0].Value!;

                        var hasUserCreateDefaultHandler = HasHandlerFactoryMethod(classSymbol, Constants.CreateDefaultHandlerMethodName, handlerType);
                        var hasGetHandlerFromSettings = HasHandlerFactoryMethod(classSymbol, Constants.GetHandlerFromSettingsMethodName, handlerType);
                        var declaredDefaultFqn = GetValidDeclaredDefaultFqn(attributeData, classSymbol, handlerType);

                        return new ProviderHandlerHostInfo(
                            classSymbol.Name,
                            classSymbol.ContainingNamespace.ToDisplayString(),
                            handlerType.Name,
                            handlerType.ToDisplayString(GlobalQualifiedNameFormat),
                            handlerType.TypeKind == TypeKind.Interface,
                            hasUserCreateDefaultHandler,
                            declaredDefaultFqn,
                            hasGetHandlerFromSettings,
                            classSymbol.IsStatic);
                    });

            context.RegisterSourceOutput(provider, static (spc, info) =>
            {
                // hint name 带命名空间：同一编译内两个不同命名空间下的同名宿主不再撞 hint（Roslyn 会因重复 hint 丢生成）。
                var hint = string.IsNullOrEmpty(info.Namespace)
                    ? $"{info.ClassName}.g.cs"
                    : $"{info.Namespace}.{info.ClassName}.g.cs";
                spc.AddSource(hint, GenerateCode(in info));
            });
        }

        private static string? GetValidDeclaredDefaultFqn(AttributeData attributeData, INamedTypeSymbol hostSymbol, INamedTypeSymbol handlerType)
        {
            if (attributeData.ConstructorArguments.Length < 2
                || attributeData.ConstructorArguments[1].Value is not INamedTypeSymbol declaredDefault)
            {
                return null;
            }

            // 与宿主同程序集时 internal/protected internal 亦可见；跨程序集仅 public 可实例化
            var sameAssembly = SymbolEqualityComparer.Default.Equals(declaredDefault.ContainingAssembly, hostSymbol.ContainingAssembly);
            return HandlerContract.IsValidDefaultHandler(declaredDefault, handlerType, sameAssembly, out _)
                ? declaredDefault.ToDisplayString(GlobalQualifiedNameFormat)
                : null;
        }

        private static bool HasHandlerFactoryMethod(INamedTypeSymbol classSymbol, string methodName, INamedTypeSymbol handlerType)
        {
            return classSymbol.GetMembers(methodName)
                .OfType<IMethodSymbol>()
                .Any(m => m.IsStatic
                    && !m.IsAbstract
                    && SymbolEqualityComparer.Default.Equals(m.ReturnType, handlerType)
                    && m.Parameters.IsEmpty);
        }

        /// <summary>
        /// 探针入口：对合成宿主信息直接产出宿主源码文本。
        /// </summary>
        /// <remarks>仅供 <c>Source~/ProviderHandlerHost.Probe</c> 断言发射形状，不进入生成管线。</remarks>
        /// <param name="info">合成的宿主信息。</param>
        /// <returns>与生成管线一致的发射文本。</returns>
        internal static string GenerateCodeForTesting(in ProviderHandlerHostInfo info) => GenerateCode(in info);

        private static string GenerateCode(in ProviderHandlerHostInfo info)
        {
            return info.IsServiceContract
                ? GenerateServiceHostCode(in info)
                : GenerateUtilityHostCode(in info);
        }

        /// <summary>
        /// 两族宿主共用的文件头：auto-generated 标记、usings、命名空间与类声明开头。
        /// </summary>
        private static void AppendHeader(StringBuilder sb, in ProviderHandlerHostInfo info, string classModifier)
        {
            sb.AppendLine("// <auto-generated>");
            sb.AppendLine("//   ProviderHandlerHost Source Generator — do not edit manually.");
            sb.AppendLine("// </auto-generated>");
            sb.AppendLine();
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Runtime.CompilerServices;");
            sb.AppendLine("using System.Threading;");
            sb.AppendLine();
            sb.AppendLine($"namespace {info.Namespace}");
            sb.AppendLine("{");
            sb.AppendLine($"    {classModifier} {info.ClassName}");
            sb.AppendLine("    {");
        }

        /// <summary>
        /// 声明默认处理器合法且宿主未手写工厂时，发射 CreateDefaultHandler（两族共用）。
        /// </summary>
        private static void AppendCreateDefaultHandler(StringBuilder sb, in ProviderHandlerHostInfo info)
        {
            if (info.DeclaredDefaultFqn == null || info.HasUserCreateDefaultHandler) return;

            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 创建默认处理器（settings 未配置时的代码兜底）。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"        internal static {info.HandlerTypeFqn} CreateDefaultHandler() => new {info.DeclaredDefaultFqn}();");
            sb.AppendLine();
        }

        /// <summary>
        /// 服务宿主尾部公共成员：失效钩子、服务基座守卫、只读 Peek 与测试接缝。
        /// </summary>
        private static void AppendServiceTail(StringBuilder sb, in ProviderHandlerHostInfo info)
        {
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 缓存失效钩子：处理器注销/销毁时由其 OnShutdown 调用（仅当缓存仍持该实例时定点失效）。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"        public static void InvalidateHandler({info.HandlerTypeFqn} handler)");
            sb.AppendLine($"            => global::Moirai.Atropos.AppServiceCache<{info.HandlerTypeFqn}>.InvalidateIf(handler);");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 取用服务基座视图：实例未派生自 <c>ServiceBase</c> 时带宿主名与契约名抬错，不抛裸转换异常。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        /// <param name=\"candidate\">待装配的后端实例。</param>");
            sb.AppendLine("        /// <returns>同一个实例的服务基座视图。</returns>");
            sb.AppendLine("        /// <exception cref=\"System.InvalidCastException\">实例未派生自服务基座。</exception>");
            sb.AppendLine("        private static global::Moirai.Atropos.ServiceBase RequireServiceBackend(object candidate)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (typeof(global::Moirai.Atropos.ServiceBase)");
            sb.AppendLine("                .IsInstanceOfType(candidate))");
            sb.AppendLine("            {");
            sb.AppendLine("                return (global::Moirai.Atropos.ServiceBase)candidate;");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine("            throw new InvalidCastException(");
            sb.AppendLine("                \"ProviderHandlerHost: '" + info.ClassName + "' contract '\"");
            sb.AppendLine("                + \"" + info.HandlerTypeName + "' \"");
            sb.AppendLine("                + \"backend must derive from ServiceBase, got \" ");
            sb.AppendLine("                + candidate.GetType().FullName + \".\");");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 读当前处理器：只读缓存、不触发装配——诊断与降级判据入口。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"        internal static {info.HandlerTypeFqn} Internal_PeekHandler()");
            sb.AppendLine($"            => global::Moirai.Atropos.AppServiceCache<{info.HandlerTypeFqn}>.GetOrNull();");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 测试接缝：替换默认世界 App 作用域上的本契约绑定并返回原绑定；传 null 解绑。");
            sb.AppendLine("        /// <para>注册/注销都会递增 AppBindingVersion，缓存自动失效；生产代码禁止调用。</para>");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"        internal static {info.HandlerTypeFqn} Internal_UseHandler({info.HandlerTypeFqn} next)");
            sb.AppendLine($"            => ({info.HandlerTypeFqn})global::Moirai.Atropos.GameServices.SetAppServiceForTests(typeof({info.HandlerTypeFqn}), next);");
        }

        /// <summary>
        /// 服务宿主装配体：工厂解析 + 服务基座守卫 + 容器注册（WarmHandler 与 LazyAssemble 共用的唯一装配路径）。
        /// </summary>
        private static void AppendAssembleBody(StringBuilder sb, in ProviderHandlerHostInfo info, bool hasFactory)
        {
            if (info.HasGetHandlerFromSettings)
            {
                sb.AppendLine("            var created = GetHandlerFromSettings();");
                sb.AppendLine($"            var preBound = global::Moirai.Atropos.AppServiceCache<{info.HandlerTypeFqn}>.GetOrNull();");
                sb.AppendLine("            if (preBound != null) return;");
                if (hasFactory)
                {
                    sb.AppendLine("            if (created == null)");
                    sb.AppendLine("            {");
                    sb.AppendLine("                created = CreateDefaultHandler();");
                    sb.AppendLine("            }");
                    sb.AppendLine("            if (created == null)");
                    sb.AppendLine("            {");
                    sb.AppendLine("                throw new InvalidOperationException(");
                    sb.AppendLine($"                    \"ProviderHandlerHost: '{info.ClassName}' GetHandlerFromSettings returned null and CreateDefaultHandler returned null.\");");
                    sb.AppendLine("            }");
                }
                else
                {
                    sb.AppendLine("            if (created == null)");
                    sb.AppendLine("            {");
                    sb.AppendLine("                throw new InvalidOperationException(");
                    sb.AppendLine($"                    \"ProviderHandlerHost: '{info.ClassName}' has no CreateDefaultHandler and GetHandlerFromSettings returned null. Configure the settings source.\");");
                    sb.AppendLine("            }");
                }
            }
            else
            {
                sb.AppendLine("            var created = CreateDefaultHandler();");
                sb.AppendLine("            if (created == null)");
                sb.AppendLine("            {");
                sb.AppendLine("                throw new InvalidOperationException(");
                sb.AppendLine($"                    \"ProviderHandlerHost: '{info.ClassName}' CreateDefaultHandler returned null.\");");
                sb.AppendLine("            }");
            }

            sb.AppendLine();
            sb.AppendLine("            // 绑定即注册：容器登记契约绑定，生命周期由容器拓扑驱动；读面经缓存看到注册结果。");
            sb.AppendLine("            var service = RequireServiceBackend(created);");
            sb.AppendLine("            _ = global::Moirai.Atropos.GameServices.RegisterService(");
            sb.AppendLine($"                service.Scope, typeof({info.HandlerTypeFqn}), service);");
        }

        // ═══════════════════════════════════════════════════════
        // 服务契约宿主（接口契约，进容器）
        // ═══════════════════════════════════════════════════════

        private static string GenerateServiceHostCode(in ProviderHandlerHostInfo info)
        {
            var hasFactory = info.HasUserCreateDefaultHandler || info.DeclaredDefaultFqn != null;
            var sb = new StringBuilder(4096);
            AppendHeader(sb, in info, info.IsStatic ? "static partial class" : "partial class");
            AppendCreateDefaultHandler(sb, in info);

            // 读面只认 AppServiceCache：门面不再持有任何静态槽
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// Handler 是否可用。只读缓存，不触发装配。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        public static bool IsValid");
            sb.AppendLine("        {");
            sb.AppendLine("            [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"            get => global::Moirai.Atropos.AppServiceCache<{info.HandlerTypeFqn}>.GetOrNull() != null;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 取就绪处理器；缓存落空时经懒装配按 settings 构建并注册（缓存 → 懒装配）。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        /// <returns>当前绑定的处理器实例。</returns>");
            sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"        private static {info.HandlerTypeFqn} RequireHandler()");
            sb.AppendLine($"            => global::Moirai.Atropos.AppServiceCache<{info.HandlerTypeFqn}>.GetOrNull() ?? LazyAssemble();");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 取当前处理器；缓存落空时经懒装配按 settings 构建并注册。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine($"        internal static {info.HandlerTypeFqn} Handler");
            sb.AppendLine("        {");
            sb.AppendLine("            [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"            get => global::Moirai.Atropos.AppServiceCache<{info.HandlerTypeFqn}>.GetOrNull() ?? LazyAssemble();");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 冷路径：过懒装配闸（世界关闭中/未就绪判红）→ WarmHandler（构建 + 注册）→ 重读缓存。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine($"        private static {info.HandlerTypeFqn} LazyAssemble()");
            sb.AppendLine("        {");
            sb.AppendLine($"            global::Moirai.Atropos.GameServices.EnsureFacadeAssemblyAllowed(\"{info.ClassName}\");");
            sb.AppendLine("            WarmHandler();");
            sb.AppendLine($"            var assembled = global::Moirai.Atropos.AppServiceCache<{info.HandlerTypeFqn}>.GetOrNull();");
            sb.AppendLine("            if (assembled != null) return assembled;");
            sb.AppendLine();
            sb.AppendLine("            throw new InvalidOperationException(");
            sb.AppendLine($"                \"ProviderHandlerHost: '{info.ClassName}' lazy assembly did not register a handler for '{info.HandlerTypeName}'.\");");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 按 settings 构建（null 回退默认工厂）并注册为 App 服务；不回填任何静态槽。组合根在入图期调用（免闸）。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        internal static void WarmHandler()");
            sb.AppendLine("        {");
            if (info.HasGetHandlerFromSettings || hasFactory)
            {
                AppendAssembleBody(sb, in info, hasFactory);
            }
            else
            {
                sb.AppendLine("            throw new InvalidOperationException(");
                sb.AppendLine($"                \"ProviderHandlerHost: '{info.ClassName}' has no CreateDefaultHandler or GetHandlerFromSettings, configure the settings source before use.\");");
            }

            sb.AppendLine("        }");
            sb.AppendLine();
            AppendServiceTail(sb, in info);
            sb.AppendLine("    }");
            sb.AppendLine("}");
            sb.AppendLine();

            return sb.ToString();
        }

        // ═══════════════════════════════════════════════════════
        // 类契约工具宿主（FrameworkHandler，直驱生命周期，不进容器）
        // ═══════════════════════════════════════════════════════

        private static string GenerateUtilityHostCode(in ProviderHandlerHostInfo info)
        {
            var hasFactory = info.HasUserCreateDefaultHandler || info.DeclaredDefaultFqn != null;
            var sb = new StringBuilder(4096);
            AppendHeader(sb, in info, info.IsStatic ? "static partial class" : "partial class");
            AppendCreateDefaultHandler(sb, in info);

            sb.AppendLine($"        private static volatile {info.HandlerTypeFqn} s_Handler;");
            sb.AppendLine("        // 仅在共享初始化锁内访问；工厂阶段不置位，允许重入装配；注册阶段置位（容器 OnInit 重入即抛）。");
            sb.AppendLine("        private static bool s_InitializingHandler;");
            sb.AppendLine("        // 开发期「未就绪读」一次性告警闸：Peek 落空时置位；仅编辑器/开发构建参与读写（Release 无此字段）。");
            sb.AppendLine("        private static volatile bool s_UnreadyReadReported;");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// Handler 是否可用。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        public static bool IsValid");
            sb.AppendLine("        {");
            sb.AppendLine("            [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine("            get => s_Handler != null;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 取就绪处理器；未就绪时抛 <see cref=\"Moirai.Atropos.GameException\"/>（写路径 fail-fast——禁止静默降级）。");
            sb.AppendLine("        /// <para>读 <c>s_Handler</c> 不触发懒加载：处理器未装配时立即失败，避免写操作静默丢档。</para>");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        /// <returns>已就绪的处理器实例。</returns>");
            sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"        private static {info.HandlerTypeFqn} RequireHandler()");
            sb.AppendLine("        {");
            sb.AppendLine("            var handler = s_Handler;");
            sb.AppendLine("            if (handler == null)");
            sb.AppendLine("            {");
            sb.AppendLine("                throw new Moirai.Atropos.GameException(");
            sb.AppendLine($"                    \"ProviderHandlerHost: '{info.ClassName}' handler is not ready. Register and initialize the service before writing.\");");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine("            return handler;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine($"        internal static {info.HandlerTypeFqn} Handler");
            sb.AppendLine("        {");
            sb.AppendLine("            [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine("            get => ResolveHandler(false);");
            sb.AppendLine("            set => AssignHandler(value);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private static " + info.HandlerTypeFqn + " ResolveHandler(bool preInitAllowed)");
            sb.AppendLine("        {");
            sb.AppendLine("            var handler = s_Handler;");
            sb.AppendLine("            if (handler != null)");
            sb.AppendLine("            {");
            sb.AppendLine("                return handler;");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine("            // 两族宿主共用 HandlerBase 上的一把可重入锁，避免跨宿主同步依赖导致宿主锁逆序。");
            sb.AppendLine("            lock (global::Moirai.Atropos.HandlerBase.InitializationLock)");
            sb.AppendLine("            {");
            sb.AppendLine("                handler = s_Handler;");
            sb.AppendLine("                if (handler != null) return handler;");
            sb.AppendLine("                if (s_InitializingHandler)");
            sb.AppendLine("                {");
            sb.AppendLine("                    throw new InvalidOperationException(");
            sb.AppendLine($"                        \"ProviderHandlerHost: '{info.ClassName}' recursive handler initialization is not allowed.\");");
            sb.AppendLine("                }");
            sb.AppendLine();

            if (hasFactory || info.HasGetHandlerFromSettings)
            {
                sb.AppendLine(info.HasGetHandlerFromSettings
                    ? "                var created = GetHandlerFromSettings();"
                    : "                var created = CreateDefaultHandler();");
                sb.AppendLine("                handler = s_Handler;");
                sb.AppendLine("                if (handler != null) return handler;");
                if (hasFactory && info.HasGetHandlerFromSettings)
                {
                    sb.AppendLine("                if (created == null)");
                    sb.AppendLine("                {");
                    sb.AppendLine("                    created = CreateDefaultHandler();");
                    sb.AppendLine("                    handler = s_Handler;");
                    sb.AppendLine("                    if (handler != null) return handler;");
                    sb.AppendLine("                }");
                }

                sb.AppendLine("                if (created == null)");
                sb.AppendLine("                {");
                sb.AppendLine("                    throw new InvalidOperationException(");
                if (!hasFactory)
                {
                    sb.AppendLine($"                            \"ProviderHandlerHost: '{info.ClassName}' has no CreateDefaultHandler and GetHandlerFromSettings returned null. Set Handler manually or configure the settings source.\");");
                }
                else
                {
                    sb.AppendLine(info.HasGetHandlerFromSettings
                        ? $"                            \"ProviderHandlerHost: '{info.ClassName}' GetHandlerFromSettings returned null and CreateDefaultHandler returned null.\");"
                        : $"                            \"ProviderHandlerHost: '{info.ClassName}' CreateDefaultHandler returned null.\");");
                }

                sb.AppendLine("                }");
                sb.AppendLine();
                sb.AppendLine("                s_InitializingHandler = true;");
                sb.AppendLine("                try");
                sb.AppendLine("                {");
                sb.AppendLine("                    ((global::Moirai.Atropos.FrameworkHandler)created).Internal_Init();");
                sb.AppendLine("                    s_Handler = created;");
                sb.AppendLine("                    return created;");
                sb.AppendLine("                }");
                sb.AppendLine("                finally");
                sb.AppendLine("                {");
                sb.AppendLine("                    s_InitializingHandler = false;");
                sb.AppendLine("                }");
            }
            else
            {
                sb.AppendLine("                throw new InvalidOperationException(");
                sb.AppendLine($"                    \"ProviderHandlerHost: '{info.ClassName}' has no CreateDefaultHandler or GetHandlerFromSettings, set Handler manually before use.\");");
            }

            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private static void AssignHandler(" + info.HandlerTypeFqn + " value)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (value == null)");
            sb.AppendLine("            {");
            sb.AppendLine("                throw new ArgumentNullException(nameof(value));");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine("            lock (global::Moirai.Atropos.HandlerBase.InitializationLock)");
            sb.AppendLine("            {");
            sb.AppendLine("                var previous = s_Handler;");
            sb.AppendLine("                if (ReferenceEquals(previous, value)) return;");
            sb.AppendLine("                if (s_InitializingHandler)");
            sb.AppendLine("                {");
            sb.AppendLine("                    throw new InvalidOperationException(");
            sb.AppendLine($"                        \"ProviderHandlerHost: '{info.ClassName}' recursive handler initialization is not allowed.\");");
            sb.AppendLine("                }");
            sb.AppendLine();
            sb.AppendLine("                s_InitializingHandler = true;");
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine("                    ((global::Moirai.Atropos.FrameworkHandler)value).Internal_Init();");
            sb.AppendLine("                    s_Handler = value;");
            sb.AppendLine("                }");
            sb.AppendLine("                finally");
            sb.AppendLine("                {");
            sb.AppendLine("                    s_InitializingHandler = false;");
            sb.AppendLine("                }");
            sb.AppendLine("                ((global::Moirai.Atropos.FrameworkHandler)previous)?.Internal_Shutdown();");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 缓存失效钩子：处理器注销/销毁时由其 OnShutdown 调用。");
            sb.AppendLine("        /// <para>仅当槽位仍持该实例时清槽——先换新后关旧的替换序里，旧实例的失效不会误清后继缓存。</para>");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"        public static void InvalidateHandler({info.HandlerTypeFqn} handler)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (ReferenceEquals(s_Handler, handler))");
            sb.AppendLine("            {");
            sb.AppendLine("                s_Handler = null;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>读当前处理器：不触发懒加载；未就绪即读在编辑器/开发构建一次性告警（聚合去重，Release 静默）。</summary>");
            sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"        internal static {info.HandlerTypeFqn} Internal_PeekHandler()");
            sb.AppendLine("        {");
            sb.AppendLine("            var handler = s_Handler;");
            sb.AppendLine("#if UNITY_EDITOR || DEVELOPMENT_BUILD");
            sb.AppendLine("            if (handler == null && !s_UnreadyReadReported)");
            sb.AppendLine("            {");
            sb.AppendLine("                s_UnreadyReadReported = true;");
            sb.AppendLine("                global::Moirai.Atropos.LogUtility.Warning(");
            sb.AppendLine($"                    \"Facade unready read: '{info.ClassName}' handler accessed before registration/initialization - read degraded to null/default. (reported once per facade)\");");
            sb.AppendLine("            }");
            sb.AppendLine("#endif");
            sb.AppendLine("            return handler;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 换入处理器并返回原值，允许传 null；不注册、不初始化也不关停原处理器。");
            sb.AppendLine("        /// <para>框架内部门面与测试用它做无损换入换出，用完请把原值换回去。</para>");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        [MethodImpl(MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"        internal static {info.HandlerTypeFqn} Internal_UseHandler({info.HandlerTypeFqn} next) => Interlocked.Exchange(ref s_Handler, next);");
            sb.AppendLine();
            sb.AppendLine("        // 关闭 Domain Reload 的编辑器工作流下，静态 s_Handler 会跨 Play 会话残留并指向上一局已销毁的");
            sb.AppendLine("        // Unity 对象；优雅退出路径由各服务 OnShutdown 置空兜底，这里覆盖异常退出等未经关停的场景。");
            sb.AppendLine("        // 仅编辑器生效：Player 构建进程生命周期与会话一致，不存在残留窗口。");
            sb.AppendLine();
            sb.AppendLine("#if UNITY_EDITOR");
            sb.AppendLine("        /// <summary>");
            sb.AppendLine("        /// 编辑器兼容：进入 Play 时清空上一会话残留的处理器引用（关闭 Domain Reload 工作流）。");
            sb.AppendLine("        /// </summary>");
            sb.AppendLine("        [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]");
            sb.AppendLine("        private static void ResetGeneratedStatics()");
            sb.AppendLine("        {");
            sb.AppendLine("            s_Handler = null;");
            sb.AppendLine("            s_InitializingHandler = false;");
            sb.AppendLine("            s_UnreadyReadReported = false;");
            sb.AppendLine("        }");
            sb.AppendLine("#endif");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            sb.AppendLine();

            return sb.ToString();
        }

        /// <summary>
        /// 单枚宿主的发射输入：类名、命名空间、契约类型与服务/类契约归属。
        /// </summary>
        /// <remarks>发射文本只依赖这些字符串与布尔，不依赖语义模型。</remarks>
        internal readonly struct ProviderHandlerHostInfo
        {
            /// <summary>宿主类名（生成的分部类与异常正文用）。</summary>
            public readonly string ClassName;

            /// <summary>宿主命名空间。</summary>
            public readonly string Namespace;

            /// <summary>处理器契约类型的简名（槽位与成员签名用）。</summary>
            public readonly string HandlerTypeName;

            /// <summary>处理器契约类型的全限定名（容器注册键用）。</summary>
            public readonly string HandlerTypeFqn;

            /// <summary>契约是接口（服务后端，进容器）还是类（工具处理器，直驱）。</summary>
            public readonly bool IsServiceContract;

            /// <summary>宿主是否自带手写兜底工厂。</summary>
            public readonly bool HasUserCreateDefaultHandler;

            /// <summary>声明默认的合法全限定名；不可用工厂时为 null。</summary>
            public readonly string? DeclaredDefaultFqn;

            /// <summary>宿主是否提供 settings 来源工厂。</summary>
            public readonly bool HasGetHandlerFromSettings;

            /// <summary>宿主是否为 static 类（决定 WarmHandler 预热入口是否发射）。</summary>
            public readonly bool IsStatic;

            public ProviderHandlerHostInfo(string className, string @namespace, string handlerTypeName, string handlerTypeFqn, bool isServiceContract, bool hasUserCreateDefaultHandler, string? declaredDefaultFqn, bool hasGetHandlerFromSettings, bool isStatic)
            {
                ClassName = className;
                Namespace = @namespace;
                HandlerTypeName = handlerTypeName;
                HandlerTypeFqn = handlerTypeFqn;
                IsServiceContract = isServiceContract;
                HasUserCreateDefaultHandler = hasUserCreateDefaultHandler;
                DeclaredDefaultFqn = declaredDefaultFqn;
                HasGetHandlerFromSettings = hasGetHandlerFromSettings;
                IsStatic = isStatic;
            }
        }
    }
}
