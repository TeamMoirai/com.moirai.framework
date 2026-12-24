namespace Moirai.Atropos
{
    /// <summary>
    /// 内核异常分级策略的唯一编译期策略源：开发期记录后上抛，发布期隔离续跑。
    /// </summary>
    /// <remarks>
    /// 全部内核回调隔离点（PlayerLoop、服务轮询、事件派发、任务、内存池、主线程调度器）统一引用本常量。 <br />
    /// <c>const</c> 门控保证发布构建由编译器/JIT 裁掉死分支；公开面只通过 <see cref="EventDispatchPolicy"/> 的只读字段转出，不改外部调用签名。
    /// </remarks>
    internal static class FrameworkExceptionPolicy
    {
        /// <summary>开发期（编辑器 / Development Build）上抛异常，发布构建隔离续跑。</summary>
        internal const bool RethrowInDevelopment =
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            true;
#else
            false;
#endif
    }
}
