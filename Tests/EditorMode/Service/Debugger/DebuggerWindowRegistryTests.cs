using System.Collections.Generic;
using Dbg = Moirai.Atropos.Debugger;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace Service.Debugger
{
    /// <summary>
    /// 调试器窗口注册表测试：路径树构建、检索、选中、剪除与版本递增。
    /// </summary>
    public sealed class DebuggerWindowRegistryTests
    {
        #region 测试桩 [TEST FAKES]

        private sealed class StubWindow : Dbg.IDebuggerWindow
        {
            public void Initialize(params object[] args)
            {
            }

            public void Shutdown()
            {
            }

            public void OnEnter()
            {
            }

            public void OnLeave()
            {
            }

            public void OnUpdate(float elapseSeconds, float realElapseSeconds)
            {
            }

            public VisualElement CreateView()
            {
                return new VisualElement();
            }
        }

        #endregion

        #region 注册与检索 [REGISTRATION AND LOOKUP]

        [Test]
        public void Register_NestedPath_CreatesIntermediateGroups()
        {
            Dbg.DebuggerWindowRegistry registry = new Dbg.DebuggerWindowRegistry();
            var window = new StubWindow();

            registry.Register("Profiler/Memory/Texture", window);

            Assert.AreSame(window, registry.GetWindow("Profiler/Memory/Texture"));
            Assert.IsNull(registry.GetWindow("Profiler"), "中间目录节点不是窗口");
            Assert.AreEqual(1, registry.Root.Children.Count, "根下 Profiler 目录");

            Dbg.DebuggerWindowNode profiler = registry.Root.Children[0];
            Assert.IsTrue(profiler.IsGroup, "Profiler 应为目录节点");
            Assert.AreEqual(1, profiler.Children.Count, "Profiler 下 Memory 目录");

            Dbg.DebuggerWindowNode memory = profiler.Children[0];
            Assert.IsTrue(memory.IsGroup, "Memory 应为目录节点");
            Assert.AreSame(window, memory.Children[0].Window, "Texture 叶子应绑定窗口");
            Assert.AreEqual("Memory", memory.Name);
            Assert.AreEqual("Profiler/Memory", memory.Path, "中间节点 Path 应为完整目录路径");
        }

        [Test]
        public void Register_DuplicatePath_Throws()
        {
            Dbg.DebuggerWindowRegistry registry = new Dbg.DebuggerWindowRegistry();
            registry.Register("Console", new StubWindow());

            Assert.Throws<GameException>(() => registry.Register("Console", new StubWindow()),
                "重复注册同一路径应抛出 GameException");
        }

        [Test]
        public void Register_NullWindow_Throws()
        {
            Dbg.DebuggerWindowRegistry registry = new Dbg.DebuggerWindowRegistry();

            Assert.Throws<GameException>(() => registry.Register("Console", null),
                "空窗口应抛出 GameException");
        }

        #endregion

        #region 注销与剪除 [UNREGISTER AND PRUNING]

        [Test]
        public void Unregister_Leaf_PrunesEmptyAncestors()
        {
            Dbg.DebuggerWindowRegistry registry = new Dbg.DebuggerWindowRegistry();
            var window = new StubWindow();
            registry.Register("A/B/C", window);

            Assert.IsTrue(registry.Unregister("A/B/C"));
            Assert.IsNull(registry.GetWindow("A/B/C"));
            Assert.AreEqual(0, registry.Root.Children.Count, "空的祖先目录链应被整体剪除");
        }

        #endregion

        #region 选中 [SELECTION]

        [Test]
        public void SelectWindow_ResolvesAndExpandsAncestors()
        {
            Dbg.DebuggerWindowRegistry registry = new Dbg.DebuggerWindowRegistry();
            var window = new StubWindow();
            registry.Register("A/B/C", window);
            Dbg.DebuggerWindowNode groupA = registry.Root.Children[0];

            Assert.IsTrue(registry.SelectWindow("A/B/C"));
            Assert.AreSame(window, registry.SelectedWindow);
            Assert.AreSame(window, registry.SelectedNode.Window);
            Assert.IsTrue(groupA.Expanded, "选中深层窗口应展开祖先目录");
        }

        #endregion

        #region 版本 [VERSION]

        #endregion
    }
}
