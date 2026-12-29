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
        /// <summary>
        /// 原名：BindProperties_初始写与增量传播
        /// </summary>
        [Test]
        public void BindProperties_InitialAndIncremental_WritesTargets()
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

        /// <summary>
        /// 原名：BindProperties_双向输入_视图用户变更写回源
        /// </summary>
        [Test]
        public void BindProperties_TwoWayViewInput_WritesBackToSource()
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

        /// <summary>
        /// 原名：BindCommands_点击执行并在退绑后摘除监听
        /// </summary>
        [Test]
        public void BindCommands_Click_ExecutesAndUnbindRemovesListener()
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

        /// <summary>
        /// 原名：BindCollections_初始同步与结构化增量转发
        /// </summary>
        [Test]
        public void BindCollections_InitialSyncAndStructuredChanges_Forwarded()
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

        /// <summary>
        /// 原名：UnbindAll_释放上下文_全部退订
        /// </summary>
        [Test]
        public void UnbindAll_AfterBindingAll_UnsubscribesEverything()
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
