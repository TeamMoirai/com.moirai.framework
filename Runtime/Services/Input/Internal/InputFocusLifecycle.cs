namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 门面焦点联动状态容器：在 <see cref="FocusInputGuard"/> 去重之上跟踪处理器引用变化，避免换绑后沿用旧实例的焦点记忆。
    /// </summary>
    /// <remarks>仅主线程；实例由门面以 <c>static readonly</c> 持有，跨域重载禁用会话经 <see cref="Reset"/> 归位。</remarks>
    internal sealed class InputFocusLifecycle
    {
        private readonly FocusInputGuard _guard = new FocusInputGuard();
        private IInputService _lastHandler;

        /// <summary>
        /// 对当前焦点事件求值并返回应写入目标处理器的 Enabled 值（无需写入时返回 null）。
        /// </summary>
        /// <param name="hasFocus">本次焦点真值。</param>
        /// <param name="handler">当前生效的输入处理器；为 null 时不产生写入目标。</param>
        /// <returns>应写入的 Enabled 值或 null。</returns>
        public bool? Evaluate(bool hasFocus, IInputService handler)
        {
            if (handler == null)
            {
                _lastHandler = null;
                return null;
            }

            if (!ReferenceEquals(_lastHandler, handler))
            {
                // 换绑后的首次焦点事件以新处理器当前 Enabled 为基线：避免旧处理器的重复失焦记忆屏蔽新实例的首次失焦
                _guard.Reset();
                _lastHandler = handler;
            }

            return _guard.Evaluate(hasFocus, handler.Enabled);
        }

        /// <summary>
        /// 重置焦点记忆与已跟踪处理器引用（会话入场或订阅重挂前调用）。
        /// </summary>
        public void Reset()
        {
            _guard.Reset();
            _lastHandler = null;
        }
    }
}
