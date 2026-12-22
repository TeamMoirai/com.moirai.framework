#if ENABLE_INPUT_SYSTEM
using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 基于 Unity Input System（Package）的输入处理器，需定义 ENABLE_INPUT_SYSTEM。
    /// </summary>
    /// <remarks>
    /// 压制门控由后端中心化：<c>Enabled=false</c> 时动作类查询（按钮/轴/向量）一律返回默认值（硬门控）。 <br />
    /// 玩家压制（锁定/模态/禁用）整体禁用玩家上下文 Map（默认 Player）；UI 压制整体禁用 UI 上下文 Map（默认 UI）。 <br />
    /// 模态打开时玩家 Map 断开而 UI Map 保持可用，模态自身热键不受影响；未列入两类 Map 的动作不受上下文压制。 <br />
    /// 鼠标查询不参与门控。
    /// </remarks>
    [Serializable]
    [ProviderDisplay(title: "Input System（新版）", description: "Input System 包，支持玩家/UI 上下文 Map 压制与模态门控")]
    [MovedFrom(true, "Moirai.Atropos.Input", "Moirai.Atropos", "UnityInputSystemHandler")]
    internal sealed partial class UnityInputSystemBackend : ServiceBase, IInputService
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

        public InputActionAsset InputActions => m_InputActions ?? InputSystem.actions;

        // 状态组合语义（Enabled/Lock/PreventUI/UIModal）——组合持有，压制态自动重置设备输入
        private readonly InputStateMachine _state = new InputStateMachine();

        // 缓存 InputAction 引用提升性能——值类型组合键（InputActionKey），查询热路径零分配；
        // 值类型不匹配负缓存按条目内标志位记录（动作+读取类型只探测/告警一次，之后直接降级）
        private sealed class CachedAction
        {
            public InputAction Action;              // null = 未找到负缓存
            public bool FloatMismatch;
            public bool Vector2Mismatch;
        }

        private readonly Dictionary<InputActionKey, CachedAction> _actionCache = new Dictionary<InputActionKey, CachedAction>();

        // 上下文 Map 名集合（OnInit 从序列化数组重建）
        private readonly HashSet<string> _playerMapNames = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _uiMapNames = new HashSet<string>(StringComparer.Ordinal);

        // 当前构建缓存所依据的动作资产引用——运行期资产被替换（Addressables 热更/设置变更）时重建缓存，使负缓存可恢复
        private InputActionAsset _boundActions;

        // 资产由本处理器启用（而非项目级资产自动启用）——OnShutdown/换绑时负责对称关闭
        private bool _assetEnabledByUs;

        // 进行中的重绑会话（实现在 .Rebind 分部；null = 无监听）
        private RebindSession _activeSession;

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
            if (Context != null)
            {
                InputService.OnHandlerInitialized();
            }
            _state.onResetRequested += ResetAllInputStates;
            _state.onSuppressionChanged += ApplySuppressionState;
            _actionCache.Clear();
            RebuildMapNameSets();

            var asset = InputActions;
            if (asset == null)
            {
                LogUtility.Error("Please set Input Actions in {0} or 'Project Settings -> Input System Package'", nameof(InputServiceSettings));
                return;
            }

            // 自定义资产不会自动启用（仅项目级 InputSystem.actions 由 Player Loop 启用）——此处接管并跟踪所有权
            EnsureAssetEnabled(asset);

            for (int i = 0; i < asset.actionMaps.Count; i++)
            {
                InputActionMap actionMap = asset.actionMaps[i];
                for (int j = 0; j < actionMap.actions.Count; j++)
                {
                    InputAction action = actionMap.actions[j];
                    _actionCache.Add(new InputActionKey(actionMap.name, action.name), new CachedAction { Action = action });
                }
            }

            _boundActions = asset;
            ApplySuppressionState();

            // 已存的重绑定覆写在资产就位后恢复（GameSettings 无键即无覆写）
            LoadPersistedOverrides();
        }

        protected override void OnShutdown()
        {
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                InputService.InvalidateHandler(this);
            }
            if (Context != null)
            {
                InputService.OnHandlerShuttingDown();
            }
            _state.onResetRequested -= ResetAllInputStates;
            _state.onSuppressionChanged -= ApplySuppressionState;
            _actionCache.Clear();

            // 未决重绑会话以取消终结（等待方收到 Cancelled 结果，等待方任务不悬挂）
            _activeSession?.Cancel(ERebindOutcome.Cancelled);
            _activeSession = null;

            ReleaseAssetIfOwned();
            _boundActions = null;
        }

        public bool GetButtonDown(string actionName, string actionGroup = "")
        {
            bool output = false;
            
            var action = GetInputAction(actionGroup, actionName);
            if (action != null) output = action.WasPressedThisFrame();
            
            return output;
        }

        public bool GetButtonUp(string actionName, string actionGroup = "")
        {
            bool output = false;
            
            var action = GetInputAction(actionGroup, actionName);
            if (action != null) output = action.WasReleasedThisFrame();
            
            return output;
        }
        
        public bool GetBool(string actionName, string actionGroup = "")
        {
            bool output = false;
            
            var action = GetInputAction(actionGroup, actionName);
            if (action != null) output = action.IsPressed();
            
            return output;
        }

        public float GetFloat(string actionName, string actionGroup = "")
        {
            var entry = GetCachedAction(actionGroup, actionName);
            var action = entry?.Action;
            if (action == null || entry.FloatMismatch) return 0f;

            try
            {
                return action.ReadValue<float>();
            }
            catch (ArgumentException)
            {
                // 动作值类型与 float 不兼容（如配置为 Vector2）——负缓存后不再逐帧 throw
                entry.FloatMismatch = true;
                LogTypeMismatchWarning(actionGroup, actionName, action, "float");
                return 0f;
            }
        }

        public Vector2 GetVector2(string actionName, string actionGroup = "")
        {
            var entry = GetCachedAction(actionGroup, actionName);
            var action = entry?.Action;
            if (action == null || entry.Vector2Mismatch) return Vector2.zero;

            try
            {
                return action.ReadValue<Vector2>();
            }
            catch (ArgumentException)
            {
                entry.Vector2Mismatch = true;
                LogTypeMismatchWarning(actionGroup, actionName, action, "Vector2");
                return Vector2.zero;
            }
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
            // Mouse.current 在无鼠标设备（掌机/部分主机/移动端）上为 null，按降级契约返回默认值
            var mouse = Mouse.current;
            return mouse != null ? mouse.position.ReadValue() : Vector2.zero;
        }

        private static readonly Vector2 s_ScalingFactor = new Vector2(0.00833f, 0.00833f); // 1/120
        public Vector2 GetScrollDelta()
        {
            var mouse = Mouse.current;
            if (mouse == null) return Vector2.zero;

            // 新输入系统的 scroll 返回的是 tick（刻度），每滚一格通常是 120
            // 除以 120 缩放为滚动一格≈1 的量级
            return Vector2.Scale(mouse.scroll.ReadValue(), s_ScalingFactor);
        }

        /// <summary>
        /// 获取指定鼠标按键的控件；无鼠标设备时返回 null（由调用方按降级契约兜底）。
        /// </summary>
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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private InputAction GetInputAction(string actionGroup, string actionName)
        {
            return GetCachedAction(actionGroup, actionName)?.Action;
        }

        /// <summary>
        /// 解析动作缓存条目，全局硬门控与上下文压制门控在此收敛。
        /// </summary>
        /// <remarks>返回 <c>null</c> 表示查询降级（未启用/被压制/未找到/资产缺失）；返回条目的 <see cref="CachedAction.Action"/> 为 <c>null</c> 表示未找到负缓存。 <br />
        /// </remarks>
        private CachedAction GetCachedAction(string actionGroup, string actionName)
        {
            // 全局硬门控：未启用时动作类查询一律降级（鼠标查询不经此路径，不受门控）
            if (!_state.Enabled) return null;

            var asset = InputActions;
            if (asset == null)
            {
                // OnInit 已报错，此处按降级契约静默返回默认值
                return null;
            }

            // 资产引用变化（运行期替换/延迟赋值）时重建缓存，使此前的负缓存（未找到/类型不匹配）可恢复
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
            {
                // 仅未命中路径合成全限定名（每动作一次，非热路径）
                string fullActionName = key.ToFullName();
                var action = asset.FindAction(fullActionName);
                entry = new CachedAction { Action = action };
                _actionCache.Add(key, entry);

                if (action != null)
                {
                    if (!IsActionSuppressed(action)) action.Enable();
                }
                else
                {
                    LogUtility.Warning($"Action '{fullActionName}' not found! " +
                                     "Please check Input Action Asset configuration.");
                }
                // Debug.Log($"GetInputAction: {fullActionName} - {action}");
            }

            // 上下文压制门控：被压制 Map 的动作查询降级（Map 已被整体禁用，此处为兜底与即时生效）
            if (entry.Action != null && IsActionSuppressed(entry.Action)) return null;

            return entry;
        }

        /// <summary>
        /// 按当前有效压制态启用或禁用上下文 Map（由 <see cref="InputStateMachine.onSuppressionChanged"/> 驱动，OnInit 末尾对齐一次）。
        /// </summary>
        /// <remarks>未列入两类 Map 的动作不受影响；Map 禁用后其全部动作（含尚未缓存的）查询自然降级。</remarks>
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
        }

        /// <summary>
        /// 动作当前是否处于被压制的上下文（玩家压制且属于玩家 Map / UI 压制且属于 UI Map）。
        /// </summary>
        private bool IsActionSuppressed(InputAction action)
        {
            var map = action.actionMap;
            if (map == null) return false;

            if (_playerMapNames.Contains(map.name)) return _state.IsPlayerInputSuppressed;
            if (_uiMapNames.Contains(map.name)) return _state.IsUIInteractionSuppressed;
            return false;
        }

        /// <summary>
        /// 自定义资产未启用时接管启用（项目级资产已由 Player Loop 启用，不重复接管）。
        /// </summary>
        private void EnsureAssetEnabled(InputActionAsset asset)
        {
            if (asset.enabled) return;

            asset.Enable();
            _assetEnabledByUs = true;
        }

        /// <summary>
        /// 换绑/关闭时对称释放由本处理器启用的资产。
        /// </summary>
        private void ReleaseAssetIfOwned()
        {
            if (!_assetEnabledByUs || _boundActions == null) return;

            _boundActions.Disable();
            _assetEnabledByUs = false;
        }

        /// <summary>
        /// 从序列化数组重建上下文 Map 名集合（空名跳过，防止误匹配未命名 Map）。
        /// </summary>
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

        /// <summary>
        /// 类型不匹配告警（仅首次探测到不匹配时调用一次，非热路径）。
        /// </summary>
        private static void LogTypeMismatchWarning(string actionGroup, string actionName, InputAction action, string readType)
        {
            string fullActionName = new InputActionKey(actionGroup, actionName).ToFullName();
            LogUtility.Warning($"Action '{fullActionName}' value type is not compatible with {readType}. " +
                             $"Expected control type: '{action.expectedControlType}'. Returning default value.");
        }
    }
}
#endif