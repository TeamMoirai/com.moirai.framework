using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UIBindingCodegen.Probe
{
    /// <summary>
    /// 绑定生成器探针：stub 契约 + 样例视图同编译，运行 <c>UIBindingGenerator</c> 并断言生成产物形状。
    /// </summary>
    /// <remarks>
    /// 自包含设计：特性与控件契约以同名 stub 源供语义模型解析，不依赖 Unity 编译产物；exit 0 即探针绿。
    /// </remarks>
    internal static class Program
    {
        /// <summary>stub 契约源：与真包同命名空间同形状的最小声明。</summary>
        private const string STUB_SOURCE = @"
namespace Moirai.Atropos.UI.Contracts
{
    public abstract class UIWindow { }
}

namespace Moirai.Atropos.UI.Binding
{
    public sealed class ObservableProperty<T> { public T Value { get; set; } }
    public interface IUICommand { bool CanExecute { get; } void Execute(); }
    public sealed class UICommand : IUICommand
    {
        public bool CanExecute => true;
        public void Execute() { }
    }
    public sealed class ObservableList<T>
    {
        public int Count { get; }
        public event System.Action<CollectionChange<T>> onCollectionChanged;
    }
    public readonly struct CollectionChange<T> { }
    public interface ILocalizationProvider { string Get(string key); }
    public sealed class UIBindingDiagnostics { public void NotifyCollectionChanged() { } }
    public interface ICollectionBindDispatcher
    {
        void Reset<TItem>(object view, ObservableList<TItem> source);
        void Apply<TItem>(object view, ObservableList<TItem> source, CollectionChange<TItem> change);
    }
    public sealed class BindingContext
    {
        public UIBindingDiagnostics Diagnostics { get; }
        public ILocalizationProvider Localization { get; set; }
        public ICollectionBindDispatcher CollectionDispatcher { get; set; }
        public string ResolveLocalized(string value) => value;
        public void Bind<TSource, TTarget, TValue>(TSource source, TTarget target,
            BindingAccessor<TSource, TValue> sourceAccessor, BindingAccessor<TTarget, TValue> targetAccessor) { }
        public void Bind<TSource, TTarget, TSourceValue, TTargetValue>(TSource source, TTarget target,
            BindingAccessor<TSource, TSourceValue> sourceAccessor,
            BindingAccessor<TTarget, TTargetValue> targetAccessor,
            IBindingConverter<TSourceValue, TTargetValue> converter) { }
        public void BindCommand<TTarget>(TTarget target, IUICommand command, System.Action<TTarget, bool> apply) { }
        public void Register(System.IDisposable binding) { }
        public void Dispose() { }
    }
    public readonly struct BindingAccessor<TOwner, TValue>
    {
        public BindingAccessor(System.Func<TOwner, TValue> get, System.Action<TOwner, TValue> set) { }
    }
    public static class ObservableAccessors<T>
    {
        public static readonly BindingAccessor<ObservableProperty<T>, T> Instance = default;
    }
    public interface IBindingConverter<TSource, TTarget>
    {
        TTarget Convert(TSource value);
        TSource ConvertBack(TTarget value);
    }
    public sealed class IntToStringConverter : IBindingConverter<int, string>
    {
        public string Convert(int value) => value.ToString();
        public int ConvertBack(string value) => int.Parse(value);
    }

    [System.AttributeUsage(System.AttributeTargets.Class)]
    public sealed class ViewModelAttribute : System.Attribute
    {
        public ViewModelAttribute(System.Type viewModelType) { }
    }

    [System.AttributeUsage(System.AttributeTargets.Property | System.AttributeTargets.Field)]
    public sealed class BindAttribute : System.Attribute
    {
        public bool Localized { get; set; }
        public BindAttribute(string propertyName, Moirai.Atropos.UI.Binding.BindingMode mode = Moirai.Atropos.UI.Binding.BindingMode.OneWay,
            System.Type converterType = null, bool localized = false) { Localized = localized; }
    }

    [System.AttributeUsage(System.AttributeTargets.Property | System.AttributeTargets.Field)]
    public sealed class CommandAttribute : System.Attribute
    {
        public CommandAttribute(string commandName) { }
    }

    [System.AttributeUsage(System.AttributeTargets.Property | System.AttributeTargets.Field)]
    public sealed class CollectionBindAttribute : System.Attribute
    {
        public CollectionBindAttribute(string propertyName) { }
    }
}

namespace Moirai.Atropos.UI.Controls
{
    public interface ITextView { void SetText(string value); }
    public interface IInputView
    {
        string Value { get; set; }
        void AddValueChangedListener(System.Action<string> onChanged);
        void RemoveValueChangedListener(System.Action<string> onChanged);
    }
    public interface IButtonView
    {
        bool IsInteractable { get; set; }
        void AddClickListener(System.Action onClick);
        void RemoveClickListener(System.Action onClick);
    }
    public interface IListView { void SetItemCount(int count); }
}
";

        /// <summary>跨 partial 的 ViewModel 声明源。</summary>
        private const string PARTIAL_VIEWMODEL_SOURCE = @"
namespace Probe.Sample
{
    [Moirai.Atropos.UI.Binding.ViewModelAttribute(typeof(PlayerViewModel))]
    public partial class PlayerHudView
    {
    }
}
";

        /// <summary>样例源：[Bind]/[Command]/[CollectionBind] 成员。</summary>
        private const string SAMPLE_SOURCE = @"
namespace Probe.Sample
{
    public sealed class PlayerViewModel
    {
        public Moirai.Atropos.UI.Binding.ObservableProperty<string> Name;
        public Moirai.Atropos.UI.Binding.ObservableProperty<string> InputText;
        public Moirai.Atropos.UI.Binding.ObservableProperty<int> Count;
        public Moirai.Atropos.UI.Binding.UICommand UseItem;
        public Moirai.Atropos.UI.Binding.ObservableList<int> Items;
    }

    public sealed class PrefixConverter : Moirai.Atropos.UI.Binding.IBindingConverter<string, string>
    {
        public string Convert(string value) => value;
        public string ConvertBack(string value) => value;
    }

    public partial class PlayerHudView : Moirai.Atropos.UI.Contracts.UIWindow
    {
        [Moirai.Atropos.UI.Binding.BindAttribute(""Name"")]
        public Moirai.Atropos.UI.Controls.ITextView NameLabel;

        [Moirai.Atropos.UI.Binding.BindAttribute(""InputText"", Moirai.Atropos.UI.Binding.BindingMode.TwoWay, converterType: typeof(PrefixConverter))]
        public Moirai.Atropos.UI.Controls.IInputView NameInput;

        [Moirai.Atropos.UI.Binding.BindAttribute(""Name"", Moirai.Atropos.UI.Binding.BindingMode.OneTime)]
        public Moirai.Atropos.UI.Controls.ITextView OneTimeLabel;

        [Moirai.Atropos.UI.Binding.BindAttribute(""Name"", converterType: typeof(PrefixConverter))]
        public Moirai.Atropos.UI.Controls.ITextView ConvertedLabel;

        [Moirai.Atropos.UI.Binding.BindAttribute(""Name"", Localized = true)]
        public Moirai.Atropos.UI.Controls.ITextView LocalizedLabel;

        [Moirai.Atropos.UI.Binding.BindAttribute(""Name"", localized: true)]
        public Moirai.Atropos.UI.Controls.ITextView LocalizedCtorLabel;

        [Moirai.Atropos.UI.Binding.BindAttribute(""Count"", converterType: typeof(Moirai.Atropos.UI.Binding.IntToStringConverter))]
        public Moirai.Atropos.UI.Controls.ITextView CountLabel;

        [Moirai.Atropos.UI.Binding.CommandAttribute(""UseItem"")]
        public Moirai.Atropos.UI.Controls.IButtonView UseButton;

        [Moirai.Atropos.UI.Binding.CollectionBindAttribute(""Items"")]
        public Moirai.Atropos.UI.Controls.IListView ItemsView;

        [Moirai.Atropos.UI.Binding.BindAttribute(""Name"")]
        public Moirai.Atropos.UI.Controls.ITextView[] NameLabels;

        [Moirai.Atropos.UI.Binding.CommandAttribute(""UseItem"")]
        public Moirai.Atropos.UI.Controls.IButtonView[] UseButtons;

        [Moirai.Atropos.UI.Binding.CollectionBindAttribute(""Items"")]
        public Moirai.Atropos.UI.Controls.IListView[] ItemLists;
    }
}
";

        /// <summary>BindingMode stub 源：错误样例引用的模式枚举。</summary>
        private const string STUB_MODE_SOURCE = @"
namespace Moirai.Atropos.UI.Binding
{
    public enum BindingMode : byte
    {
        OneWay = 0,
        TwoWay = 1,
        OneTime = 2,
        OneWayToSource = 3,
    }
}
";

        /// <summary>
        /// 探针入口：生成断言全部通过则 exit 0。
        /// </summary>
        /// <param name="args">参数。</param>
        /// <returns>退出码。</returns>
        public static int Main(string[] args)
        {
            var references = CollectReferences();

            var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
            var compilation = CSharpCompilation.Create(
                "UIBindingProbe",
                new[]
                {
                    CSharpSyntaxTree.ParseText(STUB_MODE_SOURCE, parseOptions),
                    CSharpSyntaxTree.ParseText(STUB_SOURCE, parseOptions),
                    CSharpSyntaxTree.ParseText(PARTIAL_VIEWMODEL_SOURCE, parseOptions),
                    CSharpSyntaxTree.ParseText(SAMPLE_SOURCE, parseOptions),
                },
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var compileErrors = compilation.GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            if (compileErrors.Length > 0)
            {
                Console.Error.WriteLine("UIBINDPROBE: sample compile errors "
                    + string.Join("\n", compileErrors.Select(d => d.ToString()).Take(8)));
                return 1;
            }

            var generator = new Moirai.Atropos.UI.SourceGenerators.UIBindingGenerator().AsSourceGenerator();
            var driver = CSharpGeneratorDriver.Create(
                generators: new[] { generator },
                parseOptions: parseOptions);

            driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);
            var generated = output.SyntaxTrees
                .Skip(compilation.SyntaxTrees.Count())
                .Select(tree => tree.ToString())
                .ToArray();

            var errors = generatorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            if (errors.Length > 0)
            {
                Console.Error.WriteLine("UIBINDPROBE: generator diagnostics "
                    + string.Join("\n", errors.Select(d => d.ToString())));
                return 1;
            }

            var generatedErrors = output.GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            if (generatedErrors.Length > 0)
            {
                Console.Error.WriteLine("UIBINDPROBE: generated compile errors "
                    + string.Join("\n", generatedErrors.Select(d => d.ToString()).Take(8)));
                return 1;
            }

            AssertGenerated(generated, "BindProperties", "missing generated BindProperties");
            AssertGenerated(generated, "view.SetText(value)", "missing generated TextView write");
            AssertGenerated(generated, "BindCommands", "missing generated BindCommands");
            AssertGenerated(generated, "view.IsInteractable = canExecute", "missing generated command apply");
            AssertGenerated(generated, "BindCollections", "missing generated BindCollections");
            AssertGenerated(generated, "onItemsViewChanged", "missing generated collection change event");
            AssertGenerated(generated, "ForwardItemsViewChanged",
                "missing generated collection forward method");
            AssertGenerated(generated, "AddValueChangedListener", "missing generated two-way input listener");
            AssertGenerated(generated, "ConvertBack(value)", "missing generated converter reverse path");
            AssertGenerated(generated, "OneTimeLabel.SetText", "missing generated one-time write");
            AssertGenerated(generated, "PrefixConverter", "missing generated converter field");
            AssertGenerated(generated, "view.SetText(s_ConvertedLabelConverter.Convert(value))",
                "missing generated converter target write");
            AssertGenerated(generated, "NameLabels.Length", "missing generated property array loop");
            AssertGenerated(generated, "UseButtons.Length", "missing generated command array loop");
            AssertGenerated(generated, "ItemLists.Length", "missing generated collection array loop");
            var localizedBindingCount = generated.Sum(text =>
                text.Split(new[] { "context.ResolveLocalized(value)" }, StringSplitOptions.None).Length - 1);
            if (localizedBindingCount < 2)
            {
                Console.Error.WriteLine("UIBINDPROBE: missing property/constructor localization paths");
                throw new InvalidOperationException("missing property/constructor localization paths");
            }

            AssertDiagnostic("MissingProperty", "UIBINDG010", "UIBINDG001");
            AssertDiagnostic("MissingViewModelType", "UIBINDG001");
            AssertDiagnostic("TypeMismatch", "UIBINDG002");
            AssertDiagnostic("BadCommand", "UIBINDG003");
            AssertDiagnostic("BadControl", "UIBINDG004");
            AssertDiagnostic("TwoWayBind", "UIBINDG005");
            AssertDiagnostic("DuplicateBind", "UIBINDG006");
            AssertDiagnostic("BadConverter", "UIBINDG007");
            AssertDiagnostic("BadLocalizationSource", "UIBINDG009");

            Console.WriteLine("UIBINDPROBE: ok, generated files=" + generated.Length);
            foreach (var text in generated) { Console.WriteLine("===== GENERATED ====="); Console.WriteLine(text); }
            return 0;
        }

        /// <summary>
        /// 编译错误样例源并断言指定诊断命中。
        /// </summary>
        /// <param name="viewName">样例视图类名。</param>
        /// <param name="diagnosticId">期望诊断 ID。</param>
        private static void AssertDiagnostic(string viewName, string diagnosticId, string? forbiddenId = null)
        {
            var member = viewName switch
            {
                "MissingProperty" => "[Moirai.Atropos.UI.Binding.BindAttribute(\"NoSuchProperty\")] public Moirai.Atropos.UI.Controls.ITextView Label;",
                "TypeMismatch" => "[Moirai.Atropos.UI.Binding.BindAttribute(\"Count\")] public Moirai.Atropos.UI.Controls.ITextView Label;",
                "BadCommand" => "[Moirai.Atropos.UI.Binding.CommandAttribute(\"Count\")] public Moirai.Atropos.UI.Controls.IButtonView Button;",
                "BadControl" => "[Moirai.Atropos.UI.Binding.BindAttribute(\"Name\")] public Moirai.Atropos.UI.Controls.IListView List;",
                "TwoWayBind" => "[Moirai.Atropos.UI.Binding.BindAttribute(\"Name\", Moirai.Atropos.UI.Binding.BindingMode.TwoWay)] public Moirai.Atropos.UI.Controls.ITextView Label;",
                "BadConverter" => "[Moirai.Atropos.UI.Binding.BindAttribute(\"Name\", converterType: typeof(string))] public Moirai.Atropos.UI.Controls.ITextView Label;",
                "BadLocalizationSource" => "[Moirai.Atropos.UI.Binding.BindAttribute(\"Count\", converterType: typeof(Moirai.Atropos.UI.Binding.IntToStringConverter), Localized = true)] public Moirai.Atropos.UI.Controls.ITextView Label;",
                _ => "[Moirai.Atropos.UI.Binding.BindAttribute(\"Name\")] [Moirai.Atropos.UI.Binding.CollectionBindAttribute(\"Items\")] public Moirai.Atropos.UI.Controls.ITextView Label;",
            };

            var attributeLine = viewName == "MissingViewModelType"
                ? "[Moirai.Atropos.UI.Binding.ViewModelAttribute(null)]"
                : "[Moirai.Atropos.UI.Binding.ViewModelAttribute(typeof(ProbeViewModel))]";

            var source = $@"
namespace Probe.Error.{viewName}
{{
    public sealed class ProbeViewModel
    {{
        public Moirai.Atropos.UI.Binding.ObservableProperty<string> Name;
        public Moirai.Atropos.UI.Binding.ObservableProperty<int> Count;
        public Moirai.Atropos.UI.Binding.UICommand UseItem;
        public Moirai.Atropos.UI.Binding.ObservableList<int> Items;
    }}

    {attributeLine}
    public partial class {viewName} : Moirai.Atropos.UI.Contracts.UIWindow
    {{
        {member}
    }}
}}
";

            var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
            var compilation = CSharpCompilation.Create(
                "UIBindingProbe." + viewName,
                new[]
                {
                    CSharpSyntaxTree.ParseText(STUB_SOURCE, parseOptions),
                    CSharpSyntaxTree.ParseText(STUB_MODE_SOURCE, parseOptions),
                    CSharpSyntaxTree.ParseText(source, parseOptions),
                },
                CollectReferences(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var generator = new Moirai.Atropos.UI.SourceGenerators.UIBindingGenerator().AsSourceGenerator();
            var driver = CSharpGeneratorDriver.Create(generators: new[] { generator }, parseOptions: parseOptions);
            driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var generatorDiagnostics);

            var hit = generatorDiagnostics.Any(d => d.Id == diagnosticId && d.Severity == DiagnosticSeverity.Error);
            bool forbiddenHit = forbiddenId != null && generatorDiagnostics.Any(d => d.Id == forbiddenId);
            if (!hit || forbiddenHit)
            {
                var dumped = string.Join("\n", generatorDiagnostics.Select(d => d.ToString()));
                Console.Error.WriteLine($"UIBINDPROBE: expected {diagnosticId} for {viewName}\n{dumped}");
                throw new InvalidOperationException($"UIBINDPROBE: diagnostic mismatch (missing={!hit}, forbiddenHit={forbiddenHit}) for {viewName}");
            }
        }

        /// <summary>
        /// 收集探针自身已加载程序集作为元数据引用。
        /// </summary>
        /// <returns>引用集合。</returns>
        private static List<MetadataReference> CollectReferences()
        {
            var references = new List<MetadataReference>();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location))
                {
                    references.Add(MetadataReference.CreateFromFile(assembly.Location));
                }
            }

            return references;
        }

        /// <summary>
        /// 断言生成产物包含指定片段；缺失即抛出。
        /// </summary>
        /// <param name="generated">生成源集合。</param>
        /// <param name="marker">期望片段。</param>
        /// <param name="message">失败消息。</param>
        private static void AssertGenerated(string[] generated, string marker, string message)
        {
            if (!generated.Any(text => text.Contains(marker)))
            {
                Console.Error.WriteLine("UIBINDPROBE: " + message + "\n" + string.Join("\n---\n", generated));
                throw new InvalidOperationException(message);
            }
        }
    }
}
