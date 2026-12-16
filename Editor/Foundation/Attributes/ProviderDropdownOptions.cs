using System;
using System.Collections.Generic;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 每字段的下拉选项视图：集中 <c>(None)</c> 的显示决策与索引换算，供串行化属性路径与值条目路径共用同一套「本地选项」（索引从 0 连续递增）。
    /// </summary>
    internal readonly struct ProviderDropdownOptions
    {
        /// <summary>底层共享类型菜单缓存（其索引约定：0 = None，1..n = 候选类型）。</summary>
        internal readonly ProviderDropdownTypeCache Cache;

        /// <summary>本字段是否包含 "(None)" 项（ShowNone 为 true，或候选类型为空时强制为 true）。</summary>
        internal readonly bool IncludeNone;

        /// <summary>显示数组（本地索引）。IncludeNone 时与 <see cref="ProviderDropdownTypeCache.Names"/> 同序。</summary>
        internal readonly GUIContent[] NameOptions;

        /// <summary>本地索引 → 缓存索引映射；仅在按 <c>allowedCacheIndices</c> 过滤后使用，未过滤时为 null。</summary>
        private readonly int[] _cacheIndexMap;

        /// <summary>
        /// 构造选项视图；<paramref name="allowedCacheIndices"/> 非空时只展示列出的缓存索引（1..n），
        /// 本地索引按过滤后的顺序重新编号。
        /// </summary>
        internal ProviderDropdownOptions(ProviderDropdownTypeCache cache, bool showNone,
            int[] allowedCacheIndices = null)
        {
            Cache = cache;

            if (allowedCacheIndices == null)
            {
                IncludeNone = showNone || cache.Types.Length == 0;
                _cacheIndexMap = null;

                if (IncludeNone)
                {
                    NameOptions = cache.Names;          // [0]=(None)，[i+1]=类型名
                }
                else
                {
                    NameOptions = new GUIContent[cache.Types.Length];
                    for (int i = 0; i < cache.Types.Length; i++)
                    {
                        // 缓存 Names 的 [i+1] 对应第 i 个候选类型
                        NameOptions[i] = cache.Names[i + 1];
                    }
                }

                return;
            }

            int availableCount = allowedCacheIndices.Length;
            IncludeNone = showNone || availableCount == 0;
            int offset = IncludeNone ? 1 : 0;
            NameOptions = new GUIContent[availableCount + offset];
            _cacheIndexMap = new int[availableCount + offset];

            if (IncludeNone)
            {
                NameOptions[0] = cache.Names[0];
                _cacheIndexMap[0] = 0;
            }

            for (int i = 0; i < availableCount; i++)
            {
                int cacheIndex = allowedCacheIndices[i];
                NameOptions[i + offset] = cache.Names[cacheIndex];
                _cacheIndexMap[i + offset] = cacheIndex;
            }
        }

        /// <summary>本地选项数量（恒 ≥ 1：候选为空时仍强制包含 (None)）。</summary>
        internal readonly int Count => NameOptions.Length;

        /// <summary>
        /// 缓存索引（0=None，1..n=类型）→ 本地索引。
        /// </summary>
        internal readonly int CacheToLocal(int cacheIndex)
        {
            if (_cacheIndexMap != null)
            {
                for (int i = 0; i < _cacheIndexMap.Length; i++)
                {
                    if (_cacheIndexMap[i] == cacheIndex) return i;
                }

                return 0;
            }

            if (IncludeNone) return cacheIndex;
            return cacheIndex <= 0 ? 0 : Mathf.Min(cacheIndex - 1, Count - 1);
        }

        /// <summary>
        /// 本地索引 → 缓存索引（0=None，1..n=类型）。
        /// </summary>
        internal readonly int LocalToCache(int localIndex)
        {
            if (_cacheIndexMap != null)
            {
                return localIndex >= 0 && localIndex < _cacheIndexMap.Length
                    ? _cacheIndexMap[localIndex] : 0;
            }

            if (IncludeNone) return localIndex;
            return localIndex + 1;
        }

        /// <summary>
        /// 计算集合新增菜单可选的候选类型下标（1 基，对应 <see cref="ProviderDropdownTypeCache.Types"/> 的 0 基下标 + 1）。
        /// <paramref name="allowDuplicates"/> 为假时排除已在清单中的类型。
        /// </summary>
        internal static int[] CollectAddCandidateCacheIndices(Type[] candidateTypes, ICollection<Type> existingTypes,
            bool allowDuplicates)
        {
            if (candidateTypes == null || candidateTypes.Length == 0)
            {
                return Array.Empty<int>();
            }

            if (allowDuplicates || existingTypes == null || existingTypes.Count == 0)
            {
                var all = new int[candidateTypes.Length];
                for (int i = 0; i < all.Length; i++)
                {
                    all[i] = i + 1;
                }

                return all;
            }

            var available = new List<int>(candidateTypes.Length);
            for (int i = 0; i < candidateTypes.Length; i++)
            {
                if (!existingTypes.Contains(candidateTypes[i]))
                {
                    available.Add(i + 1);
                }
            }

            return available.ToArray();
        }
    }
}
