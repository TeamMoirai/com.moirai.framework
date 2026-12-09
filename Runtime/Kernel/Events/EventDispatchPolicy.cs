namespace Moirai.Atropos
{
    /// <summary>
    /// 事件派发链的异常分级策略：开发期记录后上抛，发布期隔离续跑。
    /// </summary>
    /// <remarks>
    /// 运行时开关（非 <c>const</c>）：派发点的 <c>if</c> 与测试断言读取同一个值，不把判据复制成两份编译指令；
    /// 代价只是异常分支上的一次静态字段读，不落在正常派发路径。
    /// </remarks>
    public static class EventDispatchPolicy
    {
        /// <summary>开发期（编辑器/开发构建）派发异常上抛（调试器断在抛点）；发布构建隔离续跑。</summary>
        public static readonly bool RethrowDispatchExceptions =
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            true;
#else
            false;
#endif
    }

    /// <summary>
    /// 发布派发模式：立即（当前调用栈同步派发）或排队（主线程队列，下一次泵送派发）。
    /// </summary>
    public enum EDispatchMode
    {
        /// <summary>立即派发：当前调用栈同步完成全部回调（默认）。</summary>
        Immediate = 0,
        /// <summary>排队派发：事件进入主线程队列，下一次主线程泵送时派发。</summary>
        Queued = 1,
    }
}
