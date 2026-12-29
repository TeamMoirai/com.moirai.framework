using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using MAtropos = Moirai.Atropos;
using Inp = Moirai.Atropos.Input;

namespace Service.Input
{
    /// <summary>
    /// 移动端后端与虚拟组件的生命周期、注册表缓存一致性及跨帧重置测试。
    /// </summary>
    /// <remarks>反射白名单用途：仅唤起 EditMode 下不会自动执行的生命周期回调（OnDisable/Update），不读写任何私有字段。</remarks>
    [TestFixture]
    public sealed class UIMobileLifecycleAndCacheTests
    {
        private const BindingFlags LifecycleFlags = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly List<GameObject> _objects = new List<GameObject>();
        private Inp.UIMobileInputBackend _handler;

        [SetUp]
        public void SetUp()
        {
            ClearRegistry();
            _handler = new Inp.UIMobileInputBackend();
            ((MAtropos.IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            ((MAtropos.IServiceLifecycle)_handler).Destroy();
            _handler = null;

            for (int i = 0; i < _objects.Count; i++)
            {
                if (_objects[i] != null) Object.DestroyImmediate(_objects[i]);
            }
            _objects.Clear();
            ClearRegistry();
        }

        [Test]
        public void Button_DisabledWhileHeld_DoesNotStayPressedOnReEnable()
        {
            var button = CreateButton("Fire");
            button.Press(Time.frameCount);
            Assert.IsTrue(_handler.GetBool("Fire"));

            InvokeLifecycle(button, "OnDisable");
            Assert.IsFalse(_handler.GetBool("Fire"), "注销后查询不得继续命中已失效的正缓存");

            InvokeLifecycle(button, "OnEnable");
            Assert.IsFalse(_handler.GetBool("Fire"), "重新启用不得恢复禁用前残留的按住值");
        }

        [Test]
        public void Button_OverriddenByDuplicateRegistration_PreservesLiveCache()
        {
            var first = CreateButton("Fire");
            first.Press(Time.frameCount);
            Assert.IsTrue(_handler.GetBool("Fire"), "前置：正缓存已缓存第一个实例");

            var second = CreateButton("Fire");
            Inp.UIMobileInputRegistry.Register(second);

            Assert.IsTrue(_handler.GetBool("Fire"), "存活的正缓存保持原输入源，不因注册表版本变化切换");
            Object.DestroyImmediate(first.gameObject);
            Assert.IsFalse(_handler.GetBool("Fire"), "原输入源销毁后才解析新实例");
        }

        [Test]
        public void Axes_ResetAllInputStates_StaysZeroOnSubsequentUpdate()
        {
            var go = Track(new GameObject("axes", typeof(RectTransform)));
            var axes = go.AddComponent<Inp.InputAxes>();
            axes.m_ActionName = "Move";
            InvokeLifecycle(axes, "Awake");
            Inp.UIMobileInputRegistry.Register(axes);

            axes.OnDrag(new PointerEventData(null) { delta = new Vector2(80f, 40f) });
            InvokeLifecycle(axes, "Update");
            Assert.Greater(_handler.GetVector2("Move").magnitude, 0.1f, "前置：摇杆已偏移");

            _handler.ResetAllInputStates();
            InvokeLifecycle(axes, "Update");

            Assert.AreEqual(Vector2.zero, _handler.GetVector2("Move"), "重置后后续帧不得从残留位移恢复非零输入");
        }

        private static void ClearRegistry() => Inp.UIMobileInputRegistry.ResetStaticsForDomainReloadDisabled();

        private static void InvokeLifecycle(Object component, string methodName)
        {
            var method = component.GetType().GetMethod(methodName, LifecycleFlags);
            Assert.IsNotNull(method, $"找不到生命周期方法 {methodName}");
            method.Invoke(component, null);
        }

        private GameObject Track(GameObject go)
        {
            _objects.Add(go);
            return go;
        }

        private Inp.InputButton CreateButton(string actionName)
        {
            var go = Track(new GameObject("btn-" + actionName));
            var button = go.AddComponent<Inp.InputButton>();
            button.m_ActionName = actionName;
            Inp.UIMobileInputRegistry.Register(button);
            return button;
        }
    }
}
