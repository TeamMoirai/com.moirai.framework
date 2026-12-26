namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入计数锁的上下文。
    /// </summary>
    internal enum EInputLockKind : byte
    {
        /// <summary>玩家输入。</summary>
        Player,

        /// <summary>UI 交互。</summary>
        UI,
    }
}
