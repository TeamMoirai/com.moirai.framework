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
        public void AppBindingVersion_IncrementsOnAppBindingChangesOnly()
        {
            var world = GameServices.Default;
            int baseline = world.AppBindingVersion;

            var appService = new AppProbeServiceA();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), appService);
            Assert.AreEqual(baseline + 1, world.AppBindingVersion, "App 绑定新增应递增版本");

            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), appService);
            Assert.AreEqual(baseline + 1, world.AppBindingVersion, "同实例幂等重复注册不得递增版本");

            GameServices.RegisterService(EServiceScopeKind.Gameplay, typeof(IAppProbeContract), new AppProbeServiceB());
            Assert.AreEqual(baseline + 1, world.AppBindingVersion, "Gameplay 绑定变化不得递增 App 版本");

            GameServices.UnregisterService(EServiceScopeKind.App, typeof(IAppProbeContract));
            Assert.AreEqual(baseline + 2, world.AppBindingVersion, "App 绑定移除应递增版本");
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
        public void GameplayOverride_DoesNotAffectAppOnlyResolution()
        {
            var world = GameServices.Default;
            var appService = new AppProbeServiceA();
            var gameplayService = new AppProbeServiceB();
            world.Register(EServiceScopeKind.App, typeof(IAppProbeContract), appService);
            world.Register(EServiceScopeKind.Gameplay, typeof(IAppProbeContract), gameplayService);

            Assert.AreSame(gameplayService, world.GetService<IAppProbeContract>(),
                "前提：跨作用域解析按 Gameplay > Scene > App 取最优");
            Assert.IsTrue(world.TryGetApp(out IAppProbeContract appOnly));
            Assert.AreSame(appService, appOnly, "App-only 解析必须无视 Gameplay 覆盖");
            Assert.AreSame(appService, AppServiceCache<IAppProbeContract>.GetOrNull(),
                "门面缓存读的是 App 绑定，不得被 Gameplay 实例劫持");
        }

        [Test]
        public void WorldRebuild_InvalidatesCachedService()
        {
            var first = new AppProbeServiceA();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), first);
            Assert.AreSame(first, AppServiceCache<IAppProbeContract>.GetOrNull());

            GameServices.Shutdown();

            Assert.IsNull(AppServiceCache<IAppProbeContract>.GetOrNull(), "世界拆除后缓存不得返回已销毁实例");

            var second = new AppProbeServiceB();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), second);

            Assert.AreSame(second, AppServiceCache<IAppProbeContract>.GetOrNull(), "默认世界重建后缓存应重绑定为新实例");
        }

        [Test]
        public void InvalidateIf_MatchingInstance_DegradesUntilBindingChanges()
        {
            var probe = new AppProbeServiceA();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), probe);
            Assert.AreSame(probe, AppServiceCache<IAppProbeContract>.GetOrNull());

            // 处理器直驱销毁（容器绑定仍在）：读面必须降级为未绑定，不得把已销毁实例重新投影回来
            AppServiceCache<IAppProbeContract>.InvalidateIf(probe);
            Assert.IsNull(AppServiceCache<IAppProbeContract>.GetOrNull(),
                "定点失效后、绑定未变期间必须维持空读数");

            // 任何真实绑定变化（先注销再注册）都会递增版本、绕过哨兵走重绑定；
            // 同契约直接换实例会被内核重复契约策略拦下（无绑定变化、版本不递增），哨兵维持原判。
            var replacement = new AppProbeServiceB();
            GameServices.UnregisterService(EServiceScopeKind.App, typeof(IAppProbeContract));
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAppProbeContract), replacement);
            Assert.AreSame(replacement, AppServiceCache<IAppProbeContract>.GetOrNull(),
                "绑定变化后缓存应重绑定到新实例");

            // 非缓存实例的失效请求是空操作
            AppServiceCache<IAppProbeContract>.InvalidateIf(new AppProbeServiceB());
            Assert.AreSame(replacement, AppServiceCache<IAppProbeContract>.GetOrNull());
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
