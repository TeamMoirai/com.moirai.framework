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

        [Test]
        public void 已登记绑定_解析_返回绑定物体()
        {
            var bound = Spawn("BoundRoot");
            bound.AddComponent<UIRootBinding>().Internal_Bind();

            Assert.AreSame(bound.transform, UIRootBinding.TryResolve());
        }

        [Test]
        public void 无登记_编辑态解析_返回空且不认领同名场景根()
        {
            Spawn(UIRootBinding.DEFAULT_ROOT_NAME);

            Assert.IsNull(UIRootBinding.TryResolve(), "编辑态不得把场景同名物体当运行期 UI 根。");
        }

        [Test]
        public void 无登记_确保根_新建即登记且二次调用不重复建()
        {
            var first = UIRootBinding.Internal_ResolveOrCreate("RuntimeCreatedRoot");
            _spawned.Add(first.gameObject);
            var second = UIRootBinding.Internal_ResolveOrCreate("RuntimeCreatedRoot");

            Assert.AreEqual("RuntimeCreatedRoot", first.name);
            Assert.AreSame(first, second, "兜底新建必须就地登记，第二次直接走绑定档。");
        }

        [Test]
        public void 无登记_公开确保根_编辑态新建同名UIRoot并登记()
        {
            var created = UIRootBinding.ResolveOrCreate();
            _spawned.Add(created.gameObject);

            Assert.AreEqual(UIRootBinding.DEFAULT_ROOT_NAME, created.name);
            Assert.AreSame(created, UIRootBinding.TryResolve());
        }

        [Test]
        public void 确保根新建_物体自带绑定组件()
        {
            var created = UIRootBinding.Internal_ResolveOrCreate("RuntimeCreatedRoot");
            try
            {
                Assert.IsNotNull(created.GetComponent<UIRootBinding>(), "兜底根必须挂上绑定，后续解析才走第一档。");
            }
            finally
            {
                UObject.DestroyImmediate(created.gameObject);
            }
        }

        [Test]
        public void 按名认领_场景存在激活同名根_就地补挂并登记()
        {
            var named = Spawn("AdoptedRoot");

            var adopted = UIRootBinding.Internal_AdoptNamedRoot("AdoptedRoot", out var inactiveMatch);

            Assert.AreSame(named.transform, adopted);
            Assert.IsFalse(inactiveMatch);
            Assert.IsNotNull(named.GetComponent<UIRootBinding>(), "认领到的根必须就地补挂绑定。");
            Assert.AreSame(named.transform, UIRootBinding.TryResolve(), "补挂之后走第一档。");
        }

        [Test]
        public void 按名认领_同名根未激活_不认领也不补挂()
        {
            var inactive = Spawn("InactiveRoot");
            inactive.SetActive(false);

            var adopted = UIRootBinding.Internal_AdoptNamedRoot("InactiveRoot", out var inactiveMatch);

            Assert.IsNull(adopted, "未激活的同名根不能当 UI 根，否则界面全部不可见。");
            Assert.IsTrue(inactiveMatch);
            Assert.IsNull(inactive.GetComponent<UIRootBinding>());
        }

        [Test]
        public void 重复登记_后到根_不认领不销毁仅报警()
        {
            var incumbent = Spawn("IncumbentRoot");
            incumbent.AddComponent<UIRootBinding>().Internal_Bind();
            var challenger = Spawn("ChallengerRoot");
            var challengerBinding = challenger.AddComponent<UIRootBinding>();

            var warnings = new List<string>();
            void OnMessage(LogHandler.ELogLevel level, string message, Exception _)
            {
                if (level == LogHandler.ELogLevel.Warning)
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

        [Test]
        public void 登记物体销毁_解析_回落且不吊死在旧引用()
        {
            var bound = Spawn("DyingRoot");
            bound.AddComponent<UIRootBinding>().Internal_Bind();
            UObject.DestroyImmediate(bound);

            Assert.IsNull(UIRootBinding.TryResolve(), "登记物体销毁后解析须落空，不得返回已销毁引用。");

            var rebuilt = UIRootBinding.Internal_ResolveOrCreate("RebuiltRoot");
            try
            {
                Assert.IsNotNull(rebuilt);
                Assert.AreNotSame(bound, rebuilt.gameObject);
            }
            finally
            {
                UObject.DestroyImmediate(rebuilt.gameObject);
            }
        }

        [Test]
        public void 根下未激活画布_FindInRoot_按档开关命中()
        {
            var bound = Spawn("CanvasRoot");
            bound.AddComponent<UIRootBinding>().Internal_Bind();
            var canvasObject = Spawn("NestedCanvas");
            canvasObject.transform.SetParent(bound.transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvasObject.SetActive(false);

            Assert.AreSame(canvas, UIRootBinding.FindInRoot<Canvas>(), "默认档要能认领未激活子级上的画布。");
            Assert.IsNull(UIRootBinding.FindInRoot<Canvas>(false), "关闭含未激活时不得命中未激活画布。");
        }

        [Test]
        public void 无登记_FindInRoot_返回空()
        {
            Assert.IsNull(UIRootBinding.FindInRoot<Canvas>());
        }

        [Test]
        public void TryResolve_无登记_返回空且不新建物体()
        {
            var before = UnityUtility.FindObjectsByType<GameObject>().Length;

            Assert.IsNull(UIRootBinding.TryResolve());
            Assert.AreEqual(before, UnityUtility.FindObjectsByType<GameObject>().Length,
                "UIRootBinding.TryResolve 是只查不建的公开查询，不得产生兜底新建。");
        }

        private GameObject Spawn(string name)
        {
            var spawned = new GameObject(name);
            _spawned.Add(spawned);
            return spawned;
        }
    }
}
