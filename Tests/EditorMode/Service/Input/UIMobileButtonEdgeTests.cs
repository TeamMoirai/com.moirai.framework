using System.Collections.Generic;
using Moirai.Atropos.Input;
using NUnit.Framework;
using UnityEngine;

namespace Service.Input
{
    /// <summary>
    /// 移动端虚拟按钮边沿与 Handler 查询契约测试。
    /// </summary>
    /// <remarks>
    /// 边沿在 <see cref="InputButton"/> 指针事件里按帧闩锁：同帧点按不丢边、未查询帧不产生假边沿、Reset 清掉残留状态。 <br />
    /// Edit Mode 帧号不推进，跨帧语义经 <c>WasPressedAt</c>/<c>WasReleasedAt</c> 注入帧号验证；Handler 路径使用当前 <c>Time.frameCount</c> 验证同帧幂等。
    /// </remarks>
    [TestFixture]
    public sealed class UIMobileButtonEdgeTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();
        private UIMobileInputBackend _handler;

        [SetUp]
        public void SetUp()
        {
            ClearRegistry();
            _handler = new UIMobileInputBackend();
            ((Moirai.Atropos.IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy();
            _handler = null;

            foreach (var go in _objects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _objects.Clear();
            ClearRegistry();
        }

        private static void ClearRegistry() => UIMobileInputRegistry.ResetStaticsForDomainReloadDisabled();

        private InputButton CreateRegisteredButton(string actionName)
        {
            var go = new GameObject("btn-" + actionName);
            _objects.Add(go);
            var button = go.AddComponent<InputButton>();
            button.m_ActionName = actionName;
            UIMobileInputRegistry.Register(button);
            return button;
        }

        #region 组件边沿闩锁 [COMPONENT EDGE]

        [Test]
        public void Press_LatchesEdgeOnlyOnThatFrame()
        {
            var go = new GameObject("edge");
            _objects.Add(go);
            var button = go.AddComponent<InputButton>();

            button.Press(10);

            Assert.IsTrue(button.WasPressedAt(10));
            Assert.IsFalse(button.WasPressedAt(11));
            Assert.IsTrue(button.BoolValue);
        }

        #endregion

        #region Handler 查询契约 [HANDLER CONTRACT]

        [Test]
        public void Handler_PrefersGroupQualifiedThenFallsBackToFlat()
        {
            CreateRegisteredButton("Player/Fire");
            CreateRegisteredButton("Fire");

            int frame = Time.frameCount;
            UIMobileInputRegistry.TryGetButton("Player/Fire", out var combined);
            UIMobileInputRegistry.TryGetButton("Fire", out var flat);
            combined.Press(frame);

            Assert.IsTrue(_handler.GetButtonDown("Fire", "Player"), "应命中 Group/Name");
            Assert.IsFalse(_handler.GetButtonDown("Fire"), "平铺名是另一组件，不应串边沿");

            flat.Press(frame);
            Assert.IsTrue(_handler.GetButtonDown("Fire"));
        }

        #endregion
    }
}
