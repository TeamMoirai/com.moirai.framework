using Dbg = Moirai.Atropos.Debugger;
using NUnit.Framework;

namespace Service.Debugger
{
    /// <summary>
    /// 内置调试窗口的注册时机测试：注册跟着激活走，而不是在 <c>OnInit</c> 里无条件构造全部窗体。
    /// </summary>
    /// <remarks>
    /// 生产默认（<see cref="Dbg.DebuggerActiveWindowType.AlwaysClose"/>， <br />
    /// 或 <see cref="Dbg.DebuggerActiveWindowType.OnlyOpenWhenDevelopment"/> 且非 debug 构建）从不打开调试器，这段构造与 <c>Initialize</c> 是纯启动开销； <br />
    /// 运行期从关切到开时必须补齐，且只补一次。 <br />
    /// 激活策略经处理器的 internal 覆盖点给定，不改设置资产（那是跨夹具共享的全局配置）；编辑器里默认策略恰好落在「激活」一侧，未激活形态不覆盖就测不到。
    /// </remarks>
    [TestFixture]
    public sealed class DebuggerWindowRegistrationTests
    {
        [Test]
        public void InternalInit_AlwaysClose_RegistersNoBuiltInWindows()
        {
            var handler = new Dbg.DefaultDebuggerBackend();
            handler.Internal_ActiveWindowTypeOverride = Dbg.DebuggerActiveWindowType.AlwaysClose;
            try
            {
                ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();

                Assert.IsFalse(handler.ActiveWindow, "前置条件：AlwaysClose 且未带 -showdebugger 时应为未激活");
                Assert.IsNotNull(handler.WindowRegistry, "注册表仍应随处理器初始化建立");
                Assert.AreEqual(0, handler.WindowRegistry.WindowCount, "未激活的构建不该构造任何内置窗口");
            }
            finally
            {
                ((Moirai.Atropos.IServiceLifecycle)handler).Destroy();
            }
        }

        [Test]
        public void InternalInit_AlwaysOpen_RegistersBuiltInWindows()
        {
            var handler = new Dbg.DefaultDebuggerBackend();
            handler.Internal_ActiveWindowTypeOverride = Dbg.DebuggerActiveWindowType.AlwaysOpen;
            try
            {
                ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();

                Assert.IsTrue(handler.ActiveWindow, "前置条件：AlwaysOpen 应为激活");
                Assert.Greater(handler.WindowRegistry.WindowCount, 0, "激活路径必须填内置窗口，懒建不得把窗口懒没了");
            }
            finally
            {
                ((Moirai.Atropos.IServiceLifecycle)handler).Destroy();
            }
        }

    }
}
