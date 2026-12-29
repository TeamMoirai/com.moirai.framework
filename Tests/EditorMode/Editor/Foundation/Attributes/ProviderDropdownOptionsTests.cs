using System;
using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Attributes
{
    /// <summary>
    /// ProviderDropdown 集合新增选项用例：集合去重过滤与过滤后的索引映射。
    /// </summary>
    internal sealed class ProviderDropdownOptionsTests
    {
        /// <summary>
        /// 原名：ProviderDropdownAttribute_allowDuplicates_默认禁止重复
        /// </summary>
        [Test]
        public void ProviderDropdownAttribute_AllowDuplicates_DefaultsToFalse()
        {
            Assert.IsFalse(new ProviderDropdownAttribute().AllowDuplicates);
            Assert.IsTrue(new ProviderDropdownAttribute(allowDuplicates: true).AllowDuplicates);
        }

        /// <summary>
        /// 原方法名：CollectAddCandidateCacheIndices_允许重复_返回全部候选下标 / CollectAddCandidateCacheIndices_禁止重复_排除已在清单中的类型
        /// </summary>
        [Test]
        public void CollectAddCandidateCacheIndices_AllowOrDisallowDuplicates_FiltersAndMapsIndices()
        {
            var candidates = new[] { typeof(int), typeof(string), typeof(float) };

            int[] all = ProviderDropdownOptions.CollectAddCandidateCacheIndices(
                candidates, new HashSet<Type> { typeof(int) }, true);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, all);

            int[] filtered = ProviderDropdownOptions.CollectAddCandidateCacheIndices(
                candidates, new HashSet<Type> { typeof(int), typeof(float) }, false);
            CollectionAssert.AreEqual(new[] { 2 }, filtered);

            int[] none = ProviderDropdownOptions.CollectAddCandidateCacheIndices(
                new[] { typeof(int), typeof(string) }, new HashSet<Type> { typeof(int), typeof(string) }, false);
            Assert.AreEqual(0, none.Length);
        }

        /// <summary>
        /// 原方法名：ProviderOptions_过滤且不显示None_本地下标映射到过滤后的缓存下标
        /// </summary>
        [Test]
        public void ProviderOptions_WithoutNone_MapsLocalIndicesToFilteredCache()
        {
            var cache = ProviderDropdownTypeCache.Get(typeof(Moirai.Atropos.UI.Runtime.UIBackendRegistration));
            Assert.GreaterOrEqual(cache.Types.Length, 2, "需要至少两支 UI 后端注册类型。");

            var options = new ProviderDropdownOptions(cache, false, new[] { 2, 1 });

            Assert.AreEqual(2, options.Count);
            Assert.AreEqual(2, options.LocalToCache(0));
            Assert.AreEqual(1, options.LocalToCache(1));
            Assert.AreEqual(0, options.CacheToLocal(2));
            Assert.AreEqual(1, options.CacheToLocal(1));
            Assert.AreSame(cache.Names[2], options.NameOptions[0]);
            Assert.AreSame(cache.Names[1], options.NameOptions[1]);
        }

        /// <summary>
        /// 原方法名：ProviderOptions_过滤且显示None_None留在本地零位 / ProviderOptions_过滤为空_退化为仅None
        /// </summary>
        [Test]
        public void ProviderOptions_WithNoneAndEmptyFilter_KeepsNoneAtLocalZero()
        {
            var cache = ProviderDropdownTypeCache.Get(typeof(Moirai.Atropos.UI.Runtime.UIBackendRegistration));
            Assert.GreaterOrEqual(cache.Types.Length, 2, "需要至少两支 UI 后端注册类型。");

            var options = new ProviderDropdownOptions(cache, true, new[] { 2 });

            Assert.AreEqual(2, options.Count);
            Assert.AreEqual(0, options.LocalToCache(0));
            Assert.AreEqual(2, options.LocalToCache(1));
            Assert.AreSame(cache.Names[0], options.NameOptions[0]);
            Assert.AreSame(cache.Names[2], options.NameOptions[1]);

            var empty = new ProviderDropdownOptions(cache, false, Array.Empty<int>());
            Assert.AreEqual(1, empty.Count);
            Assert.AreEqual(0, empty.LocalToCache(0));
        }
    }
}
