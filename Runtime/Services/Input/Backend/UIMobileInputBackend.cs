using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 基于场景 UI 元素（InputButton/InputAxes 组件）的虚拟输入处理器，适用于移动端。
    /// </summary>
    /// <remarks>
    /// 虚拟组件经 <see cref="UIMobileInputRegistry"/> 自注册（OnEnable/OnDisable），延迟实例化与销毁均自动同步，本处理器不做场景扫描。 <br />
    /// GetButtonDown/GetButtonUp 读取组件上的帧闩锁边沿，与查询次数无关，同帧点按不丢边。 <br />
    /// 虚拟输入按组件的 ActionName 寻址：优先解析 Group/Name，未命中回退平铺名称；鼠标查询恒返回默认值。 <br />
    /// <c>Enabled=false</c> 或应用失焦为全局硬门控；玩家/UI 上下文压制为 Input System 后端专属能力。
    /// </remarks>
    [Serializable]
    [ProviderDisplay(title: "UI 虚拟输入", description: "场景 InputButton/InputAxes 组件自注册，适合移动端虚拟按键")]
    [MovedFrom(true, "Moirai.Atropos.Input", "Moirai.Atropos", "UIMobileInputHandler")]
    internal sealed class UIMobileInputBackend : InputBackend
    {
        #region 字段 [FIELDS]

        // 正缓存仅在组件引用失效时重解析；注册表版本变化只清负缓存，允许延迟注册恢复查询
        private Dictionary<InputActionKey, InputButton> _resolvedButtons;
        private Dictionary<InputActionKey, InputAxes> _resolvedAxes;
        private HashSet<InputActionKey> _unresolvedButtons;
        private HashSet<InputActionKey> _unresolvedAxes;
        private int _cacheRegistryVersion = -1;

        #endregion 字段 [FIELDS]

        #region 缓存 [CACHES]

        private Dictionary<InputActionKey, InputButton> ResolvedButtons => _resolvedButtons ??= new Dictionary<InputActionKey, InputButton>();
        private Dictionary<InputActionKey, InputAxes> ResolvedAxes => _resolvedAxes ??= new Dictionary<InputActionKey, InputAxes>();
        private HashSet<InputActionKey> UnresolvedButtons => _unresolvedButtons ??= new HashSet<InputActionKey>();
        private HashSet<InputActionKey> UnresolvedAxes => _unresolvedAxes ??= new HashSet<InputActionKey>();

        #endregion 缓存 [CACHES]

        #region 生命周期 [LIFECYCLE]

        protected override void OnInitBackend()
        {
            _cacheRegistryVersion = -1;
            ClearResolutionCaches();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void OnShutdownBackend()
        {
            ClearResolutionCaches();
        }

        #endregion 生命周期 [LIFECYCLE]

        #region 读取面 [QUERIES]

        /// <inheritdoc />
        public override bool GetButtonDown(string actionName, string actionGroup = "")
        {
            return IsAcceptingInput && TryResolveButton(actionName, actionGroup, out InputButton button) && button.WasPressedThisFrame;
        }

        /// <inheritdoc />
        public override bool GetButtonUp(string actionName, string actionGroup = "")
        {
            return IsAcceptingInput && TryResolveButton(actionName, actionGroup, out InputButton button) && button.WasReleasedThisFrame;
        }

        /// <inheritdoc />
        public override bool GetBool(string actionName, string actionGroup = "")
        {
            return IsAcceptingInput && TryResolveButton(actionName, actionGroup, out InputButton inputButton) && inputButton.BoolValue;
        }

        /// <summary>IUIFloatAction 尚无对应虚拟组件，按降级契约返回默认值。</summary>
        /// <inheritdoc />
        public override float GetFloat(string actionName, string actionGroup = "")
        {
            return 0f;
        }

        /// <inheritdoc />
        public override Vector2 GetVector2(string actionName, string actionGroup = "")
        {
            return IsAcceptingInput && TryResolveAxes(actionName, actionGroup, out InputAxes axes)
                ? axes.Vector2Value
                : Vector2.zero;
        }

        /// <inheritdoc />
        public override bool GetMouseButtonDown(EMouseButton button)
        {
            return false;
        }

        /// <inheritdoc />
        public override bool GetMouseButtonUp(EMouseButton button)
        {
            return false;
        }

        /// <inheritdoc />
        public override bool GetMouseButtonPressed(EMouseButton button)
        {
            return false;
        }

        /// <inheritdoc />
        public override Vector2 GetMousePosition()
        {
            return Vector2.zero;
        }

        /// <inheritdoc />
        public override Vector2 GetScrollDelta()
        {
            return Vector2.zero;
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void ResetAllInputStates()
        {
            UIMobileInputRegistry.ResetAllStates();
        }

        #endregion 读取面 [QUERIES]

        #region 解析 [RESOLUTION]

        private bool TryResolveButton(string actionName, string actionGroup, out InputButton button)
        {
            SyncRegistryVersion();
            var key = new InputActionKey(actionGroup, actionName);
            if (ResolvedButtons.TryGetValue(key, out button))
            {
                if (button != null) return true;
                _resolvedButtons.Remove(key);
            }

            if (UnresolvedButtons.Contains(key))
            {
                button = null;
                return false;
            }

            if ((key.HasGroup && UIMobileInputRegistry.TryGetButton(key.ToFullName(), out button)) ||
                UIMobileInputRegistry.TryGetButton(actionName, out button))
            {
                ResolvedButtons[key] = button;
                return true;
            }

            UnresolvedButtons.Add(key);
            button = null;
            return false;
        }

        private bool TryResolveAxes(string actionName, string actionGroup, out InputAxes axes)
        {
            SyncRegistryVersion();
            var key = new InputActionKey(actionGroup, actionName);
            if (ResolvedAxes.TryGetValue(key, out axes))
            {
                if (axes != null) return true;
                _resolvedAxes.Remove(key);
            }

            if (UnresolvedAxes.Contains(key))
            {
                axes = null;
                return false;
            }

            if ((key.HasGroup && UIMobileInputRegistry.TryGetAxes(key.ToFullName(), out axes)) ||
                UIMobileInputRegistry.TryGetAxes(actionName, out axes))
            {
                ResolvedAxes[key] = axes;
                return true;
            }

            UnresolvedAxes.Add(key);
            axes = null;
            return false;
        }

        private void SyncRegistryVersion()
        {
            int version = UIMobileInputRegistry.Version;
            if (version == _cacheRegistryVersion) return;
            UnresolvedButtons.Clear();
            UnresolvedAxes.Clear();
            _cacheRegistryVersion = version;
        }

        private void ClearResolutionCaches()
        {
            _resolvedButtons?.Clear();
            _resolvedAxes?.Clear();
            _unresolvedButtons?.Clear();
            _unresolvedAxes?.Clear();
        }

        #endregion 解析 [RESOLUTION]
    }
}
