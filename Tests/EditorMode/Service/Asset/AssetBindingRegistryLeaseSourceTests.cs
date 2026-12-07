using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEngine;

namespace Service.Asset
{
    /// <summary>
    /// 用假租约接缝驱动绑定服务的契约守卫：绑定层与后端解耦必须是实的，且"归还租约"这一步真的发生。
    /// </summary>
    /// <remarks>
    /// 假后端只需实现 <see cref="IAssetLeaseSource"/> 九个成员即可驱动绑定层，
    /// 不触达 YooAssets 静态初始化。
    /// </remarks>
    public sealed class AssetBindingRegistryLeaseSourceTests
    {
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

            for (int i = 0; i < _assets.Count; i++)
            {
                Object asset = _assets[i];
                if (asset != null)
                {
                    Object.DestroyImmediate(asset);
                }
            }

            _spawned.Clear();
            _assets.Clear();
        }

        private readonly List<GameObject> _spawned = new List<GameObject>();
        private readonly List<Object> _assets = new List<Object>();

        /// <summary>
        /// 目标已销毁时，轮转扫描必须把那条租约真的还回去（不止是把槽位收走）。
        /// </summary>
        [Test]
        public void Sweep_ReleasesTheLease_ExactlyOnce()
        {
            var leaseSource = new StubLeaseSource();
            var bindings = new AssetBindingRegistry(leaseSource);

            GameObject ownerObject = new GameObject("owner");
            _spawned.Add(ownerObject);
            AssetOwner owner = ownerObject.AddComponent<AssetOwner>();

            GameObject targetObject = new GameObject("target");
            _spawned.Add(targetObject);
            SpriteRenderer target = targetObject.AddComponent<SpriteRenderer>();

            Sprite sprite = CreateSprite();
            Assert.AreEqual(EAssetBindStatus.Success, bindings.RegisterSpriteSource(owner, target,
                new AssetLeaseHandle(3, 7), sprite, EAssetBindingSlotType.SpriteRendererSprite));
            Assert.AreEqual(0, leaseSource.ReleaseCalls, "登记本身不该归还任何租约");

            Object.DestroyImmediate(targetObject);
            bindings.ProcessDestroyedObjects(64);

            Assert.AreEqual(1, leaseSource.ReleaseCalls, "销毁态回收必须归还那一条租约");
            Assert.AreEqual(new AssetLeaseHandle(3, 7), leaseSource.Released[0],
                "归还的必须正是登记时那一条句柄");
        }

        /// <summary>
        /// 重绑同一目标：新租约落地后才还旧的，且还的是旧的那一条。
        /// </summary>
        [Test]
        public void Rebind_ReleasesOnlyTheOldLease_AfterTheNewOneLands()
        {
            var leaseSource = new StubLeaseSource();
            var bindings = new AssetBindingRegistry(leaseSource);

            GameObject ownerObject = new GameObject("owner");
            _spawned.Add(ownerObject);
            AssetOwner owner = ownerObject.AddComponent<AssetOwner>();

            GameObject targetObject = new GameObject("target");
            _spawned.Add(targetObject);
            SpriteRenderer target = targetObject.AddComponent<SpriteRenderer>();

            Sprite first = CreateSprite();
            Sprite second = CreateSprite();
            Assert.AreEqual(EAssetBindStatus.Success, bindings.RegisterSpriteSource(owner, target,
                new AssetLeaseHandle(1, 1), first, EAssetBindingSlotType.SpriteRendererSprite));
            Assert.AreEqual(EAssetBindStatus.Success, bindings.RegisterSpriteSource(owner, target,
                new AssetLeaseHandle(2, 1), second, EAssetBindingSlotType.SpriteRendererSprite));

            Assert.AreEqual(1, leaseSource.ReleaseCalls, "重绑只该还掉上一条租约");
            Assert.AreEqual(new AssetLeaseHandle(1, 1), leaseSource.Released[0]);
        }

        private Sprite CreateSprite()
        {
            Texture2D texture = new Texture2D(2, 2);
            _assets.Add(texture);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f));
            _assets.Add(sprite);
            return sprite;
        }
    }
}
