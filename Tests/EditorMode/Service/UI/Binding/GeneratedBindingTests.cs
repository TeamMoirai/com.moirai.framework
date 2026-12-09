using System;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Controls;
using UnityEngine;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class GeneratedBindingTests
    {
        [Test]
        public void BindProperties_初始写与增量传播()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext();

            view.BindProperties(context, viewModel);

            Assert.AreEqual("hero", ((TestTextView)view.NameLabel).Text);
            Assert.AreSame(viewModel.Icon.Value, ((TestImageView)view.IconImage).Sprite);
            Assert.AreEqual("draft", ((TestInputView)view.NameInput).Value);

            viewModel.Name.Value = "knight";
            var texture = new Texture2D(2, 2);
            var replacement = Sprite.Create(texture, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f));
            try
            {
                viewModel.Icon.Value = replacement;
                viewModel.InputText.Value = "renamed";

                Assert.AreEqual("knight", ((TestTextView)view.NameLabel).Text);
                Assert.AreSame(replacement, ((TestImageView)view.IconImage).Sprite);
                Assert.AreEqual("renamed", ((TestInputView)view.NameInput).Value);
                Assert.AreEqual(2, ((TestTextView)view.NameLabel).WriteCount, "等值变化不重复写。");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(replacement);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void BindProperties_双向输入_视图用户变更写回源()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext();

            view.BindProperties(context, viewModel);
            var input = (TestInputView)view.NameInput;
            input.SimulateUserInput("typed");

            Assert.AreEqual("typed", viewModel.InputText.Value);
            viewModel.InputText.Value = "source";
            Assert.AreEqual("source", input.Value);
        }

        [Test]
        public void BindProperties_单次绑定_后续源变化不写()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext();

            view.BindProperties(context, viewModel);
            viewModel.Name.Value = "knight";

            Assert.AreEqual("hero", ((TestTextView)view.OneTimeLabel).Text);
        }

        [Test]
        public void BindProperties_转换器_初始与增量转换()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext();

            view.BindProperties(context, viewModel);
            Assert.AreEqual("loc:hero", ((TestTextView)view.ConvertedLabel).Text);

            viewModel.Name.Value = "knight";
            Assert.AreEqual("loc:knight", ((TestTextView)view.ConvertedLabel).Text);
        }

        [Test]
        public void BindProperties_跨类型转换器_初始增量与双向写回()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext();

            view.BindProperties(context, viewModel);
            Assert.AreEqual("1", ((TestTextView)view.CountLabel).Text);
            Assert.AreEqual("1", ((TestInputView)view.CountInput).Value);

            viewModel.Count.Value = 7;
            Assert.AreEqual("7", ((TestTextView)view.CountLabel).Text);
            Assert.AreEqual("7", ((TestInputView)view.CountInput).Value);

            ((TestInputView)view.CountInput).SimulateUserInput("9");
            Assert.AreEqual(9, viewModel.Count.Value);
            Assert.AreEqual("9", ((TestTextView)view.CountLabel).Text);
        }

        [Test]
        public void BindProperties_数组控件_全部初始写与增量更新()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext();

            view.BindProperties(context, viewModel);
            viewModel.Name.Value = "knight";

            Assert.AreEqual("knight", ((TestTextView)view.NameLabels[0]).Text);
            Assert.AreEqual("knight", ((TestTextView)view.NameLabels[1]).Text);
        }

        [Test]
        public void BindCommands_数组按钮_全部接线且退绑摘除()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            var context = new BindingContext();

            view.BindCommands(context, viewModel);
            ((TestButtonView)view.UseButtons[0]).Click();
            ((TestButtonView)view.UseButtons[1]).Click();
            Assert.AreEqual(2, viewModel.UseCount);

            view.UnbindAll(context);
            Assert.AreEqual(0, ((TestButtonView)view.UseButtons[0]).ListenerCount);
            Assert.AreEqual(0, ((TestButtonView)view.UseButtons[1]).ListenerCount);
        }

        [Test]
        public void BindCollections_数组列表_全部同步且事件只转发一次()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext();
            var eventCount = 0;
            view.onItemsViewChanged += change => eventCount++;

            view.BindCollections(context, viewModel);
            viewModel.Items.Add(1);

            Assert.AreEqual(1, ((TestListView)view.ItemLists[0]).ItemCount);
            Assert.AreEqual(1, ((TestListView)view.ItemLists[1]).ItemCount);
            Assert.AreEqual(1, eventCount);
        }

        [Test]
        public void BindProperties_本地化键_初始与增量解析()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext
            {
                Localization = new TestLocalizationProvider()
            };

            view.BindProperties(context, viewModel);
            Assert.AreEqual(" localized:hero ", ((TestTextView)view.LocalizedLabel).Text);

            viewModel.Name.Value = "knight";
            Assert.AreEqual(" localized:knight ", ((TestTextView)view.LocalizedLabel).Text);
        }

        [Test]
        public void BindCommands_点击执行并在退绑后摘除监听()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            var context = new BindingContext();

            view.BindCommands(context, viewModel);
            var button = (TestButtonView)view.UseButton;
            Assert.IsTrue(button.IsInteractable);

            button.Click();
            Assert.AreEqual(1, viewModel.UseCount);

            viewModel.AllowUse = false;
            viewModel.UseItem.RaiseCanExecuteChanged();
            Assert.IsFalse(button.IsInteractable);
            button.Click();
            Assert.AreEqual(1, viewModel.UseCount, "门卫关闭后点击不执行。");

            view.UnbindAll(context);
            Assert.AreEqual(0, button.ListenerCount, "退绑后点击监听必须摘除。");
        }

        [Test]
        public void BindCommands_异步命令_点击启动执行器()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext();

            view.BindCommands(context, viewModel);
            ((TestButtonView)view.AsyncUseButton).Click();

            Assert.AreEqual(1, viewModel.AsyncUseCount);
        }

        [Test]
        public void BindCollections_初始同步与结构化增量转发()
        {
            var viewModel = new ProbeViewModel();
            viewModel.Items.Add(1);
            var view = new GeneratedBindingProbeView();
            using var context = new BindingContext();
            CollectionChange<int> lastChange = default;
            view.onItemsViewChanged += change => lastChange = change;

            view.BindCollections(context, viewModel);

            Assert.AreEqual(1, ((TestListView)view.ItemsView).ItemCount, "绑定即同步初始数量。");
            viewModel.Items.Add(2);
            Assert.AreEqual(2, ((TestListView)view.ItemsView).ItemCount);
            Assert.AreEqual(ECollectionChangeType.Add, lastChange.Type);
            Assert.AreEqual(1, lastChange.NewIndex);

            viewModel.Items.RemoveAt(0);
            Assert.AreEqual(1, ((TestListView)view.ItemsView).ItemCount);
            Assert.AreEqual(ECollectionChangeType.Remove, lastChange.Type);
            Assert.AreEqual(0, lastChange.OldIndex);
        }

        [Test]
        public void BindCollections_注入落地器_增量走落地器且水位回退禁用()
        {
            var viewModel = new ProbeViewModel();
            viewModel.Items.Add(1);
            var view = new GeneratedBindingProbeView();
            var dispatcher = new RecordingCollectionDispatcher();
            using var context = new BindingContext { CollectionDispatcher = dispatcher };

            view.BindCollections(context, viewModel);
            viewModel.Items.Add(2);

            // 探针视图含 3 个集合绑定（ItemsView + 2 个 ItemLists），每个都应走落地器。
            Assert.AreEqual(3, dispatcher.ResetCount, "初始同步应走落地器 Reset。");
            Assert.AreEqual(3, dispatcher.ApplyCount, "增量应走落地器 Apply。");
            Assert.AreEqual(0, ((TestListView)view.ItemsView).ItemCount,
                "注入落地器后不应再走 SetItemCount 水位回退。");
        }

        private sealed class RecordingCollectionDispatcher : ICollectionBindDispatcher
        {
            public int ResetCount;
            public int ApplyCount;

            public void Reset<TItem>(object view, ObservableList<TItem> source) => ResetCount++;
            public void Apply<TItem>(object view, ObservableList<TItem> source, CollectionChange<TItem> change) => ApplyCount++;
        }

        [Test]
        public void UnbindAll_释放上下文_全部退订()
        {
            var viewModel = new ProbeViewModel();
            var view = new GeneratedBindingProbeView();
            var context = new BindingContext();

            view.BindProperties(context, viewModel);
            view.BindCommands(context, viewModel);
            view.BindCollections(context, viewModel);
            Assert.AreEqual(5, viewModel.Name.SubscriberCount);

            view.UnbindAll(context);

            Assert.AreEqual(0, viewModel.Name.SubscriberCount);
            Assert.AreEqual(0, ((TestButtonView)view.UseButton).ListenerCount);
            Assert.AreEqual(0, ((TestInputView)view.NameInput).ListenerCount);
            Assert.AreEqual(0, ((TestInputView)view.SourceOnlyInput).ListenerCount);
            viewModel.Items.Add(3);
            Assert.AreEqual(0, ((TestListView)view.ItemsView).ItemCount);
        }

        public sealed class ProbeViewModel
        {
            public readonly ObservableProperty<string> Name = new ObservableProperty<string>("hero");
            public readonly ObservableProperty<Sprite> Icon = new ObservableProperty<Sprite>(null);
            public readonly ObservableProperty<string> InputText = new ObservableProperty<string>("draft");
            public readonly ObservableProperty<int> Count = new ObservableProperty<int>(1);
            public readonly ObservableList<int> Items = new ObservableList<int>();
            public UICommand UseItem;
            public AsyncUICommand AsyncUse;
            public bool AllowUse = true;
            public int UseCount;
            public int AsyncUseCount;

            public ProbeViewModel()
            {
                UseItem = new UICommand(() => UseCount++, () => AllowUse);
                AsyncUse = new AsyncUICommand(ct =>
                {
                    AsyncUseCount++;
                    return UniTask.CompletedTask;
                });
            }
        }
    }

    [ViewModel(typeof(GeneratedBindingTests.ProbeViewModel))]
    public sealed partial class GeneratedBindingProbeView : UIWindow
    {
        [Bind("Name")]
        public ITextView NameLabel = new TestTextView();

        [Bind("Icon")]
        public IImageView IconImage = new TestImageView();

        [Bind("InputText", BindingMode.TwoWay)]
        public IInputView NameInput = new TestInputView();

        [Bind("Name", BindingMode.OneTime)]
        public ITextView OneTimeLabel = new TestTextView();

        [Bind("Name", ConverterType = typeof(PrefixConverter))]
        public ITextView ConvertedLabel = new TestTextView();

        [Bind("Name", Localized = true)]
        public ITextView LocalizedLabel = new TestTextView();

        [Bind("InputText", BindingMode.OneWayToSource)]
        public IInputView SourceOnlyInput = new TestInputView();

        [Bind("Count", ConverterType = typeof(IntToStringConverter))]
        public ITextView CountLabel = new TestTextView();

        [Bind("Count", BindingMode.TwoWay, ConverterType = typeof(IntToStringConverter))]
        public IInputView CountInput = new TestInputView();

        [Command("UseItem")]
        public IButtonView UseButton = new TestButtonView();

        [Command("AsyncUse")]
        public IButtonView AsyncUseButton = new TestButtonView();

        [CollectionBind("Items")]
        public IListView ItemsView = new TestListView();

        [Bind("Name")]
        public ITextView[] NameLabels = { new TestTextView(), new TestTextView() };

        [Command("UseItem")]
        public IButtonView[] UseButtons = { new TestButtonView(), new TestButtonView() };

        [CollectionBind("Items")]
        public IListView[] ItemLists = { new TestListView(), new TestListView() };
    }

    public sealed class IntToStringConverter : IBindingConverter<int, string>
    {
        public string Convert(int value) => value.ToString();
        public int ConvertBack(string value) => int.Parse(value);
    }

    public sealed class PrefixConverter : IBindingConverter<string, string>
    {
        public string Convert(string value) => "loc:" + value;

        public string ConvertBack(string value) => value.StartsWith("loc:", StringComparison.Ordinal)
            ? value.Substring(4)
            : value;
    }

    public sealed class TestLocalizationProvider : ILocalizationProvider
    {
        public string Get(string key) => " localized:" + key + " ";
    }

    public sealed class TestTextView : ITextView
    {
        public string Text { get; private set; } = string.Empty;
        public int WriteCount { get; private set; }

        public void SetText(string value)
        {
            Text = value;
            WriteCount++;
        }
    }

    public sealed class TestImageView : IImageView
    {
        public Sprite Sprite { get; private set; }
        public Color Color { get; private set; }

        public void SetSprite(Sprite sprite)
        {
            Sprite = sprite;
        }

        public void SetColor(Color color)
        {
            Color = color;
        }
    }

    public sealed class TestInputView : IInputView
    {
        private Action<string> _onChanged;

        public string Value { get; set; }
        public bool IsInteractable { get; set; } = true;
        public int ListenerCount => _onChanged != null ? 1 : 0;

        public void AddValueChangedListener(Action<string> onChanged)
        {
            _onChanged = onChanged;
        }

        public void RemoveValueChangedListener(Action<string> onChanged)
        {
            if (ReferenceEquals(_onChanged, onChanged))
            {
                _onChanged = null;
            }
        }

        public void SimulateUserInput(string value)
        {
            Value = value;
            _onChanged?.Invoke(value);
        }
    }

    public sealed class TestButtonView : IButtonView
    {
        private Action _onClick;

        public bool IsInteractable { get; set; } = true;
        public int ListenerCount => _onClick != null ? 1 : 0;

        public void AddClickListener(Action onClick)
        {
            _onClick = onClick;
        }

        public void RemoveClickListener(Action onClick)
        {
            if (ReferenceEquals(_onClick, onClick))
            {
                _onClick = null;
            }
        }

        public void Click()
        {
            _onClick?.Invoke();
        }
    }

    public sealed class TestListView : IListView
    {
        public int ItemCount { get; private set; }

        public void SetItemCount(int count)
        {
            ItemCount = count;
        }

        public object GetItemRoot(int index)
        {
            return null;
        }
    }
}
