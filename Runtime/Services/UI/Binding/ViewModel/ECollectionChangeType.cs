namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 集合结构化变更类别。
    /// </summary>
    public enum ECollectionChangeType : byte
    {
        /// <summary>新增（含插入与批量追加）。</summary>
        Add = 0,

        /// <summary>移除。</summary>
        Remove = 1,

        /// <summary>替换（索引器赋值）。</summary>
        Replace = 2,

        /// <summary>移动。</summary>
        Move = 3,

        /// <summary>清空。</summary>
        Clear = 4,
    }
}
