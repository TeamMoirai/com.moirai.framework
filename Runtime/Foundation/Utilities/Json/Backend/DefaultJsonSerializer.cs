using UnityEngine.Scripting.APIUpdating;
using System;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos
{
    /// <summary>
    /// 提供 JSON 序列化和反序列化。
    /// </summary>
    [ProviderDisplay(title: "内置 JSON", description: "框架自带 DefaultJson（IBuffer 字节通路）；深度/空值可在下方配置")]
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos", "Moirai.Atropos", "DefaultJsonHandler")]
    internal sealed class DefaultJsonSerializer : JsonSerializer, IJsonBufferCapability
    {
        [Tooltip("序列化的最大深度（超限成员软截断并警告，不抛错）")]
        [SerializeField] private int m_MaxDepth = 64;

        [Tooltip("删除空值")]
        [SerializeField] private bool m_RemoveNulls = true;

        protected override void OnInit()
        {
            base.OnInit();

            DefaultJson.maxDepth = m_MaxDepth;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override string ToJson(object obj, bool prettyPrint = false)
        {
            return DefaultJson.ToJson(obj, m_RemoveNulls, prettyPrint);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override T ToObject<T>(string json)
        {
            return DefaultJson.FromJson<T>(json);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override object ToObject(Type objectType, string json)
        {
            return DefaultJson.FromJson(json, objectType);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void FromJsonOverwrite(string json, object objectToOverwrite)
        {
            DefaultJson.FromJsonOverwrite(objectToOverwrite, json);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public byte[] ToJsonBytes(object obj)
        {
            return DefaultJson.ToJsonBytes(obj, m_RemoveNulls);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T ToObject<T>(byte[] json)
        {
            return DefaultJson.FromJson<T>(json);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public object ToObject(Type objectType, byte[] json)
        {
            return DefaultJson.FromJson(json, objectType);
        }
    }
}