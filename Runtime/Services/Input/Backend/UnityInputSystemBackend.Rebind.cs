#if ENABLE_INPUT_SYSTEM
using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.InputSystem;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// <see cref="UnityInputSystemBackend"/> 的重绑定实现：交互式监听、冲突处置与绑定覆写读写。
    /// </summary>
    /// <remarks>
    /// 落绑走 <see cref="InputBinding.overridePath"/>：不篡改资产原始绑定，重置即清覆写；覆写经 <see cref="BindingOverrideStore"/> 整体持久化。 <br />
    /// 落点由 <see cref="BindingSelector"/> 按部件名 / 设备类别选择；冲突判定经 <see cref="BindingPathOverlap"/> 识别别名与派生布局。 <br />
    /// 同一后端同时至多一个进行中的交互会话（<see cref="InteractiveRebindSession"/>），新会话发起使上一个以 Cancelled 终结；
    /// 后端关停时未决监听一律取消。 <br />
    /// 重绑与覆写读写不经查询压制门控：设置页在模态打开或输入被禁用时仍可读取、重置。
    /// </remarks>
    partial class UnityInputSystemBackend : IInputRebindable
    {
        /// <inheritdoc />
        public UniTask<InputRebindResult> RebindAsync(string actionName, string actionGroup,
            InputRebindOptions options, CancellationToken cancelToken)
        {
            var action = ResolveActionUngated(actionName, actionGroup);
            if (action == null || action.bindings.Count == 0 || !HasRebindTarget(action, options))
                return UniTask.FromResult(InputRebindResult.Failed(ERebindOutcome.NotRebindable, actionGroup, actionName));

            _activeSession?.Cancel(ERebindOutcome.Cancelled);

            var session = new InteractiveRebindSession(this, action, actionGroup, actionName, options, cancelToken);
            _activeSession = session;
            return session.Run();
        }

        /// <inheritdoc />
        public bool TryGetBindingOverride(string actionName, string actionGroup, out InputBindingData data)
        {
            data = default;
            var action = ResolveActionUngated(actionName, actionGroup);
            if (action == null) return false;

            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var binding = bindings[i];
                string overridePath = binding.overridePath;
                if (string.IsNullOrEmpty(overridePath)) continue;
                if (binding.isComposite) continue;

                data = new InputBindingData(overridePath,
                    binding.isPartOfComposite ? binding.name : null, false, i);
                return true;
            }

            return false;
        }

        /// <inheritdoc />
        public void ApplyBindingOverride(string actionName, string actionGroup, in InputBindingData data)
        {
            var action = ResolveActionUngated(actionName, actionGroup);
            if (action == null)
            {
                LogUtility.Warning($"ApplyBindingOverride: action '{new InputActionKey(actionGroup, actionName).ToFullName()}' not found.");
                return;
            }

            if (string.IsNullOrEmpty(data.Path))
            {
                ResetBinding(actionName, actionGroup);
                return;
            }

            int bindingIndex = BindingSelector.ResolveForPath(action, data.Path, data.PartName);
            if (bindingIndex < 0)
            {
                LogUtility.Warning($"ApplyBindingOverride: no override target on '{new InputActionKey(actionGroup, actionName).ToFullName()}' (path '{data.Path}').");
                return;
            }

            action.ApplyBindingOverride(bindingIndex, data.Path);
            RefreshActionEnabled(action);
            BindingOverrideStore.Save(action.actionMap.asset);
        }

        /// <inheritdoc />
        public void ResetBinding(string actionName, string actionGroup)
        {
            var action = ResolveActionUngated(actionName, actionGroup);
            if (action == null) return;

            action.RemoveAllBindingOverrides();
            RefreshActionEnabled(action);
            BindingOverrideStore.Save(action.actionMap.asset);
        }

        /// <inheritdoc />
        public void ResetAllBindings()
        {
            // 只作用于已接管的资产：运行期替换 m_InputActions 而未 ReloadActions 时不越过去改它
            var asset = _boundActions;
            if (asset == null) return;

            asset.RemoveAllBindingOverrides();
            BindingOverrideStore.Save(asset);
        }

        /// <summary>
        /// 不经压制门控解析重绑与显式覆写的目标动作（在已接管的资产上）。
        /// </summary>
        private InputAction ResolveActionUngated(string actionName, string actionGroup)
        {
            string fullName = new InputActionKey(actionGroup, actionName).ToFullName();
            return FindActionSafe(_boundActions, fullName);
        }

        /// <summary>
        /// 发起前校验落点存在：复合部件按部件名、显式设备按设备类别、其余至少有一条普通绑定。
        /// </summary>
        private static bool HasRebindTarget(InputAction action, InputRebindOptions options)
        {
            string targetDevice = BindingSelector.NormalizeDeviceLayout(options.TargetDevice);
            if (!string.IsNullOrEmpty(options.PartName))
                return BindingSelector.FindPart(action, options.PartName, targetDevice) >= 0;
            if (targetDevice != null)
                return BindingSelector.FindPlainByDevice(action, targetDevice) >= 0;
            return BindingSelector.FindFirstPlain(action) >= 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void LoadPersistedOverrides()
        {
            BindingOverrideStore.Load(_boundActions);
        }

        /// <summary>
        /// 覆写变更后按压制态对齐动作启停：被压制保持禁用，否则启用。
        /// </summary>
        private void RefreshActionEnabled(InputAction action)
        {
            if (IsActionSuppressed(action)) action.Disable();
            else action.Enable();
        }

        internal void ClearActiveSession(InteractiveRebindSession session)
        {
            if (ReferenceEquals(_activeSession, session)) _activeSession = null;
        }
    }
}
#endif
