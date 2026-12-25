#if ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 基于 Unity 旧版输入管理器，需定义 ENABLE_LEGACY_INPUT_MANAGER。
    /// </summary>
    /// <remarks>
    /// 此方案用于桌面游戏。动作名直接映射 Input Manager（Project Settings &gt; Input Manager）中注册的 Axis/Button 名称， <br />
    /// actionGroup 参数仅为外观契约兼容，此实现忽略分组。 <br />
    /// Vector2 动作遵循约定：读取同名 " X"/" Y" 后缀轴（例如 "Move" 读取 "Move X" 与 "Move Y"）。 <br />
    /// 仅支持 <c>Enabled=false</c> 全局硬门控；玩家/UI 上下文压制为 Input System 后端专属能力。
    /// </remarks>
    [Serializable]
    [ProviderDisplay(title: "Input Manager（旧版）", description: "映射 Project Settings 轴/键名；无动作分组，仅全局门控")]
    [MovedFrom(true, "Moirai.Atropos.Input", "Moirai.Atropos", "UnityInputManagerHandler")]
    internal sealed class UnityInputManagerBackend : ServiceBase, IInputService, IInputSessionResettable
    {
        private readonly struct Vector2Axes
        {
            public readonly string X;
            public readonly string Y;

            public Vector2Axes(string x, string y)
            {
                X = x;
                Y = y;
            }
        }

        private readonly InputStateMachine _state = new InputStateMachine();

        private readonly Dictionary<string, Vector2Axes> _vector2Actions = new Dictionary<string, Vector2Axes>(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> _registeredButtons = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> _registeredAxes = new Dictionary<string, bool>(StringComparer.Ordinal);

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
            ClearLookupCaches();
        }

        protected override void OnShutdown()
        {
            if (State >= EServiceState.ShuttingDown)
            {
                InputService.InvalidateHandler(this);
            }

            _state.onResetRequested -= ResetAllInputStates;
            ClearLookupCaches();
        }

        /// <inheritdoc />
        void IInputSessionResettable.ResetSessionState() => _state.ResetSessionState();

        public bool GetButtonDown(string actionName, string actionGroup = "")
        {
            return _state.Enabled && IsRegisteredButton(actionName) && UnityEngine.Input.GetButtonDown(actionName);
        }

        public bool GetButtonUp(string actionName, string actionGroup = "")
        {
            return _state.Enabled && IsRegisteredButton(actionName) && UnityEngine.Input.GetButtonUp(actionName);
        }

        public bool GetBool(string actionName, string actionGroup = "")
        {
            return _state.Enabled && IsRegisteredButton(actionName) && UnityEngine.Input.GetButton(actionName);
        }

        public float GetFloat(string actionName, string actionGroup = "")
        {
            return _state.Enabled && IsRegisteredAxis(actionName) ? UnityEngine.Input.GetAxisRaw(actionName) : 0f;
        }

        public Vector2 GetVector2(string actionName, string actionGroup = "")
        {
            if (!_state.Enabled || actionName == null) return Vector2.zero;

            if (!_vector2Actions.TryGetValue(actionName, out Vector2Axes axes))
            {
                axes = new Vector2Axes(string.Concat(actionName, " X"), string.Concat(actionName, " Y"));
                _vector2Actions.Add(actionName, axes);
            }

            float x = IsRegisteredAxis(axes.X) ? UnityEngine.Input.GetAxisRaw(axes.X) : 0f;
            float y = IsRegisteredAxis(axes.Y) ? UnityEngine.Input.GetAxisRaw(axes.Y) : 0f;
            return new Vector2(x, y);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetMouseButtonPressed(EMouseButton button) =>
            UnityEngine.Input.GetMouseButton(GetMouseButtonIndex(button));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetMouseButtonDown(EMouseButton button) =>
            UnityEngine.Input.GetMouseButtonDown(GetMouseButtonIndex(button));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetMouseButtonUp(EMouseButton button) =>
            UnityEngine.Input.GetMouseButtonUp(GetMouseButtonIndex(button));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector2 GetMousePosition()
        {
            return UnityEngine.Input.mousePosition;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector2 GetScrollDelta()
        {
            return UnityEngine.Input.mouseScrollDelta;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ResetAllInputStates()
        {
            UnityEngine.Input.ResetInputAxes();
        }

        private static int GetMouseButtonIndex(EMouseButton button)
        {
            switch (button)
            {
                case EMouseButton.Right:
                    return 1;
                case EMouseButton.Middle:
                    return 2;
                default:
                    return 0;
            }
        }

        private void ClearLookupCaches()
        {
            _vector2Actions.Clear();
            _registeredButtons.Clear();
            _registeredAxes.Clear();
        }

        private bool IsRegisteredButton(string actionName)
        {
            if (actionName == null) return false;

            if (!_registeredButtons.TryGetValue(actionName, out bool registered))
            {
                try
                {
                    _ = UnityEngine.Input.GetButtonDown(actionName);
                    registered = true;
                }
                catch (ArgumentException)
                {
                    registered = false;
                    LogUtility.Warning(StringUtility.Format(
                        "[{0}] action not found! Please make sure this action is included in your input settings (button).", actionName));
                }

                _registeredButtons.Add(actionName, registered);
            }

            return registered;
        }

        private bool IsRegisteredAxis(string actionName)
        {
            if (actionName == null) return false;

            if (!_registeredAxes.TryGetValue(actionName, out bool registered))
            {
                try
                {
                    _ = UnityEngine.Input.GetAxisRaw(actionName);
                    registered = true;
                }
                catch (ArgumentException)
                {
                    registered = false;
                    LogUtility.Warning(StringUtility.Format(
                        "[{0}] action not found! Please make sure this action is included in your input settings (axis).", actionName));
                }

                _registeredAxes.Add(actionName, registered);
            }

            return registered;
        }
    }
}
#endif
