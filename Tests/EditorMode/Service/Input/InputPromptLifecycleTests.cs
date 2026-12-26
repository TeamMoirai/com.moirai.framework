#if ENABLE_INPUT_SYSTEM
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Prompts = Moirai.Atropos.Input.Prompts;

namespace Service.Input
{
    /// <summary>
    /// 提示组件的订阅对称性测试：IsValid 变化不得导致 OnDisable 漏退订。
    /// </summary>
    /// <remarks>反射白名单用途：仅唤起非 ExecuteInEditMode 组件的生命周期回调 OnEnable/OnDisable，不读写私有字段。</remarks>
    [TestFixture]
    public sealed class InputPromptLifecycleTests
    {
        private const BindingFlags LifecycleFlags = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject _go;
        private Image _image;
        private Prompts.PromptActionIcon _icon;

        [SetUp]
        public void SetUp()
        {
            Prompts.InputDevicePromptSystem.Shutdown();
        }

        [TearDown]
        public void TearDown()
        {
            if (_icon != null && _image != null)
            {
                var so = new SerializedObject(_icon);
                so.FindProperty("m_Image").objectReferenceValue = _image;
                so.ApplyModifiedPropertiesWithoutUndo();
                InvokeBaseLifecycle("OnDisable");
            }

            if (_go != null) Object.DestroyImmediate(_go);
            Prompts.InputDevicePromptSystem.Shutdown();
        }

        [Test]
        public void PromptIcon_BindingInvalidatedBeforeDisable_UnsubscribesCleanly()
        {
            _go = new GameObject("prompt-icon", typeof(RectTransform));
            _go.SetActive(false);
            _image = _go.AddComponent<Image>();
            _icon = _go.AddComponent<Prompts.PromptActionIcon>();
            _go.SetActive(true);

            var so = new SerializedObject(_icon);
            so.FindProperty("m_Image").objectReferenceValue = _image;
            so.ApplyModifiedPropertiesWithoutUndo();

            int baseline = Prompts.InputDevicePromptSystem.OnActiveDeviceChanged?.GetInvocationList().Length ?? 0;
            InvokeBaseLifecycle("OnEnable");
            Assert.AreEqual(baseline + 1, Prompts.InputDevicePromptSystem.OnActiveDeviceChanged.GetInvocationList().Length);

            var clearSo = new SerializedObject(_icon);
            clearSo.FindProperty("m_Image").objectReferenceValue = null;
            clearSo.ApplyModifiedPropertiesWithoutUndo();

            InvokeBaseLifecycle("OnDisable");

            int after = Prompts.InputDevicePromptSystem.OnActiveDeviceChanged?.GetInvocationList().Length ?? 0;
            Assert.AreEqual(baseline, after, "组件内部引用失效后 OnDisable 仍必须摘除自己在 OnEnable 注册的订阅");
        }

        [Test]
        public void PromptIcon_BindingsChangedSubscription_SymmetricWithLifecycle()
        {
            // 绑定变化（重绑 / 重置 / 读档）后提示要刷新：订阅同样必须与 OnEnable 对称，引用失效时不订阅
            _go = new GameObject("prompt-icon", typeof(RectTransform));
            _go.SetActive(false);
            _image = _go.AddComponent<Image>();
            _icon = _go.AddComponent<Prompts.PromptActionIcon>();
            _go.SetActive(true);

            var so = new SerializedObject(_icon);
            so.FindProperty("m_Image").objectReferenceValue = _image;
            so.ApplyModifiedPropertiesWithoutUndo();

            int baseline = Prompts.InputDevicePromptSystem.OnBindingsChanged.GetInvocationList().Length;
            InvokeBaseLifecycle("OnEnable");
            Assert.AreEqual(baseline + 1, Prompts.InputDevicePromptSystem.OnBindingsChanged.GetInvocationList().Length,
                "有效组件在 OnEnable 订阅绑定变化");

            InvokeBaseLifecycle("OnDisable");
            Assert.AreEqual(baseline, Prompts.InputDevicePromptSystem.OnBindingsChanged.GetInvocationList().Length,
                "OnDisable 摘除绑定变化订阅");

            var clearSo = new SerializedObject(_icon);
            clearSo.FindProperty("m_Image").objectReferenceValue = null;
            clearSo.ApplyModifiedPropertiesWithoutUndo();
            InvokeBaseLifecycle("OnEnable");
            Assert.AreEqual(baseline, Prompts.InputDevicePromptSystem.OnBindingsChanged.GetInvocationList().Length,
                "内部引用失效时不建立订阅");
        }

        private void InvokeBaseLifecycle(string methodName)
        {
            var method = typeof(Prompts.InputSystemPromptBase).GetMethod(methodName, LifecycleFlags);
            Assert.IsNotNull(method);
            method.Invoke(_icon, null);
        }
    }
}
#endif
