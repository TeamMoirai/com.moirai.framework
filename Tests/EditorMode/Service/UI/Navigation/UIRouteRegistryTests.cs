using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Tests.EditorMode.Navigation
{
    public sealed class UIRouteRegistryTests
    {
        [SetUp]
        public void SetUp()
        {
            UIRouteRegistry.ResetForTests();
        }

        [Test]
        public void Register_重复RouteId_抛出UIException()
        {
            UIRouteRegistry.Register("probe", typeof(RouteProbeWindow), null, typeof(int));

            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIRouteRegistry.Register("probe", typeof(RouteProbeWindow), null, typeof(int)));
        }

        [Test]
        public void Register_空RouteId_抛出UIException()
        {
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIRouteRegistry.Register(string.Empty, typeof(RouteProbeWindow), null, typeof(int)));
        }

        [Test]
        public void Register_空窗口类型_抛出UIException()
        {
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIRouteRegistry.Register("probe", null, null, typeof(int)));
        }

        [Test]
        public void TryResolve_已注册_返回路由条目()
        {
            UIRouteRegistry.Register("probe", typeof(RouteProbeWindow), typeof(object), typeof(int));

            var found = UIRouteRegistry.TryResolve("probe", out var entry);

            Assert.IsTrue(found);
            Assert.AreEqual("probe", entry.RouteId);
            Assert.AreEqual(typeof(RouteProbeWindow), entry.WindowType);
            Assert.AreEqual(typeof(object), entry.ViewModelType);
            Assert.AreEqual(typeof(int), entry.ArgsType);
        }

        [Test]
        public void TryResolve_未注册_返回假()
        {
            var found = UIRouteRegistry.TryResolve("missing", out var entry);

            Assert.IsFalse(found);
            Assert.AreEqual(default, entry.RouteId);
        }

        private sealed class RouteProbeWindow : UIWindow
        {
        }
    }
}
