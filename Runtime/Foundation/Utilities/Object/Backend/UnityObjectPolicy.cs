using UnityEngine.Scripting.APIUpdating;
using System;
using UnityEngine;
using UObject = UnityEngine.Object;
using System.Runtime.CompilerServices;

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
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override T InstantiateObject<T>(T original, bool playerOwned = false, bool allowNetworked = true)
        {
            return UObject.Instantiate(original);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override T InstantiateObject<T>(T original, Transform parent, bool playerOwned = false, bool allowNetworked = true)
        {
            return UObject.Instantiate(original, parent);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override T InstantiateObject<T>(T original, Vector3 position, Quaternion rotation, bool playerOwned = false, bool allowNetworked = true)
        {
            return UObject.Instantiate(original, position, rotation);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override T InstantiateObject<T>(T original, Vector3 position, Quaternion rotation, Transform parent, bool playerOwned = false, bool allowNetworked = true)
        {
            return UObject.Instantiate(original, position, rotation, parent);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void DestroyObject(UObject target, bool allowNetworked = true)
        {
            UObject.Destroy(target);
        }
    }
}