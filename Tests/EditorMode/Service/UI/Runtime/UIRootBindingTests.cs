using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// UI 根绑定：三档解析、手写登记的先到先得与就地补认领。
    /// </summary>
    /// <remarks>
    /// 按名档在编辑态不参与解析（不读也不写场景同名物体），故认领档走 <c>Internal_AdoptNamedRoot</c> 并注入独占根名，
    /// 不把编辑器当前打开的场景当夹具。播放态的持久化与认领联动在 L2 的 <c>UIRootBindingPersistenceTests</c> 判定。
    /// </remarks>
    public sealed class UIRootBindingTests
    {
        /// <summary>本用例创建、需在收尾销毁的物体</summary>
        private readonly List<GameObject> _spawned = new List<GameObject>(4);

        [SetUp]
        public void SetUp()
        {
            UIRootBinding.Internal_ResetForTests();
            Assert.IsNull(UIRootBinding.TryResolve(), "上一个用例留下了未清理的 UI 根登记。");
        }

        [TearDown]
        public void TearDown()
        {
            for (var i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                {
                    UObject.DestroyImmediate(_spawned[i]);
                }
            }

            _spawned.Clear();
            UIRootBinding.Internal_ResetForTests();
        }

        /// <summary>
        /// 原名：已登记绑定_解析_返回绑定物体
        /// </summary>
        [Test]
        public void RegisteredBinding_Resolve_ReturnsBoundObject()
        {
            var bound = Spawn("BoundRoot");
            bound.AddComponent<UIRootBinding>().Internal_Bind();

            Assert.AreSame(bound.transform, UIRootBinding.TryResolve());
        }

        /// <summary>
        /// 原名：无登记_确保根_新建即登记且二次调用不重复建
        /// </summary>
        [Test]
        public void NoRegistration_EnsureRoot_CreatesAndRegistersOnce()
        {
            var first = UIRootBinding.Internal_ResolveOrCreate("RuntimeCreatedRoot");
            _spawned.Add(first.gameObject);
            var second = UIRootBinding.Internal_ResolveOrCreate("RuntimeCreatedRoot");

            Assert.AreEqual("RuntimeCreatedRoot", first.name);
            Assert.AreSame(first, second, "兜底新建必须就地登记，第二次直接走绑定档。");
        }

        /// <summary>
        /// 原名：按名认领_场景存在激活同名根_就地补挂并登记
        /// </summary>
        [Test]
        public void AdoptByName_ActiveSameNamedRoot_AddsBindingAndRegisters()
        {
            var named = Spawn("AdoptedRoot");

            var adopted = UIRootBinding.Internal_AdoptNamedRoot("AdoptedRoot", out var inactiveMatch);

            Assert.AreSame(named.transform, adopted);
            Assert.IsFalse(inactiveMatch);
            Assert.IsNotNull(named.GetComponent<UIRootBinding>(), "认领到的根必须就地补挂绑定。");
            Assert.AreSame(named.transform, UIRootBinding.TryResolve(), "补挂之后走第一档。");
        }

        /// <summary>
        /// 原名：重复登记_后到根_不认领不销毁仅报警
        /// </summary>
        [Test]
        public void DuplicateRegistration_LaterRoot_KeepsIncumbentAndWarns()
        {
            var incumbent = Spawn("IncumbentRoot");
            incumbent.AddComponent<UIRootBinding>().Internal_Bind();
            var challenger = Spawn("ChallengerRoot");
            var challengerBinding = challenger.AddComponent<UIRootBinding>();

            var warnings = new List<string>();
            void OnMessage(LogSink.ELogLevel level, string message, Exception _)
            {
                if (level == LogSink.ELogLevel.Warning)
                {
                    warnings.Add(message);
                }
            }

            LogUtility.onMessageLogged += OnMessage;
            try
            {
                challengerBinding.Internal_Bind();
            }
            finally
            {
                LogUtility.onMessageLogged -= OnMessage;
            }

            Assert.AreSame(incumbent.transform, UIRootBinding.TryResolve(), "先到先得：第二个根不得顶替已登记的根。");
            Assert.IsNotNull(challenger, "落选根只报警，销毁它会带走其下宿主对象。");
            Assert.IsNotEmpty(warnings, "落选必须留一条可检索的告警，否则配置错误无人可见。");
            StringAssert.StartsWith("UIROOT:", warnings[0], "告警文案须带稳定前缀，供日志检索与测试过滤。");
        }

        private GameObject Spawn(string name)
        {
            var spawned = new GameObject(name);
            _spawned.Add(spawned);
            return spawned;
        }
    }
}
