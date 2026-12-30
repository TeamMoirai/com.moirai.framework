using System;
using System.Diagnostics;

namespace Moirai.Atropos
{
    /// <summary>
    /// 标注实现服务契约、但不作为 <see cref="ProviderDropdownAttribute"/> 可选后端的内部实现类。
    /// </summary>
    /// <remarks>
    /// <c>ProviderCatalogIndex.CompiledCandidates</c> 在候选筛选层统一排除带本特性的类型，
    /// 因此下拉类型菜单与归行判据同时不展示它；用于哨兵、编辑态直读兜底等不经 settings 选型的辅助实现。<br />
    /// <c>[Conditional]</c> 使构建期不残留标注应用，运行期零足迹。
    /// </remarks>
    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ProviderExcludeAttribute : Attribute
    {
    }
}
