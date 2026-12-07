using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// 缓存生命周期契约：停放 TTL 经 Tick 注入假时间到期销毁；重开取消计时；永久停放不销毁。
    /// </summary>
    public sealed class UICacheLifecycleTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            UIWindowRegistry.ResetForTests();
        }

        [UnityTest]
        public IEnumerator Parked_TTL到期_Tick销毁且不依赖真实时钟() => UniTask.ToCoroutine(async () =>
        {
            var service = await OpenCachedServiceAsync(2f);
            var open = await service.OpenAsync<CachedWindow, UIEmptyArgs>("cached", default, default, CancellationToken.None);
            await service.CloseAsync(open.WindowHandle);
            Assert.AreEqual(EUIWindowState.Parked, open.Window.Runtime.State);

            service.Tick(0f, 1f);
            Assert.AreEqual(EUIWindowState.Parked, open.Window.Runtime.State, "未到 TTL 不得销毁。");

            service.Tick(0f, 1.5f);
            Assert.AreEqual(EUIWindowState.Destroyed, open.Window.Runtime.State, "TTL 到期必须销毁。");
            Assert.AreEqual(0, service.Ledger.GetAllWindows().Count);
        });

        [UnityTest]
        public IEnumerator Parked_未到期重新Open_取消销毁计时() => UniTask.ToCoroutine(async () =>
        {
            var service = await OpenCachedServiceAsync(2f);
            var first = await service.OpenAsync<CachedWindow, UIEmptyArgs>("cached", default, default, CancellationToken.None);
            await service.CloseAsync(first.WindowHandle);
            service.Tick(0f, 1.5f);

            var second = await service.OpenAsync<CachedWindow, UIEmptyArgs>("cached", default, default, CancellationToken.None);
            Assert.IsTrue(second.IsSuccess);
            Assert.AreSame(first.Window, second.Window);
            Assert.AreEqual(EUIWindowState.Opened, second.Window.Runtime.State);

            service.Tick(0f, 5f);
            Assert.AreEqual(EUIWindowState.Opened, second.Window.Runtime.State, "重开后停放计时必须取消。");
        });

        [UnityTest]
        public IEnumerator Parked_永久缓存_Tick不销毁() => UniTask.ToCoroutine(async () =>
        {
            var service = await OpenCachedServiceAsync(-1f);
            var open = await service.OpenAsync<CachedWindow, UIEmptyArgs>("cached", default, default, CancellationToken.None);
            await service.CloseAsync(open.WindowHandle);
            Assert.AreEqual(EUIWindowState.Parked, open.Window.Runtime.State);

            service.Tick(0f, 1000f);
            Assert.AreEqual(EUIWindowState.Parked, open.Window.Runtime.State, "永久停放档不得被 Tick 销毁。");
        });

        [UnityTest]
        public IEnumerator CacheTimeToDestroy为0_关闭即销毁() => UniTask.ToCoroutine(async () =>
        {
            var service = await OpenCachedServiceAsync(0f);
            var open = await service.OpenAsync<CachedWindow, UIEmptyArgs>("cached", default, default, CancellationToken.None);
            await service.CloseAsync(open.WindowHandle);
            Assert.AreEqual(EUIWindowState.Destroyed, open.Window.Runtime.State);
        });

        [Test]
        public void Tick_空账本_稳态不分配不抛异常()
        {
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
            Assert.DoesNotThrow(() =>
            {
                for (var i = 0; i < 100; i++)
                {
                    service.Tick(0f, 0.016f);
                }
            });
        }

        /// <summary>
        /// 构造带 TTL 描述符的服务并初始化。
        /// </summary>
        private static async UniTask<DefaultUIHandler> OpenCachedServiceAsync(float cacheTimeToDestroy)
        {
            UIWindowRegistry.Register(typeof(CachedWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0, cacheTimeToDestroy),
                () => new CachedWindow());
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
            return service;
        }

        /// <summary>
        /// 缓存档探针窗口。
        /// </summary>
        private sealed class CachedWindow : UIWindow
        {
        }
    }
}
