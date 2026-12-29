using System.Threading;
using UnityEngine;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// <see cref="ISaveService"/> 的便捷读写与槽位元数据扩展（委托 <see cref="SaveService"/> 能力编排）。
    /// </summary>
    public static class SaveServiceExtensions
    {
        /// <summary>同步保存单个存档对象。</summary>
        public static void Save<T>(this ISaveService save, T saveObject, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
            => SaveService.Save(saveObject, fileName, folderName);

        /// <summary>异步保存单个存档对象。</summary>
        public static UniTask SaveAsync<T>(this ISaveService save, T saveObject, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.SaveAsync(saveObject, fileName, folderName, cancellationToken);

        /// <summary>同步加载单个存档对象。</summary>
        public static T Load<T>(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
            => SaveService.Load<T>(fileName, folderName);

        /// <summary>异步加载单个存档对象。</summary>
        public static UniTask<T> LoadAsync<T>(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.LoadAsync<T>(fileName, folderName, cancellationToken);

        /// <summary>同步尝试加载单个存档对象。</summary>
        public static SaveResult<T> TryLoad<T>(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
            => SaveService.TryLoad<T>(fileName, folderName);

        /// <summary>异步尝试加载单个存档对象。</summary>
        public static UniTask<SaveResult<T>> TryLoadAsync<T>(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.TryLoadAsync<T>(fileName, folderName, cancellationToken);

        /// <summary>同步写入数据块。</summary>
        public static void SaveBlock<T>(this ISaveService save, T data, string fileName, string key, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
            => SaveService.SaveBlock(data, fileName, key, folderName);

        /// <summary>异步保存组件集合。</summary>
        public static UniTask SaveComponentsAsync(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.SaveComponentsAsync(fileName, folderName, cancellationToken);

        /// <summary>异步加载组件集合。</summary>
        public static UniTask LoadComponentsAsync(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.LoadComponentsAsync(fileName, folderName, cancellationToken);

        /// <summary>同步写入槽位元数据。</summary>
        public static void SaveMetadata(this ISaveService save, SaveMetadata metadata, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
            => SaveService.SaveMetadata(metadata, fileName, folderName);

        /// <summary>异步写入槽位元数据。</summary>
        public static UniTask SaveMetadataAsync(this ISaveService save, SaveMetadata metadata, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.SaveMetadataAsync(metadata, fileName, folderName, cancellationToken);

        /// <summary>同步读取槽位元数据。</summary>
        public static SaveResult<SaveMetadata> TryLoadMetadata(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
            => SaveService.TryLoadMetadata(fileName, folderName);

        /// <summary>异步读取槽位元数据。</summary>
        public static UniTask<SaveResult<SaveMetadata>> TryLoadMetadataAsync(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.TryLoadMetadataAsync(fileName, folderName, cancellationToken);

        /// <summary>在场景中实例化持久化实体模板。</summary>
        public static GameObject InstantiatePersistent(this ISaveService save, string prefabKey, Vector3 position, Quaternion rotation, Transform parent = null)
            => SaveService.InstantiatePersistent(prefabKey, position, rotation, parent);

        /// <summary>异步实例化持久化实体模板。</summary>
        public static UniTask<GameObject> InstantiatePersistentAsync(this ISaveService save, string prefabKey, Vector3 position, Quaternion rotation, Transform parent = null, CancellationToken cancellationToken = default)
            => SaveService.InstantiatePersistentAsync(prefabKey, position, rotation, parent, cancellationToken);

        /// <summary>销毁持久化实体。</summary>
        public static void DestroyPersistent(this ISaveService save, GameObject target) => SaveService.DestroyPersistent(target);

        /// <summary>异步保存场景持久化实体。</summary>
        public static UniTask SaveEntitiesAsync(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.SaveEntitiesAsync(fileName, folderName, cancellationToken);

        /// <summary>异步恢复场景持久化实体。</summary>
        public static UniTask RestoreEntitiesAsync(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.RestoreEntitiesAsync(fileName, folderName, cancellationToken);

        /// <summary>异步截取存档截图。</summary>
        public static UniTask<SaveError> CaptureScreenshotAsync(this ISaveService save, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
            => SaveService.CaptureScreenshotAsync(fileName, folderName, cancellationToken);
    }
}
