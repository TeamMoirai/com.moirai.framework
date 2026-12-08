namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 以窗口编号与生命周期代次共同标识一个窗口实例。
    /// </summary>
    public readonly struct UIWindowHandle : System.IEquatable<UIWindowHandle>
    {
        /// <summary>窗口编号。</summary>
        public readonly int Id;

        /// <summary>窗口生命周期代次。</summary>
        public readonly ushort Generation;

        /// <summary>
        /// 构造窗口句柄。
        /// </summary>
        /// <param name="id">窗口编号。</param>
        /// <param name="generation">窗口生命周期代次。</param>
        public UIWindowHandle(int id, ushort generation)
        {
            Id = id;
            Generation = generation;
        }

        /// <summary>获取句柄是否具有正数编号与非零代次。</summary>
        public bool IsValid => Id > 0 && Generation > 0;

        /// <summary>
        /// 比较两个句柄的编号与代次是否相同。
        /// </summary>
        /// <param name="other">待比较的句柄。</param>
        /// <returns>编号与代次均相同时为真。</returns>
        public bool Equals(UIWindowHandle other) => Id == other.Id && Generation == other.Generation;

        /// <summary>
        /// 比较句柄与指定对象是否相等。
        /// </summary>
        /// <param name="obj">待比较的对象。</param>
        /// <returns>对象是具有相同编号与代次的句柄时为真。</returns>
        public override bool Equals(object obj) => obj is UIWindowHandle other && Equals(other);

        /// <summary>
        /// 返回句柄的哈希码。
        /// </summary>
        /// <returns>由窗口编号与代次组合的哈希码。</returns>
        public override int GetHashCode() => System.HashCode.Combine(Id, Generation);
    }
}
