using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Moirai.Atropos.ObjectPool
{
    /// <summary>
    /// <see cref="IObjectPoolService"/> 的姿态与池化租约便捷扩展。
    /// </summary>
    public static class ObjectPoolServiceExtensions
    {
        /// <summary>同步获取游戏对象并设置姿态。</summary>
        public static GameObject Spawn(this IObjectPoolService pool, ObjectPoolSource source, Vector3 position,
            Quaternion rotation, Transform parent = null, bool useLocalPosition = false)
        {
            GameObject instance = pool.Spawn(source, parent);
            if (instance == null) return null;
            ApplyPose(instance.transform, position, rotation, useLocalPosition);
            return instance;
        }

        /// <summary>同步获取池化租约；Dispose 时自动回收。</summary>
        public static PooledGameObject SpawnPooled(this IObjectPoolService pool, ObjectPoolSource source, Transform parent = null)
            => PooledGameObject.Wrap(pool.Spawn(source, parent));

        /// <summary>同步获取池化租约并设置姿态。</summary>
        public static PooledGameObject SpawnPooled(this IObjectPoolService pool, ObjectPoolSource source, Vector3 position,
            Quaternion rotation, Transform parent = null, bool useLocalPosition = false)
            => PooledGameObject.Wrap(pool.Spawn(source, position, rotation, parent, useLocalPosition));

        /// <summary>异步获取池化租约。</summary>
        public static async UniTask<PooledGameObject> SpawnPooledAsync(this IObjectPoolService pool, ObjectPoolSource source,
            Transform parent = null, CancellationToken cancellationToken = default)
            => PooledGameObject.Wrap(await pool.SpawnAsync(source, parent, cancellationToken));

        /// <summary>同步获取组件池化租约。</summary>
        public static Pooled<TComponent> SpawnPooled<TComponent>(this IObjectPoolService pool, ObjectPoolSource source,
            Transform parent = null) where TComponent : Component
            => Pooled<TComponent>.Wrap(pool.Spawn(source, parent));

        /// <summary>同步获取组件池化租约并设置姿态。</summary>
        public static Pooled<TComponent> SpawnPooled<TComponent>(this IObjectPoolService pool, ObjectPoolSource source,
            Vector3 position, Quaternion rotation, Transform parent = null, bool useLocalPosition = false) where TComponent : Component
            => Pooled<TComponent>.Wrap(pool.Spawn(source, position, rotation, parent, useLocalPosition));

        /// <summary>异步获取组件池化租约。</summary>
        public static async UniTask<Pooled<TComponent>> SpawnPooledAsync<TComponent>(this IObjectPoolService pool,
            ObjectPoolSource source, Transform parent = null, CancellationToken cancellationToken = default) where TComponent : Component
            => Pooled<TComponent>.Wrap(await pool.SpawnAsync(source, parent, cancellationToken));

        private static void ApplyPose(Transform transform, Vector3 position, Quaternion rotation, bool useLocalPosition)
        {
            if (useLocalPosition)
            {
                transform.localPosition = position;
                transform.localRotation = rotation;
            }
            else
            {
                transform.position = position;
                transform.rotation = rotation;
            }
        }
    }
}
