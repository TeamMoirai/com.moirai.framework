namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 绑定诊断计数：记录绑定、集合增量与解绑次数。
    /// </summary>
    public sealed class UIBindingDiagnostics
    {
        /// <summary>获取属性绑定次数。</summary>
        public int PropertyBindCount { get; internal set; }

        /// <summary>获取命令绑定次数。</summary>
        public int CommandBindCount { get; internal set; }

        /// <summary>获取集合绑定次数。</summary>
        public int CollectionBindCount { get; internal set; }

        /// <summary>获取集合增量转发次数。</summary>
        public int CollectionChangeCount { get; internal set; }

        /// <summary>获取解绑次数。</summary>
        public int UnbindCount { get; internal set; }

        /// <summary>
        /// 记录一次集合增量转发。
        /// </summary>
        public void NotifyCollectionChanged()
        {
            CollectionChangeCount++;
        }
    }
}
