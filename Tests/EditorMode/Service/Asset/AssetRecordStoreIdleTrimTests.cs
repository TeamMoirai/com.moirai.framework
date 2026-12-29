using System.Collections.Generic;
using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEngine;

namespace Service.Asset
{
    /// <summary>
    /// 记录内核空闲容量淘汰的特征化契约：受害者按空闲过期刻度从旧到新挑、每趟不超预算、预算用尽时把请求位留回下一帧。
    /// </summary>
    /// <remarks>
    /// 只带一面假 <see cref="IAssetRecordHost"/> 即可直接驱动内核，无需初始化 YooAsset。 <br />
    /// 这几格是基线：选择顺序一旦改变必须在此显形，不得静默换掉一批被淘汰的资源。
    /// </remarks>
    public sealed class AssetRecordStoreIdleTrimTests
    {
        private const string PackageName = "DefaultPackage";

        private Sprite _sprite;
        private Texture2D _texture;
        private StubRecordHost _host;
        private AssetRecordStore _store;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(2, 2);
            _sprite = Sprite.Create(_texture, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f));
            _host = new StubRecordHost();
            _store = new AssetRecordStore(_host, () => PackageName);
        }

        [TearDown]
        public void TearDown()
        {
            if (_sprite != null)
            {
                Object.DestroyImmediate(_sprite);
            }

            if (_texture != null)
            {
                Object.DestroyImmediate(_texture);
            }

            _store = null;
            _host = null;
        }

        /// <summary>
        /// 预算之内先摘最长空闲的那条：过期刻度越早（= 越早该被回收）越先出局。
        /// </summary>
        [Test]
        public void Trim_PicksTheLongestIdleFirst()
        {
            // 6 条记录，空闲过期时长各差 10 秒：loc5 最早到期，因此最长空闲。
            for (int i = 0; i < 6; i++)
            {
                EnterIdleRecord($"loc{i}", 100f - i * 10f);
            }

            Assert.AreEqual(6, SnapshotLocations().Count, "前置不成立：六条记录没能都留在表里");

            _host.IdleCapacity = 2;
            _store.TrimIdleAssetCapacity(2);

            var survivors = SnapshotLocations();
            Assert.AreEqual(4, survivors.Count, "每趟只该摘掉预算内的 2 条");
            CollectionAssert.DoesNotContain(survivors, "loc5");
            CollectionAssert.DoesNotContain(survivors, "loc4");
            CollectionAssert.Contains(survivors, "loc0", "最短空闲的那条不该这一趟出局");
        }

        /// <summary>
        /// 造一条已进入空闲集合的记录，并按 <paramref name="idleExpireSeconds"/> 决定它的空闲过期刻度。
        /// </summary>
        private void EnterIdleRecord(string location, float idleExpireSeconds)
        {
            StubHandle handle = new StubHandle();
            int assetId = _store.GetOrCreateAssetRecord(PackageName, location, typeof(Sprite),
                EAssetKind.Sprite, EAssetHandleKind.AssetHandle, _sprite, handle);
            Assert.GreaterOrEqual(assetId, 0, "记录槽分配失败：{0}", location);

            AssetLeaseHandle lease = _store.AcquireLease(assetId, EAssetLeaseKind.Direct,
                EAssetLeaseOption.None);
            Assert.IsTrue(lease.IsValid, "前置不成立：{0} 取用失败", location);

            // 内核按活读取这个读数，所以每条记录拿到不同的空闲过期刻度。
            _host.IdleExpireTime = idleExpireSeconds;
            _store.Release(lease);
        }

        private List<string> SnapshotLocations()
        {
            AssetInfo[] infos = new AssetInfo[64];
            int count = _store.GetAssetInfos(infos, 0, infos.Length);
            List<string> locations = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                locations.Add(infos[i].Location);
            }

            return locations;
        }

        /// <summary>
        /// 只回答"句柄还活着吗 / 放掉 / 三个配置读数"的假后端接缝。
        /// </summary>
        private sealed class StubRecordHost : IAssetRecordHost
        {
            internal int IdleCapacity = 256;

            internal float IdleExpireTime = 60f;

            internal int RecordCapacity = 64;

            public bool IsHandleValid(object handle) => handle is StubHandle stub && !stub.Released;

            public void DisposeHandle(object handle)
            {
                if (handle is StubHandle stub)
                {
                    stub.Released = true;
                }
            }

            public Sprite GetSubSprite(object handle, string spriteName) => null;

            public int IdleAssetCapacity => IdleCapacity;

            public float IdleAssetExpireTime => IdleExpireTime;

            public int AssetRecordCapacity => RecordCapacity;
        }

        private sealed class StubHandle
        {
            internal bool Released;
        }
    }
}
