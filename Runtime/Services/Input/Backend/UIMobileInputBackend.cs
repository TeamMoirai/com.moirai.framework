using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 基于场景 UI 元素（InputButton/InputAxes 组件）的虚拟输入处理器，适用于移动端。
    /// </summary>
    /// <remarks>
    /// 虚拟组件经 <see cref="UIMobileInputRegistry"/> 自注册（OnEnable/OnDisable），延迟实例化与销毁均自动同步，本处理器不做场景扫描。 <br />
    /// GetButtonDown/GetButtonUp 读取组件上的帧闩锁边沿，与查询次数无关，同帧点按不丢边。 <br />
    /// 虚拟输入按组件的 ActionName 寻址：优先解析 Group/Name，未命中回退平铺名称；鼠标查询恒返回默认值。 <br />
    /// <c>Enabled=false</c> 为全局硬门控；玩家/UI 上下文压制为 Input System 后端专属能力。
    /// </remarks>
    [Serializable]
    [ProviderDisplay(title: "UI 虚拟输入", description: "场景 InputButton/InputAxes 组件自注册，适合移动端虚拟按键")]
    [MovedFrom(true, "Moirai.Atropos.Input", "Moirai.Atropos", "UIMobileInputHandler")]
    internal sealed class UIMobileInputBackend : ServiceBase, IInputService, IInputSessionResettable
    {
        private readonly InputStateMachine _state = new InputStateMachine();

        // 正缓存仅在组件引用失效时重解析；注册表版本变化只清负缓存，允许延迟注册恢复查询
        private readonly Dictionary<InputActionKey, InputButton> _resolvedButtons = new Dictionary<InputActionKey, InputButton>();
        private readonly Dictionary<InputActionKey, InputAxes> _resolvedAxes = new Dictionary<InputActionKey, InputAxes>();
        private readonly HashSet<InputActionKey> _unresolvedButtons = new HashSet<InputActionKey>();
        private readonly HashSet<InputActionKey> _unresolvedAxes = new HashSet<InputActionKey>();
        private int _cacheRegistryVersion = -1;

        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        public bool Enabled
        {
            get => _state.Enabled;
            set => _state.Enabled = value;
        }

        public bool LockPlayerController
        {
            get => _state.LockPlayerController;
            set => _state.LockPlayerController = value;
        }

        public bool PreventInteractionUI
        {
            get => _state.PreventInteractionUI;
            set => _state.PreventInteractionUI = value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetUIModal(bool hasModal)
        {
            _state.SetUIModal(hasModal);
        }

        protected override void OnInit()
        {
            _state.onResetRequested -= ResetAllInputStates;
            _state.onResetRequested += ResetAllInputStates;
            ClearResolutionCaches();
        }

        protected override void OnShutdown()
        {
            if (State >= EServiceState.ShuttingDown)
            {
                InputService.InvalidateHandler(this);
            }

            _state.onResetRequested -= ResetAllInputStates;
            ClearResolutionCaches();
        }

        /// <inheritdoc />
        void IInputSessionResettable.ResetSessionState() => _state.ResetSessionState();

        public bool GetButtonDown(string actionName, string actionGroup = "")
        {
            return _state.Enabled && TryResolveButton(actionName, actionGroup, out InputButton button) && button.WasPressedThisFrame;
        }

        public bool GetButtonUp(string actionName, string actionGroup = "")
        {
            return _state.Enabled && TryResolveButton(actionName, actionGroup, out InputButton button) && button.WasReleasedThisFrame;
        }

        public bool GetBool(string actionName, string actionGroup = "")
        {
            return _state.Enabled && TryResolveButton(actionName, actionGroup, out InputButton inputButton) && inputButton.BoolValue;
        }

        // IUIFloatAction 尚无对应虚拟组件，按降级契约返回默认值
        public float GetFloat(string actionName, string actionGroup = "")
        {
            return 0f;
        }

        public Vector2 GetVector2(string actionName, string actionGroup = "")
        {
            return _state.Enabled && TryResolveAxes(actionName, actionGroup, out InputAxes axes)
                ? axes.Vector2Value
                : Vector2.zero;
        }

        public bool GetMouseButtonDown(EMouseButton button)
        {
            return false;
        }

        public bool GetMouseButtonUp(EMouseButton button)
        {
            return false;
        }

        public bool GetMouseButtonPressed(EMouseButton button)
        {
            return false;
        }

        public Vector2 GetMousePosition()
        {
            return Vector2.zero;
        }

        public Vector2 GetScrollDelta()
        {
            return Vector2.zero;
        }

        public void ResetAllInputStates()
        {
            UIMobileInputRegistry.ResetAllStates();
        }

        private bool TryResolveButton(string actionName, string actionGroup, out InputButton button)
        {
            SyncRegistryVersion();
            var key = new InputActionKey(actionGroup, actionName);
            if (_resolvedButtons.TryGetValue(key, out button))
            {
                if (button != null) return true;
                _resolvedButtons.Remove(key);
            }

            if (_unresolvedButtons.Contains(key))
            {
                button = null;
                return false;
            }

            if ((key.HasGroup && UIMobileInputRegistry.TryGetButton(key.ToFullName(), out button)) ||
                UIMobileInputRegistry.TryGetButton(actionName, out button))
            {
                _resolvedButtons[key] = button;
                return true;
            }

            _unresolvedButtons.Add(key);
            button = null;
            return false;
        }

        private bool TryResolveAxes(string actionName, string actionGroup, out InputAxes axes)
        {
            SyncRegistryVersion();
            var key = new InputActionKey(actionGroup, actionName);
            if (_resolvedAxes.TryGetValue(key, out axes))
            {
                if (axes != null) return true;
                _resolvedAxes.Remove(key);
            }

            if (_unresolvedAxes.Contains(key))
            {
                axes = null;
                return false;
            }

            if ((key.HasGroup && UIMobileInputRegistry.TryGetAxes(key.ToFullName(), out axes)) ||
                UIMobileInputRegistry.TryGetAxes(actionName, out axes))
            {
                _resolvedAxes[key] = axes;
                return true;
            }

            _unresolvedAxes.Add(key);
            axes = null;
            return false;
        }

        private void SyncRegistryVersion()
        {
            int version = UIMobileInputRegistry.Version;
            if (version == _cacheRegistryVersion) return;
            _unresolvedButtons.Clear();
            _unresolvedAxes.Clear();
            _cacheRegistryVersion = version;
        }

        private void ClearResolutionCaches()
        {
            _resolvedButtons.Clear();
            _resolvedAxes.Clear();
            _unresolvedButtons.Clear();
            _unresolvedAxes.Clear();
        }
    }
}
