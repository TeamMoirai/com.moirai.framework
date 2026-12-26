using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入后端共享基座：统一持有输入门控，承载门控接线、应用焦点联动、会话复位、计数锁与关停时的门面槽位失效。
    /// </summary>
    /// <remarks>
    /// 三个内置后端（旧版 Input Manager / Input System / 移动端虚拟输入）的 <see cref="Enabled"/>、<see cref="LockPlayerController"/>、 <br />
    /// <see cref="PreventInteractionUI"/>、<see cref="SetUIModal"/> 与应用焦点的组合语义在此收敛；动作读取、上下文压制与各自缓存由派生后端自持。 <br />
    /// 外部派生后端只依赖公开契约面：状态属性读写有效门控、<see cref="IsAcceptingInput"/> 判硬门控、覆写装配与释放回调； <br />
    /// 门控内部件（<see cref="InputGate"/>、计数锁）保持程序集内可见。 <br />
    /// 后端由设置资产以 <c>[SerializeReference]</c> 还原，构造器与字段初始化器不保证执行，运行期对象一律延迟创建。 <br />
    /// 仅主线程。
    /// </remarks>
    public abstract class InputBackend : ServiceBase, IInputService, IInputLockCapability
    {
        #region 字段 [FIELDS]

        [NonSerialized] private InputGate _gate;

        #endregion 字段 [FIELDS]

        #region 属性 [PROPERTIES]

        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        /// <summary>后端持有的输入门控（延迟创建，装配前写入预设状态同样可用；仅程序集内派生后端可见）。</summary>
        internal InputGate Gate => _gate ??= new InputGate();

        /// <summary>当前是否接受输入（已启用且拥有应用焦点）——动作类查询的硬门控判据，三个后端共用。</summary>
        protected bool IsAcceptingInput => Gate.IsAcceptingInput;

        /// <inheritdoc />
        public bool Enabled
        {
            get => Gate.Enabled;
            set => Gate.Enabled = value;
        }

        /// <inheritdoc />
        public bool LockPlayerController
        {
            get => Gate.LockPlayerController;
            set => Gate.LockPlayerController = value;
        }

        /// <inheritdoc />
        public bool PreventInteractionUI
        {
            get => Gate.PreventInteractionUI;
            set => Gate.PreventInteractionUI = value;
        }

        #endregion 属性 [PROPERTIES]

        #region 生命周期 [LIFECYCLE]

        /// <summary>
        /// 装配：接线门控复位订阅与应用焦点联动（先摘后挂保证幂等：上次初始化若在半途抛异常，重复装配也不会累积订阅），再交给派生后端。
        /// </summary>
        protected sealed override void OnInit()
        {
            var gate = Gate;
            gate.onResetRequested -= ResetAllInputStates;
            gate.onResetRequested += ResetAllInputStates;
            GameApp.onApplicationFocus -= HandleApplicationFocus;
            GameApp.onApplicationFocus += HandleApplicationFocus;
            OnInitBackend();
        }

        /// <summary>
        /// 释放：摘除对焦联动与复位订阅后交给派生后端。
        /// </summary>
        /// <remarks>槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽。</remarks>
        protected sealed override void OnShutdown()
        {
            if (State >= EServiceState.ShuttingDown)
            {
                InputService.InvalidateHandler(this);
            }

            GameApp.onApplicationFocus -= HandleApplicationFocus;
            var gate = _gate;
            if (gate != null) gate.onResetRequested -= ResetAllInputStates;
            OnShutdownBackend();
        }

        /// <summary>派生后端的装配回调：门控与对焦接线已完成。</summary>
        protected virtual void OnInitBackend()
        {
        }

        /// <summary>派生后端的释放回调：对焦联动与复位订阅已摘除。</summary>
        protected virtual void OnShutdownBackend()
        {
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void HandleApplicationFocus(bool hasFocus) => Gate.SetFocus(hasFocus);

        #endregion 生命周期 [LIFECYCLE]

        #region 状态面 [STATE]

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetUIModal(bool hasModal)
        {
            Gate.SetUIModal(hasModal);
        }

        /// <summary>
        /// 归位门控的启用、焦点与压制状态并清空计数锁（幂等；不触发输入设备重置）。
        /// </summary>
        /// <remarks>由 <see cref="InputSessionReset"/> 在每次进入 Play 时对设置缓存的后端实例调用。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void ResetSessionState() => Gate.ResetSessionState();

        #endregion 状态面 [STATE]

        #region 计数锁 [COUNTED LOCKS]

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        IDisposable IInputLockCapability.AcquirePlayerLock() => InputLockScope.Acquire(Gate, EInputLockKind.Player);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        IDisposable IInputLockCapability.AcquireUILock() => InputLockScope.Acquire(Gate, EInputLockKind.UI);

        #endregion 计数锁 [COUNTED LOCKS]

        #region 抽象读取面 [ABSTRACT QUERIES]

        /// <inheritdoc />
        public abstract bool GetButtonDown(string actionName, string actionGroup = "");

        /// <inheritdoc />
        public abstract bool GetButtonUp(string actionName, string actionGroup = "");

        /// <inheritdoc />
        public abstract bool GetBool(string actionName, string actionGroup = "");

        /// <inheritdoc />
        public abstract float GetFloat(string actionName, string actionGroup = "");

        /// <inheritdoc />
        public abstract Vector2 GetVector2(string actionName, string actionGroup = "");

        /// <inheritdoc />
        public abstract bool GetMouseButtonDown(EMouseButton button);

        /// <inheritdoc />
        public abstract bool GetMouseButtonUp(EMouseButton button);

        /// <inheritdoc />
        public abstract bool GetMouseButtonPressed(EMouseButton button);

        /// <inheritdoc />
        public abstract Vector2 GetMousePosition();

        /// <inheritdoc />
        public abstract Vector2 GetScrollDelta();

        /// <inheritdoc />
        public abstract void ResetAllInputStates();

        #endregion 抽象读取面 [ABSTRACT QUERIES]
    }
}
