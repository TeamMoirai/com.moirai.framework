using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.Editor.UIGenerator;
using Moirai.Atropos.UI.Tests.EditorMode.Binding;
using Moirai.Atropos.UI.UGUI;
using Moirai.Atropos.UI.UGUI.Controls;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.Tests.EditorMode.UIGenerator
{
    public sealed class UIBindingGeneratorMenuTests
    {
        /// <summary>测试用生成上下文（显式输出目录，避免依赖工程配置资产）。</summary>
        private static readonly UIGenerationContext TestContext_ = new UIGenerationContext(
            "Game.UI", "Assets/Generated", "Probe", false, "#", "@", "*");

        /// <summary>预制体模式用例的资产夹具。</summary>
        private const string BindPathProbePath =
            "Packages/com.moirai.framework/Tests/EditorMode/Service/UI/UIGenerator/Fixtures/BindPathProbe.prefab";

        [Test]
        public void Emit_生成序列化字段绑定特性与适配器初始化()
        {
            var root = new GameObject("Probe");
            MakeChild<Text>(root, "Text@Name");
            MakeChild<Button>(root, "Btn@Submit");
            MakeChild<Button>(root, "*Btn@Tab*0");
            MakeChild<Button>(root, "*Btn@Tab*1");
            var widget = new GameObject("ProbeWidget@Slot");
            widget.AddComponent<ProbeWidget>();
            widget.transform.SetParent(root.transform);

            var source = UIBindingGeneratorMenu.Emit(root, "GeneratedProbe", TestContext_);

            // 既有命名规则（UIGeneratorSettings 口径）：字段 = 前缀 + 本地名，数组追加 List；类型统一全名（无 global:: 前缀）。
            StringAssert.Contains("using UnityEngine;", source);
            StringAssert.Contains("[DisallowMultipleComponent]", source);
            StringAssert.Contains("#region 变量 [VARIABLES]", source);
            StringAssert.Contains("[SerializeField] private UnityEngine.UI.Text m_TextName;", source);
            StringAssert.Contains("public UnityEngine.UI.Text TextName => m_TextName;", source);
            StringAssert.Contains("public Moirai.Atropos.UI.Controls.ITextView TextNameLabel;", source);
            StringAssert.Contains("new Moirai.Atropos.UI.UGUI.Controls.UGUITextView(m_TextName)", source);
            StringAssert.Contains("[SerializeField] private UnityEngine.UI.Button m_BtnSubmit;", source);
            StringAssert.Contains("public Moirai.Atropos.UI.Controls.IButtonView BtnSubmitButton;", source);
            StringAssert.Contains("[SerializeField] private UnityEngine.UI.Button[] m_BtnTabList;", source);
            StringAssert.Contains("public Moirai.Atropos.UI.Controls.IButtonView[] BtnTabList;", source);
            StringAssert.Contains("[SerializeField] private Moirai.Atropos.UI.Tests.EditorMode.Binding.ProbeWidget m_ProbeWidgetSlot;", source);
            StringAssert.DoesNotContain("global::", source);
            StringAssert.DoesNotContain("TODO_VM_MEMBER", source);
        }

        [Test]
        public void Emit_非法节点字符_清洗字段名与绑定成员名()
        {
            var root = new GameObject("Probe");
            MakeChild<Text>(root, "Text@Bad Name\"Quote");

            var source = UIBindingGeneratorMenu.Emit(root, "GeneratedProbe", TestContext_);

            StringAssert.Contains("m_TextBadNameQuote", source);
            StringAssert.DoesNotContain("m_Bad Name", source);
        }

        [Test]
        public void TryBind_挂载Binder并回写单控件数组与Widget引用()
        {
            var root = new GameObject("Probe");
            var text = MakeChild<Text>(root, "Text@Name");
            var submit = MakeChild<Button>(root, "Btn@Submit");
            var first = MakeChild<Button>(root, "*Btn@Tab*0");
            var second = MakeChild<Button>(root, "*Btn@Tab*1");
            var widget = new GameObject("ProbeWidget@Slot");
            widget.AddComponent<ProbeWidget>();
            widget.transform.SetParent(root.transform);

            var attached = UIBindingGeneratorMenu.TryBind(root, nameof(GeneratorProbeBinder));

            Assert.IsTrue(attached);
            var binder = root.GetComponent<GeneratorProbeBinder>();
            Assert.IsNotNull(binder);
            var serialized = new SerializedObject(binder);
            Assert.AreSame(text.GetComponent<Text>(), serialized.FindProperty("m_TextName").objectReferenceValue);
            Assert.AreSame(submit.GetComponent<Button>(), serialized.FindProperty("m_BtnSubmit").objectReferenceValue);
            Assert.AreSame(widget.GetComponent<ProbeWidget>(), serialized.FindProperty("m_ProbeWidgetSlot").objectReferenceValue);
            var tabs = serialized.FindProperty("m_BtnTabList");
            Assert.AreEqual(2, tabs.arraySize);
            Assert.AreSame(first.GetComponent<Button>(), tabs.GetArrayElementAtIndex(0).objectReferenceValue);
            Assert.AreSame(second.GetComponent<Button>(), tabs.GetArrayElementAtIndex(1).objectReferenceValue);

            Assert.IsTrue(UIBindingGeneratorMenu.TryBind(root, nameof(GeneratorProbeBinder)));
            Assert.AreSame(binder, root.GetComponent<GeneratorProbeBinder>(), "刷新不得重复挂载 Binder。");
        }

        [Test]
        public void GetAssetPath_预制体模式根节点_返回阶段资产路径()
        {
            var stage = PrefabStageUtility.OpenPrefab(BindPathProbePath);
            Assert.IsNotNull(stage, "预制体模式未打开。");

            try
            {
                Assert.AreEqual(BindPathProbePath,
                    UIBindingGeneratorMenu.GetAssetPath(stage.prefabContentsRoot));

                var child = new GameObject("Child");
                child.transform.SetParent(stage.prefabContentsRoot.transform);
                Assert.AreEqual(BindPathProbePath, UIBindingGeneratorMenu.GetAssetPath(child));
            }
            finally
            {
                StageUtility.GoToMainStage();
            }
        }

        [Test]
        public void GetBinderOutputPath_生成文件_以g_cs结尾()
        {
            var outputPath = UIBindingGeneratorMenu.GetBinderOutputPath("Assets/Scripts/GameLogic/Runtime/UI/Window", "DemoBinder");

            Assert.AreEqual("Assets/Scripts/GameLogic/Runtime/UI/Window/DemoBinder.g.cs", outputPath);
        }

        [Test]
        public void IsLegacyCombinedGeneratedContent_新范式Binder单文件_不判为旧组合文件()
        {
            const string binderOnly = "namespace Demo { partial class DemoBinder : UIBindComponent { } }";
            const string legacyCombined =
                "namespace Demo { partial class DemoBinder : UIBindComponent { } partial class Demo { } }";

            Assert.IsFalse(UIBindingGeneratorMenu.IsLegacyCombinedGeneratedContent(binderOnly, "Demo"),
                "仅含 Binder partial 的生成文件不得被误判为旧组合文件（否则无法刷新）。");
            Assert.IsTrue(UIBindingGeneratorMenu.IsLegacyCombinedGeneratedContent(legacyCombined, "Demo"),
                "同时含 Binder 与视图 partial 的旧组合文件必须被识别。");
        }

        private static GameObject MakeChild<TComponent>(GameObject parent, string name)
            where TComponent : Component
        {
            var child = new GameObject(name, typeof(TComponent));
            child.transform.SetParent(parent.transform);
            return child;
        }
    }

    public sealed class GeneratorProbeViewModel
    {
        public readonly ObservableProperty<string> Name = new ObservableProperty<string>("hero");
        public UICommand Submit = new UICommand(() => { });
        public UICommand Tab = new UICommand(() => { });
    }

    [ViewModel(typeof(GeneratorProbeViewModel))]
    public partial class GeneratorProbeBinder : UIBindComponent
    {
        [SerializeField] private Text m_TextName;
        public Text TextName => m_TextName;
        [SerializeField] private Button m_BtnSubmit;
        public Button BtnSubmit => m_BtnSubmit;
        [SerializeField] private Button[] m_BtnTabList;
        public Button[] BtnTabListRaw => m_BtnTabList;
        [SerializeField] private ProbeWidget m_ProbeWidgetSlot;
        public ProbeWidget ProbeWidgetSlot => m_ProbeWidgetSlot;

        public ITextView TextNameLabel;
        public IButtonView BtnSubmitButton;
        public IButtonView[] BtnTabList;

        private void Awake()
        {
            if (m_TextName != null)
            {
                TextNameLabel = new UGUITextView(m_TextName);
            }

            if (m_BtnSubmit != null)
            {
                BtnSubmitButton = new UGUIButtonView(m_BtnSubmit);
            }

            if (m_BtnTabList != null)
            {
                BtnTabList = new IButtonView[m_BtnTabList.Length];
                for (var i = 0; i < m_BtnTabList.Length; i++)
                {
                    if (m_BtnTabList[i] != null)
                    {
                        BtnTabList[i] = new UGUIButtonView(m_BtnTabList[i]);
                    }
                }
            }
        }
    }
}
