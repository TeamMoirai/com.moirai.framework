#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Scripting.APIUpdating;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 基于 Unity Input System（Package）的输入处理器，需定义 ENABLE_INPUT_SYSTEM。
    /// </summary>
    /// <remarks>
    /// 压制门控由后端中心化：<c>Enabled=false</c> 时动作类查询一律返回默认值（硬门控）。 <br />
    /// 玩家压制（锁定/模态/禁用）整体禁用玩家上下文 Map（默认 Player）；UI 压制整体禁用 UI 上下文 Map（默认 UI）。 <br />
    /// 模态打开时玩家 Map 断开而 UI Map 保持可用；未列入两类 Map 的动作不受上下文压制。 <br />
    /// 鼠标查询不参与门控。
    /// </remarks>
    [Serializable]
    [ProviderDisplay(title: "Input System（新版）", description: "Input System 包，支持玩家/UI 上下文 Map 压制与模态门控")]
    [MovedFrom(true, "Moirai.Atropos.Input", "Moirai.Atropos", "UnityInputSystemHandler")]
    internal sealed partial class UnityInputSystemBackend : ServiceBase, IInputService, IInputSessionResettable
    {
        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        [Tooltip("留空使用 Edit > Project Settings > Input System Package 中的设置。")]
        [SerializeField] internal InputActionAsset m_InputActions;

        [Header("上下文压制 [Context Suppression]")]
        [Tooltip("玩家上下文动作 Map 名——玩家压制（锁定/模态/禁用）时整体禁用。")]
        [SerializeField] private string[] m_PlayerActionMaps = { "Player" };

        [Tooltip("UI 上下文动作 Map 名——UI 压制（PreventInteractionUI/禁用）时整体禁用。")]
        [SerializeField] private string[] m_UIActionMaps = { "UI" };

        /// <summary>当前生效的输入动作资产（未指定自定义资产时为项目级 InputSystem.actions）。</summary>
        public InputActionAsset InputActions => m_InputActions ?? InputSystem.actions;

        private readonly InputStateMachine _state = new InputStateMachine();

        // 值类型组合键缓存：Action 为 null 表示未找到负缓存；类型不匹配按读取类型各记录一次，之后直接降级不再抛异常
        private sealed class CachedAction
        {
            public InputAction Action;
            public bool FloatMismatch;
            public bool Vector2Mismatch;
        }

        private readonly Dictionary<InputActionKey, CachedAction> _actionCache = new Dictionary<InputActionKey, CachedAction>();
        private readonly HashSet<string> _playerMapNames = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _uiMapNames = new HashSet<string>(StringComparer.Ordinal);

        private InputActionAsset _boundActions;
        private bool _assetEnabledByUs;

        // 进行中的重绑会话（实现在 .Rebind 分部；null = 无监听）
        private RebindSession _activeSession;

        private static readonly Vector2 s_ScalingFactor = new Vector2(0.00833f, 0.00833f); // 1/120 量级归一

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
            // 先摘后挂保证幂等：上次初始化若在半途抛异常，重复装配也不会累积状态机订阅
            _state.onResetRequested -= ResetAllInputStates;
            _state.onResetRequested += ResetAllInputStates;
            _state.onSuppressionChanged -= ApplySuppressionState;
            _state.onSuppressionChanged += ApplySuppressionState;

            RebuildMapNameSets();
            ReleaseAssetIfOwned();
            _boundActions = null;
            _actionCache.Clear();
            var asset = InputActions;
            if (asset == null)
            {
                LogUtility.Error("Please set Input Actions in {0} or 'Project Settings -> Input System Package'", nameof(InputServiceSettings));
                return;
            }

            EnsureAssetEnabled(asset);
            for (int i = 0; i < asset.actionMaps.Count; i++)
            {
                InputActionMap map = asset.actionMaps[i];
                for (int j = 0; j < map.actions.Count; j++)
                {
                    InputAction action = map.actions[j];
                    _actionCache.Add(new InputActionKey(map.name, action.name), new CachedAction { Action = action });
                }
            }
            _boundActions = asset;
            ApplySuppressionState();
            LoadPersistedOverrides();
        }

        protected override void OnShutdown()
        {
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                InputService.InvalidateHandler(this);
            }

            _state.onResetRequested -= ResetAllInputStates;
            _state.onSuppressionChanged -= ApplySuppressionState;
            _actionCache.Clear();

            _activeSession?.Cancel(ERebindOutcome.Cancelled);
            _activeSession = null;

            ReleaseAssetIfOwned();
            _boundActions = null;
        }

        /// <inheritdoc />
        void IInputSessionResettable.ResetSessionState() => _state.ResetSessionState();

        public bool GetButtonDown(string actionName, string actionGroup = "")
        {
            var action = GetInputAction(actionGroup, actionName);
            return action != null && action.WasPressedThisFrame();
        }

        public bool GetButtonUp(string actionName, string actionGroup = "")
        {
            var action = GetInputAction(actionGroup, actionName);
            return action != null && action.WasReleasedThisFrame();
        }

        public bool GetBool(string actionName, string actionGroup = "")
        {
            var action = GetInputAction(actionGroup, actionName);
            return action != null && action.IsPressed();
        }

        public float GetFloat(string actionName, string actionGroup = "")
        {
            var entry = GetCachedAction(actionGroup, actionName);
            if (entry == null || entry.Action == null || entry.FloatMismatch) return 0f;
            return ReadFloatValue(entry, actionGroup, actionName);
        }

        public Vector2 GetVector2(string actionName, string actionGroup = "")
        {
            var entry = GetCachedAction(actionGroup, actionName);
            if (entry == null || entry.Action == null || entry.Vector2Mismatch) return Vector2.zero;
            return ReadVector2Value(entry, actionGroup, actionName);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetMouseButtonDown(EMouseButton button)
        {
            return GetMouseButtonControl(button)?.wasPressedThisFrame ?? false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetMouseButtonUp(EMouseButton button)
        {
            return GetMouseButtonControl(button)?.wasReleasedThisFrame ?? false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetMouseButtonPressed(EMouseButton button)
        {
            return GetMouseButtonControl(button)?.isPressed ?? false;
        }

        public Vector2 GetMousePosition()
        {
            var mouse = Mouse.current;
            return mouse != null ? mouse.position.ReadValue() : Vector2.zero;
        }

        public Vector2 GetScrollDelta()
        {
            var mouse = Mouse.current;
            if (mouse == null) return Vector2.zero;
            return Vector2.Scale(mouse.scroll.ReadValue(), s_ScalingFactor);
        }

        private static ButtonControl GetMouseButtonControl(EMouseButton button)
        {
            var mouse = Mouse.current;
            if (mouse == null) return null;

            switch (button)
            {
                case EMouseButton.Middle:
                    return mouse.middleButton;
                case EMouseButton.Right:
                    return mouse.rightButton;
                default:
                    return mouse.leftButton;
            }
        }

        public void ResetAllInputStates()
        {
            InputSystem.FlushDisconnectedDevices();
            foreach (var device in InputSystem.devices)
            {
                if (device.added) InputSystem.ResetDevice(device);
            }
        }

        // 类型校验仅在动作阶段进行中真正读取控件值，异常路径隔离到独立方法：负缓存命中后热路径无 try/catch、无重复告警
        [MethodImpl(MethodImplOptions.NoInlining)]
        private float ReadFloatValue(CachedAction entry, string actionGroup, string actionName)
        {
            try
            {
                return entry.Action.ReadValue<float>();
            }
            catch (InvalidOperationException)
            {
                entry.FloatMismatch = true;
                LogTypeMismatchWarning(actionGroup, actionName, entry.Action, "float");
                return 0f;
            }
            catch (ArgumentException)
            {
                entry.FloatMismatch = true;
                LogTypeMismatchWarning(actionGroup, actionName, entry.Action, "float");
                return 0f;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private Vector2 ReadVector2Value(CachedAction entry, string actionGroup, string actionName)
        {
            try
            {
                return entry.Action.ReadValue<Vector2>();
            }
            catch (InvalidOperationException)
            {
                entry.Vector2Mismatch = true;
                LogTypeMismatchWarning(actionGroup, actionName, entry.Action, "Vector2");
                return Vector2.zero;
            }
            catch (ArgumentException)
            {
                entry.Vector2Mismatch = true;
                LogTypeMismatchWarning(actionGroup, actionName, entry.Action, "Vector2");
                return Vector2.zero;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private InputAction GetInputAction(string actionGroup, string actionName)
        {
            return GetCachedAction(actionGroup, actionName)?.Action;
        }

        /// <summary>
        /// 解析动作缓存条目，全局硬门控与上下文压制门控在此收敛。
        /// </summary>
        /// <remarks>
        /// 返回 null 表示查询降级（未启用/被压制/资产缺失）；返回条目的 Action 为 null 表示未找到负缓存。 <br />
        /// 查询键首次解析成功且未被压制时启用动作；缓存命中不改变启停状态。
        /// </remarks>
        private CachedAction GetCachedAction(string actionGroup, string actionName)
        {
            if (!_state.Enabled) return null;

            var asset = InputActions;
            if (asset == null) return null;

            if (!ReferenceEquals(asset, _boundActions))
            {
                ReleaseAssetIfOwned();
                _actionCache.Clear();
                _boundActions = asset;
                EnsureAssetEnabled(asset);
                ApplySuppressionState();
            }

            var key = new InputActionKey(actionGroup, actionName);
            if (!_actionCache.TryGetValue(key, out CachedAction entry))
                entry = ResolveAndCacheAction(asset, key);

            if (entry.Action != null && IsActionSuppressed(entry.Action)) return null;
            return entry;
        }

        private CachedAction ResolveAndCacheAction(InputActionAsset asset, in InputActionKey key)
        {
            string fullActionName = key.ToFullName();
            InputAction action = FindActionSafe(asset, fullActionName);

            var entry = new CachedAction { Action = action };
            _actionCache.Add(key, entry);
            if (action != null)
            {
                if (!IsActionSuppressed(action)) action.Enable();
            }
            else
            {
                LogUtility.Warning($"Action '{fullActionName}' not found! Please check Input Action Asset configuration.");
            }
            return entry;
        }

        private static InputAction FindActionSafe(InputActionAsset asset, string fullName)
        {
            if (asset == null || string.IsNullOrEmpty(fullName)) return null;
            // 预先拦截 "/Jump"、"Player/"、"a/b/c" 等畸形路径，避免 FindAction 内部先输出引擎断言日志
            int slashIndex = fullName.IndexOf('/');
            if (slashIndex >= 0 && (slashIndex == 0 || slashIndex == fullName.Length - 1 || fullName.IndexOf('/', slashIndex + 1) >= 0))
                return null;
            try
            {
                return asset.FindAction(fullName);
            }
            catch (ArgumentException)
            {
                // "/Jump"、"Player/" 等格式非法的路径与未找到同口径：由调用方负缓存并告警一次
                return null;
            }
        }

        private void ApplySuppressionState()
        {
            var asset = _boundActions;
            if (asset == null) return;

            bool playerSuppressed = _state.IsPlayerInputSuppressed;
            bool uiSuppressed = _state.IsUIInteractionSuppressed;

            for (int i = 0; i < asset.actionMaps.Count; i++)
            {
                var map = asset.actionMaps[i];
                if (_playerMapNames.Contains(map.name))
                {
                    if (playerSuppressed) map.Disable();
                    else map.Enable();
                }
                else if (_uiMapNames.Contains(map.name))
                {
                    if (uiSuppressed) map.Disable();
                    else map.Enable();
                }
            }

            // 交互重绑监听期目标动作保持禁用：引擎 Map.Enable() 无条件复活单独 Disable 的动作，
            // 压制解除的恢复路径会把监听中的重绑目标漏回 gameplay 查询
            var session = _activeSession;
            if (session != null) session.KeepTargetDisabled();
        }

        private bool IsActionSuppressed(InputAction action)
        {
            var map = action?.actionMap;
            if (map == null) return false;

            if (_playerMapNames.Contains(map.name)) return _state.IsPlayerInputSuppressed;
            if (_uiMapNames.Contains(map.name)) return _state.IsUIInteractionSuppressed;
            return false;
        }

        private void EnsureAssetEnabled(InputActionAsset asset)
        {
            if (asset.enabled) return;
            asset.Enable();
            _assetEnabledByUs = true;
        }

        private void ReleaseAssetIfOwned()
        {
            if (!_assetEnabledByUs) return;
            try
            {
                if (_boundActions != null) _boundActions.Disable();
            }
            finally
            {
                _assetEnabledByUs = false;
            }
        }

        private void RebuildMapNameSets()
        {
            _playerMapNames.Clear();
            _uiMapNames.Clear();

            if (m_PlayerActionMaps != null)
            {
                for (int i = 0; i < m_PlayerActionMaps.Length; i++)
                {
                    if (!string.IsNullOrEmpty(m_PlayerActionMaps[i])) _playerMapNames.Add(m_PlayerActionMaps[i]);
                }
            }

            if (m_UIActionMaps != null)
            {
                for (int i = 0; i < m_UIActionMaps.Length; i++)
                {
                    if (!string.IsNullOrEmpty(m_UIActionMaps[i])) _uiMapNames.Add(m_UIActionMaps[i]);
                }
            }
        }

        private static void LogTypeMismatchWarning(string actionGroup, string actionName, InputAction action, string readType)
        {
            string fullActionName = new InputActionKey(actionGroup, actionName).ToFullName();
            LogUtility.Warning($"Action '{fullActionName}' value type is not compatible with {readType}. " +
                             $"Expected control type: '{action.expectedControlType}'. Returning default value.");
        }
    }
}
#endif
