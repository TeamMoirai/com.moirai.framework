using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Moirai.Atropos.UI.SourceGenerators
{
    /// <summary>
    /// 窗口注册生成器：扫描 <c>[Window]</c> 标注的 <c>Moirai.Atropos.UI.Contracts.UIWindow</c> 派生类，
    /// 把描述符与编译期工厂写进 <c>UIWindowModuleInit</c> 模块初始化器。
    /// </summary>
    /// <remarks>
    /// 登记跑在模块初始化期：运行期开窗只查 <c>Moirai.Atropos.UI.Core.UIWindowRegistry</c> 表取工厂与元数据，
    /// 不再走 <c>Activator</c> 与特性反射（IL2CPP 同构）。<br />
    /// 形状非法（非窗口类 / 缺可访问无参构造 / 抽象或泛型 / 嵌套不可达）一律 Error：放过去等于交付一个开窗即炸的注册。<br />
    /// <c>ModuleInitializerAttribute</c> 缺失补丁不由本生成器发射：Unity 自带源生成器在编译单元缺定义时
    /// 已补同程序集副本；再发一份会与旧框架 <c>SaveModuleInitializerShimGenerator</c> 在迁移期同程序集撞 CS0101。<br />
    /// 生成初始化器类名 <c>UIWindowModuleInit</c>。
    /// </remarks>
    [Generator(LanguageNames.CSharp)]
    public sealed class UIWindowRegistryGenerator : IIncrementalGenerator
    {
        /// <summary>窗口特性类型的完整名。</summary>
        private const string WINDOW_ATTRIBUTE_NAME = "WindowAttribute";

        /// <summary>窗口特性所在命名空间。</summary>
        private const string WINDOW_ATTRIBUTE_NAMESPACE = "Moirai.Atropos.UI.Contracts";

        /// <summary>窗口基类完整名。</summary>
        private const string WINDOW_BASE_TYPE = "Moirai.Atropos.UI.Contracts.UIWindow";

        /// <summary>登记目标注册表。</summary>
        private const string REGISTRY_TYPE = "Moirai.Atropos.UI.Core.UIWindowRegistry";

        /// <summary>描述符类型完整名。</summary>
        private const string DESCRIPTOR_TYPE = "Moirai.Atropos.UI.Contracts.UIWindowDescriptor";

        /// <inheritdoc />
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var windows = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax declaration && declaration.AttributeLists.Count > 0,
                static (ctx, ct) => WindowRegistryModel.TryCreate(ctx, ct));

            context.RegisterSourceOutput(windows.Collect(), Execute);
        }

        /// <summary>
        /// 校验标注窗口并产出模块初始化器与诊断。
        /// </summary>
        /// <param name="context">源生产上下文。</param>
        /// <param name="allWindows">扫描到的候选窗口模型。</param>
        private static void Execute(SourceProductionContext context, ImmutableArray<WindowRegistryModel?> allWindows)
        {
            if (allWindows.IsDefaultOrEmpty)
            {
                return;
            }

            var registrationLines = new List<string>();
            foreach (WindowRegistryModel? model in allWindows)
            {
                if (model == null)
                {
                    continue;
                }

                if (model.InvalidReason != null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(model.InvalidReason, model.Location, model.DisplayName));
                    continue;
                }

                Diagnostic? shapeError = ValidateShape(model);
                if (shapeError != null)
                {
                    context.ReportDiagnostic(shapeError);
                    continue;
                }

                registrationLines.Add(BuildRegistrationLine(model));
            }

            if (registrationLines.Count > 0)
            {
                context.AddSource("UIWindowModuleInit.g.cs",
                    SourceText.From(EmitModuleInitializer(registrationLines), Encoding.UTF8));
            }
        }

        /// <summary>
        /// 校验可实例化形状：抽象、泛型与缺可访问无参构造都发不出编译期工厂。
        /// </summary>
        /// <param name="model">候选窗口模型。</param>
        /// <returns>非法时的成因诊断；合法时为 <c>null</c>。</returns>
        private static Diagnostic? ValidateShape(WindowRegistryModel model)
        {
            INamedTypeSymbol type = model.Type;
            if (type.IsAbstract || type.IsGenericType)
            {
                return Diagnostic.Create(WindowDiagnostics.AbstractOrGeneric, model.Location, model.DisplayName);
            }

            if (!DerivesUIWindow(type))
            {
                return Diagnostic.Create(WindowDiagnostics.NotUIWindow, model.Location, model.DisplayName);
            }

            if (!HasAccessibleParameterlessConstructor(type))
            {
                return Diagnostic.Create(WindowDiagnostics.MissingParameterlessCtor, model.Location, model.DisplayName);
            }

            if (IsNestedInaccessible(type))
            {
                return Diagnostic.Create(WindowDiagnostics.NestedInaccessible, model.Location, model.DisplayName);
            }

            return null;
        }

        /// <summary>
        /// 判定窗口类直接或间接继承 <c>Moirai.Atropos.UI.Contracts.UIWindow</c>。
        /// </summary>
        /// <param name="type">窗口类。</param>
        /// <returns>派生自窗口基类时为真。</returns>
        private static bool DerivesUIWindow(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol? current = type.BaseType; current != null; current = current.BaseType)
            {
                if (string.Equals(current.ToDisplayString(), WINDOW_BASE_TYPE, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 判定窗口类有本装配可访问的无参构造函数（生成工厂按 <c>new X()</c> 调用）。
        /// </summary>
        /// <param name="type">窗口类。</param>
        /// <returns>存在可访问无参构造时为真。</returns>
        private static bool HasAccessibleParameterlessConstructor(INamedTypeSymbol type)
        {
            foreach (IMethodSymbol constructor in type.Constructors)
            {
                if (constructor.Parameters.Length == 0
                    && constructor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 判定窗口类或其外层类型链上有 private 声明：生成的顶层初始化器够不到它。
        /// </summary>
        /// <param name="type">窗口类。</param>
        /// <returns>存在不可达嵌套时为真。</returns>
        private static bool IsNestedInaccessible(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol? current = type; current != null; current = current.ContainingType)
            {
                if (current.DeclaredAccessibility == Accessibility.Private && current.ContainingType != null)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 按特性实参输出登记语句；数值取真实实参，不保留示例常量。
        /// </summary>
        /// <param name="model">合法窗口模型。</param>
        /// <returns>登记语句文本。</returns>
        private static string BuildRegistrationLine(WindowRegistryModel model)
        {
            var builder = new StringBuilder(256);
            builder.Append(REGISTRY_TYPE).Append(".Register(typeof(").Append(model.DisplayName).AppendLine("),");
            builder.Append("    new ").Append(DESCRIPTOR_TYPE).Append('(')
                .Append(model.WindowLayer.ToString(CultureInfo.InvariantCulture)).Append(", ")
                .Append(model.FromResources ? "true" : "false").Append(", ")
                .Append(model.FullScreen ? "true" : "false").Append(", ")
                .Append(model.Modal.ToString(CultureInfo.InvariantCulture)).Append(", ")
                .Append(model.HideTimeToClose.ToString(CultureInfo.InvariantCulture)).Append(", ")
                .Append(model.CacheTimeToDestroy.ToString("R", CultureInfo.InvariantCulture)).AppendLine("f),");
            builder.Append("    static () => new ").Append(model.DisplayName).AppendLine("());");
            return builder.ToString();
        }

        /// <summary>
        /// 组装模块初始化器文件文本。
        /// </summary>
        /// <param name="registrationLines">初始化方法体内的登记语句。</param>
        /// <returns>完整生成源文件文本。</returns>
        private static string EmitModuleInitializer(List<string> registrationLines)
        {
            var builder = new StringBuilder(registrationLines.Count * 160 + 256);
            builder.AppendLine("// <auto-generated>由 UIWindowCodegen 生成，手工修改会被覆盖。</auto-generated>");
            builder.AppendLine("#pragma warning disable CS0436 // Unity 自带源生成器可能同程序集补发 ModuleInitializerAttribute 副本，特性名落两份时以本装配这份为准");
            builder.AppendLine("internal static class UIWindowModuleInit");
            builder.AppendLine("{");
            builder.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
            builder.AppendLine("    internal static void Initialize()");
            builder.AppendLine("    {");
            foreach (string line in registrationLines)
            {
                builder.Append("        ").AppendLine(line);
            }

            builder.AppendLine("    }");
            builder.AppendLine("}");
            return builder.ToString();
        }

        /// <summary>
        /// 生成器诊断集合。
        /// </summary>
        private static class WindowDiagnostics
        {
            /// <summary>诊断类别。</summary>
            private const string CATEGORY = "UIWindowCodegen";

            /// <summary>标注类型不是 UIWindow 派生类。</summary>
            public static readonly DiagnosticDescriptor NotUIWindow = new DiagnosticDescriptor(
                "UIWINDOWGEN001", "标注类型不是 UIWindow 派生类",
                "[Window] 标注的类型 '{0}' 不是 Moirai.Atropos.UI.Contracts.UIWindow 派生类，无法生成窗口注册。",
                CATEGORY, DiagnosticSeverity.Error, true);

            /// <summary>窗口类为抽象或泛型。</summary>
            public static readonly DiagnosticDescriptor AbstractOrGeneric = new DiagnosticDescriptor(
                "UIWINDOWGEN002", "窗口类为抽象或泛型",
                "[Window] 标注的类型 '{0}' 为抽象类或泛型类，无法生成编译期工厂。",
                CATEGORY, DiagnosticSeverity.Error, true);

            /// <summary>缺少可访问无参构造。</summary>
            public static readonly DiagnosticDescriptor MissingParameterlessCtor = new DiagnosticDescriptor(
                "UIWINDOWGEN003", "缺少可访问无参构造",
                "[Window] 标注的类型 '{0}' 没有本装配可访问的无参构造函数，无法生成编译期工厂。",
                CATEGORY, DiagnosticSeverity.Error, true);

            /// <summary>嵌套声明不可达。</summary>
            public static readonly DiagnosticDescriptor NestedInaccessible = new DiagnosticDescriptor(
                "UIWINDOWGEN004", "嵌套声明不可达",
                "[Window] 标注的类型 '{0}' 处于 private 嵌套链上，生成的顶层初始化器无法访问。",
                CATEGORY, DiagnosticSeverity.Error, true);
        }
    }

    /// <summary>
    /// 单个候选窗口的提取模型：特性实参解析结果或非法成因。
    /// </summary>
    internal sealed class WindowRegistryModel
    {
        /// <summary>窗口类型符号。</summary>
        public readonly INamedTypeSymbol Type;

        /// <summary>诊断定位。</summary>
        public readonly Location Location;

        /// <summary>类型显示名（完整限定）。</summary>
        public readonly string DisplayName;

        /// <summary>解析出的窗口层级。</summary>
        public readonly int WindowLayer;

        /// <summary>解析出的内置资源档。</summary>
        public readonly bool FromResources;

        /// <summary>解析出的全屏档。</summary>
        public readonly bool FullScreen;

        /// <summary>解析出的模态档。</summary>
        public readonly byte Modal;

        /// <summary>解析出的隐藏转关秒数。</summary>
        public readonly int HideTimeToClose;

        /// <summary>解析出的停放销毁秒数。</summary>
        public readonly float CacheTimeToDestroy;

        /// <summary>特性解析失败时的诊断成因；合法时为 <c>null</c>。</summary>
        public readonly DiagnosticDescriptor? InvalidReason;

        private WindowRegistryModel(INamedTypeSymbol type, Location location, string displayName,
            int windowLayer, bool fromResources, bool fullScreen, byte modal,
            int hideTimeToClose, float cacheTimeToDestroy)
        {
            Type = type;
            Location = location;
            DisplayName = displayName;
            WindowLayer = windowLayer;
            FromResources = fromResources;
            FullScreen = fullScreen;
            Modal = modal;
            HideTimeToClose = hideTimeToClose;
            CacheTimeToDestroy = cacheTimeToDestroy;
        }

        private WindowRegistryModel(INamedTypeSymbol type, Location location, string displayName,
            DiagnosticDescriptor invalidReason)
        {
            Type = type;
            Location = location;
            DisplayName = displayName;
            InvalidReason = invalidReason;
        }

        /// <summary>
        /// 从语法候选提取窗口模型；非窗口标注类返回 <c>null</c>。
        /// </summary>
        /// <param name="context">语法提供上下文。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>窗口模型；候选不含窗口特性时为 <c>null</c>。</returns>
        public static WindowRegistryModel? TryCreate(GeneratorSyntaxContext context,
            System.Threading.CancellationToken cancellationToken)
        {
            var declaration = (ClassDeclarationSyntax)context.Node;
            var type = context.SemanticModel.GetDeclaredSymbol(declaration, cancellationToken) as INamedTypeSymbol;
            if (type == null)
            {
                return null;
            }

            AttributeData? windowAttribute = null;
            foreach (AttributeData attribute in type.GetAttributes())
            {
                INamedTypeSymbol? attributeType = attribute.AttributeClass;
                if (attributeType != null
                    && string.Equals(attributeType.Name, "WindowAttribute", StringComparison.Ordinal)
                    && attributeType.ContainingNamespace != null
                    && string.Equals(attributeType.ContainingNamespace.ToDisplayString(), "Moirai.Atropos.UI.Contracts", StringComparison.Ordinal))
                {
                    windowAttribute = attribute;
                    break;
                }
            }

            if (windowAttribute == null)
            {
                return null;
            }

            var location = type.Locations.Length > 0 ? type.Locations[0] : Location.None;
            var displayName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

            if (!TryReadArguments(windowAttribute, out var layer, out var fromResources, out var fullScreen,
                    out var modal, out var hideTimeToClose, out var cacheTimeToDestroy))
            {
                return new WindowRegistryModel(type, location, displayName, WindowDiagnosticsOfInvalidArguments());
            }

            return new WindowRegistryModel(type, location, displayName, layer, fromResources, fullScreen,
                modal, hideTimeToClose, cacheTimeToDestroy);
        }

        /// <summary>
        /// 特性实参解析失败的诊断成因。
        /// </summary>
        /// <returns>错误诊断描述。</returns>
        private static DiagnosticDescriptor WindowDiagnosticsOfInvalidArguments()
        {
            return new DiagnosticDescriptor(
                "UIWINDOWGEN005", "窗口特性实参不可解析",
                "[Window] 的实参不是编译期常量，无法生成窗口注册。",
                "UIWindowCodegen", DiagnosticSeverity.Error, true);
        }

        /// <summary>
        /// 按构造器形状读取特性实参：缺省槽位取构造器默认值，命名实参最后覆盖。
        /// </summary>
        /// <param name="attribute">窗口特性数据。</param>
        /// <param name="windowLayer">窗口层级。</param>
        /// <param name="fromResources">内置资源档。</param>
        /// <param name="fullScreen">全屏档。</param>
        /// <param name="modal">模态档。</param>
        /// <param name="hideTimeToClose">隐藏转关秒数。</param>
        /// <param name="cacheTimeToDestroy">停放销毁秒数。</param>
        /// <returns>解析成功时为真。</returns>
        private static bool TryReadArguments(AttributeData attribute, out int windowLayer, out bool fromResources,
            out bool fullScreen, out byte modal, out int hideTimeToClose, out float cacheTimeToDestroy)
        {
            // 缺省值对齐 Moirai.Atropos.UI.Contracts.WindowAttribute 构造器：layer=UI(1)、hide=10、modal=Inherit(0)。
            // 生成器工程不引用 Contracts：枚举实参按底层值经 IConvertible 读取，不能直接 unbox 枚举。
            windowLayer = 1;
            fromResources = false;
            fullScreen = false;
            modal = 0;
            hideTimeToClose = 10;
            cacheTimeToDestroy = 0f;

            ImmutableArray<TypedConstant> arguments = attribute.ConstructorArguments;
            if (arguments.Length < 1)
            {
                return false;
            }

            try
            {
                windowLayer = Convert.ToInt32(arguments[0].Value, CultureInfo.InvariantCulture);
                if (arguments.Length > 1)
                {
                    fromResources = (bool)arguments[1].Value!;
                }

                if (arguments.Length > 2)
                {
                    fullScreen = (bool)arguments[2].Value!;
                }

                if (arguments.Length > 3)
                {
                    hideTimeToClose = (int)arguments[3].Value!;
                }

                if (arguments.Length > 4)
                {
                    modal = Convert.ToByte(arguments[4].Value, CultureInfo.InvariantCulture);
                }

                if (arguments.Length > 5)
                {
                    cacheTimeToDestroy = (float)arguments[5].Value!;
                }
            }
            catch (InvalidCastException)
            {
                return false;
            }
            catch (FormatException)
            {
                return false;
            }

            foreach (KeyValuePair<string, TypedConstant> named in attribute.NamedArguments)
            {
                switch (named.Key)
                {
                    case "fromResources":
                        fromResources = (bool)named.Value.Value!;
                        break;
                    case "fullScreen":
                        fullScreen = (bool)named.Value.Value!;
                        break;
                    case "hideTimeToClose":
                        hideTimeToClose = (int)named.Value.Value!;
                        break;
                    case "modal":
                        modal = Convert.ToByte(named.Value.Value, CultureInfo.InvariantCulture);
                        break;
                    case "cacheTimeToDestroy":
                        cacheTimeToDestroy = (float)named.Value.Value!;
                        break;
                }
            }

            return true;
        }
    }
}
