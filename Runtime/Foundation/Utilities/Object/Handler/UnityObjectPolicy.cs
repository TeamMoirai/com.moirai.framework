using UnityEngine.Scripting.APIUpdating;
using System;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos
{
    /// <summary>
    /// 单机默认的对象管理器。
    /// </summary>
    // ReSharper disable once ClassNeverInstantiated.Global
    [ProviderDisplay(title: "Unity 原生", description: "默认：单机项目直用 Object.Instantiate/Destroy")]
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos", "Moirai.Atropos", "UnityObjectHandler")]
    internal sealed class UnityObjectPolicy : ObjectPolicy
    {
        public override T InstantiateObject<T>(T original, bool playerOwned = false, bool allowNetworked = true)
        {
            return UObject.Instantiate(original);
        }

        public override T InstantiateObject<T>(T original, Transform parent, bool playerOwned = false, bool allowNetworked = true)
        {
            return UObject.Instantiate(original, parent);
        }

        public override T InstantiateObject<T>(T original, Vector3 position, Quaternion rotation, bool playerOwned = false, bool allowNetworked = true)
        {
            return UObject.Instantiate(original, position, rotation);
        }

        public override T InstantiateObject<T>(T original, Vector3 position, Quaternion rotation, Transform parent, bool playerOwned = false, bool allowNetworked = true)
        {
            return UObject.Instantiate(original, position, rotation, parent);
        }

        public override void DestroyObject(UObject target, bool allowNetworked = true)
        {
            UObject.Destroy(target);
        }
    }
}