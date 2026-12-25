#if ENABLE_INPUT_SYSTEM
namespace Moirai.Atropos.Input.Prompts
{
    /// <summary>
    /// 封装动作绑定到控件路径的映射项。
    /// </summary>
    public class ActionBindingMapEntry
    {
        /// <summary>生效的控件绑定路径。</summary>
        public string BindingPath;

        /// <summary>是否为复合绑定的聚合条目。</summary>
        public bool IsComposite;

        /// <summary>是否属于某个复合绑定的部件。</summary>
        public bool IsPartOfComposite;

        /// <summary>复合聚合时的部件路径组合或非聚合时的部件名。</summary>
        public string CompositeName;

        // 建索引时预计算的用法名（如 "Submit"），避免查询期重复 Substring 分配（internal 不进入公共契约）
        internal string Usage;
    }
}
#endif
