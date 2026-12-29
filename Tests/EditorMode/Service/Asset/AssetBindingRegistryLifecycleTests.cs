using System.Collections.Generic;
using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEngine;

namespace Service.Asset
{
    /// <summary>
    /// AssetBindingRegistry 的关停/重置分界与销毁态兜底回收的契约守卫。
    /// </summary>
    /// <remarks>
    /// 全部只走槽位层：用未初始化的裸 <see cref="YooAssetBackend"/> 构造绑定服务，
    /// 不触达 YooAssets 静态初始化，也不落任何租约，保证编辑模式下的确定性。
    /// </remarks>
    public sealed class AssetBindingRegistryLifecycleTests
    {
        private AssetBindingRegistry _bindings;
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            _bindings = new AssetBindingRegistry(new YooAssetBackend());
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                GameObject gameObject = _spawned[i];
                if (gameObject != null)
                {
                    Object.DestroyImmediate(gameObject);
                }
            }

            _spawned.Clear();
            _bindings = null;
        }

        [Test]
        public void Shutdown_DrainsOwnersAndKeepsServiceClosed()
        {
            AssetOwner owner = AddOwner("owner");
            Assert.AreEqual(EAssetBindStatus.Success, _bindings.RegisterOwner(owner));
            Assert.AreEqual(1, ActiveOwnerCount());

            _bindings.Shutdown();

            Assert.AreEqual(0, ActiveOwnerCount());

            // 关停是终态：槽位页已整体释放，此后不得再放行注册
            AssetOwner late = AddOwner("late");
            Assert.AreEqual(EAssetBindStatus.ServiceShutdown, _bindings.RegisterOwner(late));
            Assert.AreEqual(EAssetBindStatus.ServiceShutdown, _bindings.ReleaseOwner(late.OwnerId, late.Generation));
        }

        [Test]
        public void ProcessDestroyedObjects_ReclaimsOwnerSlotWhoseComponentIsGone()
        {
            AssetOwner owner = AddOwner("owner");
            Assert.AreEqual(EAssetBindStatus.Success, _bindings.RegisterOwner(owner));

            // 组件销毁后 OnDestroy 经静态门面取绑定服务，取不到就是把账落在原处：槽位仍占着
            Object.DestroyImmediate(owner);
            Assert.AreEqual(1, ActiveOwnerCount());

            _bindings.ProcessDestroyedObjects(64);

            Assert.AreEqual(0, ActiveOwnerCount());
        }

        private AssetOwner AddOwner(string name)
        {
            GameObject gameObject = new GameObject(name);
            _spawned.Add(gameObject);
            return gameObject.AddComponent<AssetOwner>();
        }

        private int ActiveOwnerCount()
        {
            AssetOwnerInfo[] infos = new AssetOwnerInfo[32];
            int total = _bindings.GetOwnerInfos(infos, 0, infos.Length);

            int active = 0;
            for (int i = 0; i < total && i < infos.Length; i++)
            {
                if (infos[i].Active)
                {
                    active++;
                }
            }

            return active;
        }
    }
}
