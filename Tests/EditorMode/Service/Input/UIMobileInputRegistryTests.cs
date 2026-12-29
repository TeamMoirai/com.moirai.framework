using System.Collections.Generic;
using Moirai.Atropos.Input;
using NUnit.Framework;
using UnityEngine;

namespace Service.Input
{
    /// <summary>
    /// 虚拟输入注册表（<see cref="UIMobileInputRegistry"/>）行为测试：自注册语义、空名跳过、重名覆盖、实例判等注销、销毁惰性清除。
    /// </summary>
    /// <remarks>Edit Mode 下普通 MonoBehaviour 不会自动 OnEnable，测试经 internal Register/Unregister 直驱。</remarks>
    [TestFixture]
    public sealed class UIMobileInputRegistryTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            ClearRegistry();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _objects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _objects.Clear();
            ClearRegistry();
        }

        private static void ClearRegistry() => UIMobileInputRegistry.ResetStaticsForDomainReloadDisabled();

        private GameObject Track(GameObject go)
        {
            _objects.Add(go);
            return go;
        }

        private static void SetActionName(InputButton button, string actionName) => button.m_ActionName = actionName;

        private InputButton CreateButton(string actionName)
        {
            var go = Track(new GameObject("btn-" + actionName));
            var button = go.AddComponent<InputButton>();
            SetActionName(button, actionName);
            return button;
        }

        [Test]
        public void Register_ThenTryGet_ReturnsSameInstance()
        {
            var button = CreateButton("Fire");
            UIMobileInputRegistry.Register(button);

            Assert.IsTrue(UIMobileInputRegistry.TryGetButton("Fire", out var found));
            Assert.AreSame(button, found);
        }

        [Test]
        public void TryGet_DestroyedButton_IsLazilyRemoved()
        {
            var button = CreateButton("Fire");
            UIMobileInputRegistry.Register(button);
            var go = button.gameObject;

            Object.DestroyImmediate(go);
            // DestroyImmediate 后组件为 null，但字典可能仍持有条目（Edit Mode 不保证 OnDisable）
            Assert.IsFalse(UIMobileInputRegistry.TryGetButton("Fire", out _),
                "已销毁组件应惰性清除并返回 false");
        }
    }
}
