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

        /// <summary>
        /// 原名：Register_重复RouteId_抛出UIException
        /// </summary>
        [Test]
        public void Register_DuplicateRouteId_ThrowsUIException()
        {
            UIRouteRegistry.Register("probe", typeof(RouteProbeWindow), null, typeof(int));

            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIRouteRegistry.Register("probe", typeof(RouteProbeWindow), null, typeof(int)));
        }

        /// <summary>
        /// 原名：Register_空RouteId_抛出UIException
        /// </summary>
        [Test]
        public void Register_EmptyRouteId_ThrowsUIException()
        {
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIRouteRegistry.Register(string.Empty, typeof(RouteProbeWindow), null, typeof(int)));
        }

        /// <summary>
        /// 原名：TryResolve_已注册_返回路由条目
        /// </summary>
        [Test]
        public void TryResolve_Registered_ReturnsEntry()
        {
            UIRouteRegistry.Register("probe", typeof(RouteProbeWindow), typeof(object), typeof(int));

            var found = UIRouteRegistry.TryResolve("probe", out var entry);

            Assert.IsTrue(found);
            Assert.AreEqual("probe", entry.RouteId);
            Assert.AreEqual(typeof(RouteProbeWindow), entry.WindowType);
            Assert.AreEqual(typeof(object), entry.ViewModelType);
            Assert.AreEqual(typeof(int), entry.ArgsType);
        }

        private sealed class RouteProbeWindow : UIWindow
        {
        }
    }
}
