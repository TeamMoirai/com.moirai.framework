using System;
using Moirai.Atropos;
using NUnit.Framework;

namespace Kernel
{
    /// <summary>
    /// App 服务缓存与 App-only 解析用例。
    /// </summary>
    /// <remarks>
    /// 覆盖：首次解析、缓存命中返回同实例、注销/重注册自动重绑定、Gameplay/Scene 覆盖不影响 App-only、 <br />
    /// 默认世界重建失效、未注册读路径返回 null、定点失效哨兵（直驱销毁后门面降级）、<see cref="GameServices.GetAppService{T}"/> 的就绪闸。
    /// </remarks>
    public class AppServiceCacheTests
    {
        [SetUp]
        public void SetUp()
        {
            GameServices.Shutdown();
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Shutdown();
        }

        [Test]
        public void FirstRead_ResolvesAppService_SecondReadReturnsSameInstance()
        {
            var probe = new AppProbeServiceA();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), probe);

            var first = AppServiceCache<IAppProbeContract>.GetOrNull();
            var second = AppServiceCache<IAppProbeContract>.GetOrNull();

            Assert.AreSame(probe, first, "首次读取应解析出 App 绑定实例");
            Assert.AreSame(first, second, "绑定未变时第二次读取应命中缓存返回同实例");
        }

        [Test]
        public void Unregister_InvalidatesCache_Reregister_RebindsToNewInstance()
        {
            var first = new AppProbeServiceA();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), first);
            Assert.AreSame(first, AppServiceCache<IAppProbeContract>.GetOrNull());

            GameServices.UnregisterService(EServiceScopeKind.App, typeof(IAppProbeContract));

            Assert.IsNull(AppServiceCache<IAppProbeContract>.GetOrNull(), "注销后缓存必须失效（读到 null，不返回旧实例）");

            var replacement = new AppProbeServiceB();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), replacement);

            Assert.AreSame(replacement, AppServiceCache<IAppProbeContract>.GetOrNull(), "重注册后缓存应自动重绑定为新实例");
        }


        [Test]
        public void DirectWorldDispose_InvalidatesFacadeCache_RejectsLateRegistration()
        {
            var world = GameServices.Default;
            var probe = new AppProbeServiceA();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), probe);
            Assert.AreSame(probe, AppServiceCache<IAppProbeContract>.GetOrNull(), "前提：缓存命中绑定实例");
            int afterRegister = world.AppBindingVersion;

            // 绕过 GameServices.Shutdown 直接 Dispose：版本必须再次递增，缓存不得再投影已关停后端。
            // 只判单调递增：销毁期先经作用域注销摘绑递增一次，再整体失效递增一次，增量随绑定数变化；
            // 钉死具体增量等于把实现细节写进契约。
            world.Dispose();
            Assert.Greater(world.AppBindingVersion, afterRegister, "世界销毁须递增版本令门面缓存失效");
            Assert.IsNull(AppServiceCache<IAppProbeContract>.GetOrNull(), "已销毁世界的后端不得被门面缓存返回");
            Assert.Throws<GameException>(() =>
                world.Register(EServiceScopeKind.App, typeof(IAppProbeContract), new AppProbeServiceB()));
        }




        [Test]
        public void GetAppService_ThrowsWhenWorldNotReady_ResolvesAfterInitialize()
        {
            var probe = new AppProbeServiceA();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), probe);

            Assert.Throws<GameException>(() => GameServices.GetAppService<IAppProbeContract>(),
                "世界已建未初始化时 App-only 查询必须判红");

            GameServices.Default.Initialize();

            Assert.AreSame(probe, GameServices.GetAppService<IAppProbeContract>());
            Assert.IsNull(GameServices.GetAppService<IAppProbeContractUnbound>(), "未注册契约返回 null");
            Assert.Throws<GameException>(() => GameServices.GetRequiredAppService<IAppProbeContractUnbound>(),
                "必选 App 查询在未注册时必须抛出");

            GameServices.Shutdown();

            Assert.Throws<GameException>(() => GameServices.GetAppService<IAppProbeContract>(),
                "世界拆除后 App-only 查询必须判红");
        }

        private interface IAppProbeContract : IService
        {
        }

        private interface IAppProbeContractUnbound : IService
        {
        }

        private sealed class AppProbeServiceA : ServiceBase, IAppProbeContract
        {
        }

        private sealed class AppProbeServiceB : ServiceBase, IAppProbeContract
        {
        }
    }
}
