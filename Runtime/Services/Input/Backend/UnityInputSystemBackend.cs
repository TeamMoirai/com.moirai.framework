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
    /// 压制门控由后端中心化：<c>Enabled=false</c> 或应用失焦时动作类查询一律返回默认值（硬门控）。 <br />
    /// 玩家压制（锁定/模态/禁用）整体禁用玩家上下文 Map（默认 Player）；UI 压制整体禁用 UI 上下文 Map（默认 UI）。 <br />
    /// 模态打开时玩家 Map 断开而 UI Map 保持可用；未列入两类 Map 的动作不受上下文压制。 <br />
    /// 鼠标查询不参与门控。 <br />
    /// 查询 = 一次字典查找 + 槽内判断：动作所属上下文在解析时记入槽位，查询热路径不做 Map 名查找。 <br />
    /// 运行期替换 <see cref="m_InputActions"/> 后须显式调用 <see cref="ReloadActions"/>，查询不再自动检测资产变化。
    /// </remarks>
    [Serializable]
    [ProviderDisplay(title: "Input System（新版）", description: "Input System 包，支持玩家/UI 上下文 Map 压制与模态门控")]
    [MovedFrom(true, "Moirai.Atropos.Input", "Moirai.Atropos", "UnityInputSystemHandler")]
    internal sealed partial class UnityInputSystemBackend : InputBackend
    {
        #region 字段 [FIELDS]

        [Tooltip("留空使用 Edit > Project Settings > Input System Package 中的设置。")]
        [SerializeField] internal InputActionAsset m_InputActions;

        [Header("上下文压制 [Context Suppression]")]
        [Tooltip("玩家上下文动作 Map 名——玩家压制（锁定/模态/禁用）时整体禁用。")]
        [SerializeField] private string[] m_PlayerActionMaps = { "Player" };

        [Tooltip("UI 上下文动作 Map 名——UI 压制（PreventInteractionUI/禁用）时整体禁用。")]
        [SerializeField] private string[] m_UIActionMaps = { "UI" };

        /// <summary>动作所属的压制上下文，解析查询键时按其 Map 名确定。</summary>
        private enum EActionContext : byte
        {
            /// <summary>不属于玩家 / UI 上下文 Map：不受上下文压制。</summary>
            None = 0,

            /// <summary>玩家上下文 Map：玩家压制时禁用。</summary>
            Player,

            /// <summary>UI 上下文 Map：UI 压制时禁用。</summary>
            UI,
        }

        // 值类型组合键的动作槽：Action 为 null 表示未找到负缓存；类型不匹配按读取类型各记录一次，之后直接降级不再抛异常
        private sealed class ActionSlot
        {
            public InputAction Action;
            public EActionContext Context;
            public bool FloatMismatch;
            public bool Vector2Mismatch;
        }

        private Dictionary<InputActionKey, ActionSlot> _actionCache;
        private HashSet<string> _playerMapNames;
        private HashSet<string> _uiMapNames;

        // 已接管的动作资产；null = 尚未接管（未配置资产）
        private InputActionAsset _boundActions;
        private bool _assetEnabledByUs;

        // 进行中的重绑会话（实现在 .Rebind 分部；null = 无监听）
        private InteractiveRebindSession _activeSession;

        private static readonly Vector2 s_ScalingFactor = new Vector2(0.00833f, 0.00833f); // 1/120 量级归一

        #endregion 字段 [FIELDS]

        #region 属性 [PROPERTIES]

        /// <summary>当前配置的输入动作资产（未指定自定义资产时为项目级 InputSystem.actions）；运行期替换后须经 <see cref="ReloadActions"/> 接管。</summary>
        public InputActionAsset InputActions => m_InputActions ?? InputSystem.actions;

        private Dictionary<InputActionKey, ActionSlot> ActionCache => _actionCache ??= new Dictionary<InputActionKey, ActionSlot>();
        private HashSet<string> PlayerMapNames => _playerMapNames ??= new HashSet<string>(StringComparer.Ordinal);
        private HashSet<string> UIMapNames => _uiMapNames ??= new HashSet<string>(StringComparer.Ordinal);

        #endregion 属性 [PROPERTIES]

        #region 生命周期 [LIFECYCLE]

        protected override void OnInitBackend()
        {
            // 先摘后挂保证幂等：上次初始化若在半途抛异常，重复装配也不会累积压制订阅
            var gate = Gate;
            gate.onSuppressionChanged -= ApplySuppressionState;
            gate.onSuppressionChanged += ApplySuppressionState;

            RebuildMapNameSets();
            BindAsset();
            LoadPersistedOverrides();
        }

        protected override void OnShutdownBackend()
        {
            Gate.onSuppressionChanged -= ApplySuppressionState;
            _actionCache?.Clear();

            _activeSession?.Cancel(ERebindOutcome.Cancelled);
            _activeSession = null;

            ReleaseAssetIfOwned();
            _boundActions = null;
        }

        #endregion 生命周期 [LIFECYCLE]

        #region 读取面 [QUERIES]

        /// <inheritdoc />
        public override bool GetButtonDown(string actionName, string actionGroup = "")
        {
            var action = GetInputAction(actionGroup, actionName);
            return action != null && action.WasPressedThisFrame();
        }

        /// <inheritdoc />
        public override bool GetButtonUp(string actionName, string actionGroup = "")
        {
            var action = GetInputAction(actionGroup, actionName);
            return action != null && action.WasReleasedThisFrame();
        }

        /// <inheritdoc />
        public override bool GetBool(string actionName, string actionGroup = "")
        {
            var action = GetInputAction(actionGroup, actionName);
            return action != null && action.IsPressed();
        }

        /// <inheritdoc />
        public override float GetFloat(string actionName, string actionGroup = "")
        {
            var entry = GetCachedAction(actionGroup, actionName);
            if (entry == null || entry.FloatMismatch) return 0f;
            return ReadFloatValue(entry, actionGroup, actionName);
        }

        /// <inheritdoc />
        public override Vector2 GetVector2(string actionName, string actionGroup = "")
        {
            var entry = GetCachedAction(actionGroup, actionName);
            if (entry == null || entry.Vector2Mismatch) return Vector2.zero;
            return ReadVector2Value(entry, actionGroup, actionName);
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override bool GetMouseButtonDown(EMouseButton button)
        {
            return GetMouseButtonControl(button)?.wasPressedThisFrame ?? false;
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override bool GetMouseButtonUp(EMouseButton button)
        {
            return GetMouseButtonControl(button)?.wasReleasedThisFrame ?? false;
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override bool GetMouseButtonPressed(EMouseButton button)
        {
            return GetMouseButtonControl(button)?.isPressed ?? false;
        }

        /// <inheritdoc />
        public override Vector2 GetMousePosition()
        {
            var mouse = Mouse.current;
            return mouse != null ? mouse.position.ReadValue() : Vector2.zero;
        }

        /// <inheritdoc />
        public override Vector2 GetScrollDelta()
        {
            var mouse = Mouse.current;
            if (mouse == null) return Vector2.zero;
            return Vector2.Scale(mouse.scroll.ReadValue(), s_ScalingFactor);
        }

        /// <inheritdoc />
        public override void ResetAllInputStates()
        {
            InputSystem.FlushDisconnectedDevices();
            foreach (var device in InputSystem.devices)
            {
                if (device.added) InputSystem.ResetDevice(device);
            }
        }

        #endregion 读取面 [QUERIES]

        #region 动作解析 [ACTION RESOLUTION]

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

        // 类型校验仅在动作阶段中真正读取控件值，异常路径隔离到独立方法：负缓存命中后热路径无 try/catch、无重复告警
        [MethodImpl(MethodImplOptions.NoInlining)]
        private float ReadFloatValue(ActionSlot entry, string actionGroup, string actionName)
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
        private Vector2 ReadVector2Value(ActionSlot entry, string actionGroup, string actionName)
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
        /// 解析动作槽位，全局硬门控与上下文压制门控在此收敛。
        /// </summary>
        /// <remarks>
        /// 返回 null 表示查询降级（未启用/失焦/被压制/资产缺失/动作不存在）；槽位的 Action 为 null 表示未找到负缓存。 <br />
        /// 查询键首次解析成功且未被压制时启用动作；缓存命中不改变启停状态。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private ActionSlot GetCachedAction(string actionGroup, string actionName)
        {
            if (!IsAcceptingInput || _boundActions == null) return null;

            var key = new InputActionKey(actionGroup, actionName);
            if (!ActionCache.TryGetValue(key, out ActionSlot slot)) slot = ResolveAndCacheAction(key);

            if (slot.Action == null || IsSuppressed(slot.Context)) return null;
            return slot;
        }

        private ActionSlot ResolveAndCacheAction(InputActionKey key)
        {
            string fullActionName = key.ToFullName();
            InputAction action = FindActionSafe(_boundActions, fullActionName);

            var slot = new ActionSlot { Action = action, Context = GetContext(action) };
            ActionCache.Add(key, slot);
            if (action != null)
            {
                if (!IsSuppressed(slot.Context)) action.Enable();
            }
            else
            {
                LogUtility.Warning($"Action '{fullActionName}' not found! Please check Input Action Asset configuration.");
            }
            return slot;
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

        #endregion 动作解析 [ACTION RESOLUTION]

        #region 上下文压制 [CONTEXT SUPPRESSION]

        private void ApplySuppressionState()
        {
            var asset = _boundActions;
            if (asset == null) return;

            var gate = Gate;
            bool playerSuppressed = gate.IsPlayerInputSuppressed;
            bool uiSuppressed = gate.IsUIInteractionSuppressed;

            for (int i = 0; i < asset.actionMaps.Count; i++)
            {
                var map = asset.actionMaps[i];
                if (PlayerMapNames.Contains(map.name))
                {
                    if (playerSuppressed) map.Disable();
                    else map.Enable();
                }
                else if (UIMapNames.Contains(map.name))
                {
                    if (uiSuppressed) map.Disable();
                    else map.Enable();
                }
            }

            // 交互重绑监听期目标动作保持禁用：引擎 Map.Enable() 无条件复活单独 Disable 的动作，
            // 压制解除的恢复路径会把监听中的重绑目标漏回 gameplay 查询
            _activeSession?.KeepTargetDisabled();
        }

        /// <summary>
        /// 按动作所属上下文判断当前是否被压制（压制翻转、覆写变更、重绑会话结束时按需调用，不在查询热路径）。
        /// </summary>
        internal bool IsActionSuppressed(InputAction action)
        {
            return action != null && IsSuppressed(GetContext(action));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsSuppressed(EActionContext context)
        {
            var gate = Gate;
            switch (context)
            {
                case EActionContext.Player:
                    return gate.IsPlayerInputSuppressed;
                case EActionContext.UI:
                    return gate.IsUIInteractionSuppressed;
                default:
                    return false;
            }
        }

        private EActionContext GetContext(InputAction action)
        {
            var map = action?.actionMap;
            return map != null ? GetContext(map.name) : EActionContext.None;
        }

        private EActionContext GetContext(string mapName)
        {
            if (PlayerMapNames.Contains(mapName)) return EActionContext.Player;
            if (UIMapNames.Contains(mapName)) return EActionContext.UI;
            return EActionContext.None;
        }

        #endregion 上下文压制 [CONTEXT SUPPRESSION]

        #region 资产持有 [ASSET OWNERSHIP]

        /// <summary>
        /// 重新接管当前配置的动作资产：运行期替换 <see cref="m_InputActions"/> 后显式调用。
        /// </summary>
        /// <remarks>
        /// 查询不再自动检测资产变化。重载只更换接管对象：不加载持久化覆写，也不取消旧资产上进行中的重绑会话。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void ReloadActions()
        {
            BindAsset();
        }

        /// <summary>
        /// 接管当前配置的动作资产：启用、建全量动作槽、按压制态对齐 Map 启停。不加载持久化覆写（仅初始化装配时加载）。
        /// </summary>
        private void BindAsset()
        {
            ReleaseAssetIfOwned();
            _boundActions = null;
            ActionCache.Clear();

            var asset = InputActions;
            if (asset == null)
            {
                LogUtility.Error("Please set Input Actions in {0} or 'Project Settings -> Input System Package'", nameof(InputServiceSettings));
                return;
            }

            EnsureAssetEnabled(asset);
            var maps = asset.actionMaps;
            for (int i = 0; i < maps.Count; i++)
            {
                InputActionMap map = maps[i];
                EActionContext context = GetContext(map.name);
                var actions = map.actions;
                for (int j = 0; j < actions.Count; j++)
                {
                    ActionCache.Add(new InputActionKey(map.name, actions[j].name),
                        new ActionSlot { Action = actions[j], Context = context });
                }
            }
            _boundActions = asset;
            ApplySuppressionState();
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
            PlayerMapNames.Clear();
            UIMapNames.Clear();

            if (m_PlayerActionMaps != null)
            {
                for (int i = 0; i < m_PlayerActionMaps.Length; i++)
                {
                    if (!string.IsNullOrEmpty(m_PlayerActionMaps[i])) PlayerMapNames.Add(m_PlayerActionMaps[i]);
                }
            }

            if (m_UIActionMaps != null)
            {
                for (int i = 0; i < m_UIActionMaps.Length; i++)
                {
                    if (!string.IsNullOrEmpty(m_UIActionMaps[i])) UIMapNames.Add(m_UIActionMaps[i]);
                }
            }
        }

        private static void LogTypeMismatchWarning(string actionGroup, string actionName, InputAction action, string readType)
        {
            string fullActionName = new InputActionKey(actionGroup, actionName).ToFullName();
            LogUtility.Warning($"Action '{fullActionName}' value type is not compatible with {readType}. " +
                             $"Expected control type: '{action.expectedControlType}'. Returning default value.");
        }

        #endregion 资产持有 [ASSET OWNERSHIP]
    }
}
#endif
