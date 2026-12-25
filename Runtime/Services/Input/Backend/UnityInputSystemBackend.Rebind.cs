#if ENABLE_INPUT_SYSTEM
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.InputSystem;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// <see cref="UnityInputSystemBackend"/> 的重绑定实现：交互式监听、冲突检测与绑定覆写读写。
    /// </summary>
    /// <remarks>
    /// 落绑走 <see cref="InputBinding.overridePath"/>：不篡改资产原始绑定，重置即清覆写； <br />
    /// 同一后端同时至多一个进行中的交互会话，新会话发起使上一个以 <see cref="ERebindOutcome.Cancelled"/> 终结； <br />
    /// 后端关停时未决监听一律取消，等待任务不因事件订阅异常而悬挂。 <br />
    /// 交互重绑与显式覆写不经查询压制门控；覆写回读与单动作重置遵循动作查询门控。
    /// </remarks>
    partial class UnityInputSystemBackend : IInputRebindable
    {
        /// <inheritdoc />
        public UniTask<InputRebindResult> RebindAsync(string actionName, string actionGroup,
            InputRebindOptions options, CancellationToken cancelToken)
        {
            var action = ResolveRebindTarget(actionName, actionGroup);
            if (action == null ||
                ResolveOverrideTargetIndex(action, options.PartName) < 0)
                return UniTask.FromResult(InputRebindResult.Failed(ERebindOutcome.NotRebindable, actionGroup, actionName));

            _activeSession?.Cancel(ERebindOutcome.Cancelled);

            var session = new RebindSession(this, action, actionGroup, actionName, options, cancelToken);
            _activeSession = session;
            return session.Run();
        }

        /// <inheritdoc />
        public bool TryGetBindingOverride(string actionName, string actionGroup, out InputBindingData data)
        {
            data = default;
            var action = GetInputAction(actionGroup, actionName);
            if (action == null) return false;

            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var binding = bindings[i];
                string overridePath = binding.overridePath;
                if (string.IsNullOrEmpty(overridePath)) continue;
                if (binding.isComposite) continue;

                data = new InputBindingData(overridePath,
                    binding.isPartOfComposite ? binding.name : null, false);
                return true;
            }

            return false;
        }

        /// <inheritdoc />
        public void ApplyBindingOverride(string actionName, string actionGroup, in InputBindingData data)
        {
            var action = ResolveRebindTarget(actionName, actionGroup);
            var fullActionName = new InputActionKey(actionGroup, actionName).ToFullName();
            if (action == null)
            {
                LogUtility.Warning($"ApplyBindingOverride: action '{fullActionName}' not found or not rebindable.");
                return;
            }

            if (string.IsNullOrEmpty(data.Path))
            {
                ResetBinding(actionName, actionGroup);
                return;
            }

            int bindingIndex = ResolveOverrideTargetIndex(action, data.PartName);
            if (bindingIndex < 0)
            {
                LogUtility.Warning($"ApplyBindingOverride: no override target on '{fullActionName}' (path '{data.Path}').");
                return;
            }

            action.ApplyBindingOverride(bindingIndex, data.Path);
            RefreshActionEnabled(action);

            string encoded = InputRebindSettingsPolicy.Encode(in data);
            if (encoded != null) GameSettings.SetString(InputRebindSettingsPolicy.BindingKey(fullActionName), encoded);
        }

        /// <inheritdoc />
        public void ResetBinding(string actionName, string actionGroup)
        {
            var action = GetInputAction(actionGroup, actionName);
            if (action == null) return;

            action.RemoveAllBindingOverrides();
            RefreshActionEnabled(action);
            InputRebindSettingsPolicy.RemoveBinding(new InputActionKey(actionGroup, actionName).ToFullName());
        }

        /// <inheritdoc />
        public void ResetAllBindings()
        {
            var asset = InputActions;
            if (asset == null) return;

            var maps = asset.actionMaps;
            for (int i = 0; i < maps.Count; i++)
            {
                var map = maps[i];
                map.RemoveAllBindingOverrides();

                var actions = map.actions;
                for (int j = 0; j < actions.Count; j++)
                {
                    InputRebindSettingsPolicy.RemoveBinding(
                        new InputActionKey(map.name, actions[j].name).ToFullName());
                }
            }
        }

        /// <summary>
        /// 不经压制门控解析交互重绑与显式覆写的目标动作。
        /// </summary>
        private InputAction ResolveActionUngated(string actionName, string actionGroup)
        {
            string fullName = new InputActionKey(actionGroup, actionName).ToFullName();
            return FindActionSafe(InputActions, fullName);
        }

        private InputAction ResolveRebindTarget(string actionName, string actionGroup)
        {
            InputAction action = ResolveActionUngated(actionName, actionGroup);
            if (action == null || action.bindings.Count == 0) return null;
            return action;
        }

        private void LoadPersistedOverrides()
        {
            var asset = _boundActions;
            if (asset == null) return;

            var maps = asset.actionMaps;
            for (int i = 0; i < maps.Count; i++)
            {
                var map = maps[i];
                var actions = map.actions;
                for (int j = 0; j < actions.Count; j++)
                {
                    var action = actions[j];
                    string fullActionName = new InputActionKey(map.name, action.name).ToFullName();
                    string stored = GameSettings.GetString(InputRebindSettingsPolicy.BindingKey(fullActionName), null);
                    if (!InputRebindSettingsPolicy.TryDecode(stored, out var data)) continue;

                    int bindingIndex = ResolveOverrideTargetIndex(action, data.PartName);
                    if (bindingIndex < 0) continue;

                    action.ApplyBindingOverride(bindingIndex, data.Path);
                }
            }
        }

        private static int ResolveOverrideTargetIndex(InputAction action, string partName)
        {
            var bindings = action.bindings;
            if (!string.IsNullOrEmpty(partName))
            {
                for (int i = 0; i < bindings.Count; i++)
                {
                    if (bindings[i].isPartOfComposite &&
                        string.Equals(bindings[i].name, partName, StringComparison.Ordinal))
                        return i;
                }
                return -1;
            }

            for (int i = 0; i < bindings.Count; i++)
            {
                if (!bindings[i].isComposite && !bindings[i].isPartOfComposite) return i;
            }
            return -1;
        }

        private void RefreshActionEnabled(InputAction action)
        {
            bool suppressed = IsActionSuppressed(action);
            if (suppressed) action.Disable();
            else action.Enable();
        }

        private void ClearActiveSession(RebindSession session)
        {
            if (ReferenceEquals(_activeSession, session)) _activeSession = null;
        }

        /// <summary>
        /// 冲突检测：在资产全部动作中查找（目标动作之外）与候选路径生效指向同一控件的绑定。
        /// </summary>
        /// <param name="asset">动作资产。</param>
        /// <param name="target">目标动作（自身不参与冲突判定）。</param>
        /// <param name="candidatePath">候选生效路径。</param>
        /// <param name="conflictAction">冲突所在动作（无冲突时为 null）。</param>
        /// <returns>冲突绑定在其动作内的索引；无冲突为 -1。</returns>
        internal static int FindConflictBinding(InputActionAsset asset, InputAction target, string candidatePath,
            out InputAction conflictAction)
        {
            conflictAction = null;
            if (asset == null || target == null) return -1;

            var maps = asset.actionMaps;
            for (int i = 0; i < maps.Count; i++)
            {
                var actions = maps[i].actions;
                for (int j = 0; j < actions.Count; j++)
                {
                    var other = actions[j];
                    if (ReferenceEquals(other, target)) continue;

                    var bindings = other.bindings;
                    for (int k = 0; k < bindings.Count; k++)
                    {
                        if (bindings[k].isComposite) continue;

                        if (string.Equals(bindings[k].effectivePath, candidatePath, StringComparison.Ordinal))
                        {
                            conflictAction = other;
                            return k;
                        }
                    }
                }
            }
            return -1;
        }

        /// <summary>
        /// 一次交互式重绑的监听会话：驱动 RebindingOperation，候选路径经冲突判定后由会话显式落绑并发布终态事件。
        /// </summary>
        private sealed class RebindSession
        {
            private readonly UnityInputSystemBackend _owner;
            private readonly InputAction _action;
            private readonly string _actionGroup;
            private readonly string _actionName;
            private readonly InputRebindOptions _options;
            private readonly CancellationToken _cancelToken;
            private readonly UniTaskCompletionSource<InputRebindResult> _completion;
            private readonly Action _cancelOnMainThread;

            private int _mainThreadId;
            private CancellationTokenRegistration _cancelRegistration;
            private InputActionRebindingExtensions.RebindingOperation _operation;
            private bool _finished;
            private string _candidatePath;

            public RebindSession(UnityInputSystemBackend owner, InputAction action, string actionGroup,
                string actionName, InputRebindOptions options, CancellationToken cancelToken)
            {
                _owner = owner;
                _action = action;
                _actionGroup = actionGroup ?? string.Empty;
                _actionName = actionName ?? string.Empty;
                _options = options;
                _cancelToken = cancelToken;
                // 在注册取消回调之前创建完成源：预取消令牌在 Register 内同步回调 Cancel 时也能立即完成任务
                _completion = new UniTaskCompletionSource<InputRebindResult>();
                _cancelOnMainThread = CancelOnMainThread;
            }

            public UniTask<InputRebindResult> Run()
            {
                _mainThreadId = Thread.CurrentThread.ManagedThreadId;
                if (_cancelToken.CanBeCanceled)
                {
                    _cancelRegistration = _cancelToken.Register(
                        static state => ((RebindSession)state).OnTokenCancelled(), this);
                    if (_finished)
                    {
                        // Register 返回后才真正写入 _cancelRegistration，这里补释放避免同步取消留下的令牌注册泄漏
                        _cancelRegistration.Dispose();
                        return _completion.Task;
                    }
                }

                try
                {
                    _action.Disable();
                    _operation = _action.PerformInteractiveRebinding()
                        .OnApplyBinding(OnApplyBinding)
                        .OnComplete(OnOperationComplete)
                        .OnCancel(OnOperationCancel);

                    if (_options.ExcludeMouse)
                    {
                        _operation.WithControlsExcluding("<Mouse>");
                        _operation.WithControlsExcluding("<Touchscreen>");
                    }

                    if (!string.IsNullOrEmpty(_options.PartName))
                        _operation.WithExpectedControlType("Button");

                    _operation.WithCancelingThrough("<Keyboard>/escape");
                    _operation.Start();
                    return _completion.Task;
                }
                catch
                {
                    AbortFailedStart();
                    throw;
                }
            }

            private void OnTokenCancelled()
            {
                if (Thread.CurrentThread.ManagedThreadId == _mainThreadId)
                {
                    CancelOnMainThread();
                    return;
                }

                // 不等待主线程：主线程释放令牌注册时可能正在等待此回调返回。
                if (!MainThreadDispatcher.TryPost(_cancelOnMainThread))
                {
                    _completion.TrySetException(new InvalidOperationException(
                        "Rebind cancellation could not be dispatched: MainThreadDispatcher has shut down."));
                }
            }

            private void CancelOnMainThread()
            {
                Cancel(ERebindOutcome.Cancelled);
            }

            public void Cancel(ERebindOutcome outcome)
            {
                if (_finished) return;
                _finished = true;

                DisposeSessionResources(cancelOperation: true);
                CompleteTerminal(outcome, null, null,
                    InputRebindResult.Failed(outcome, _actionGroup, _actionName));
            }

            private void OnApplyBinding(InputActionRebindingExtensions.RebindingOperation operation, string path)
            {
                _candidatePath = path;
            }

            private void OnOperationCancel(InputActionRebindingExtensions.RebindingOperation operation)
            {
                Finish(InputRebindResult.Failed(ERebindOutcome.Cancelled, _actionGroup, _actionName));
            }

            private void Finish(InputRebindResult result)
            {
                if (_finished) return;
                _finished = true;

                // 由引擎 OnCancel 回调链进入：operation 已在取消路径上，不做二次 Cancel
                DisposeSessionResources(cancelOperation: false);
                CompleteTerminal(result.Outcome, result.BindingPath, result.ConflictedAction, result);
            }

            private void OnOperationComplete(InputActionRebindingExtensions.RebindingOperation operation)
            {
                if (_finished)
                {
                    operation?.Dispose();
                    return;
                }
                _finished = true;

                DisposeSessionResources(cancelOperation: false);

                try
                {
                    string candidatePath = _candidatePath;
                    if (string.IsNullOrEmpty(candidatePath))
                    {
                        CompleteTerminal(ERebindOutcome.Cancelled, null, null,
                            InputRebindResult.Failed(ERebindOutcome.Cancelled, _actionGroup, _actionName));
                        return;
                    }

                    int conflictIndex = FindConflictBinding(_owner.InputActions, _action, candidatePath, out var conflictAction);
                    if (conflictIndex >= 0 && _options.ConflictPolicy != ERebindConflictPolicy.Override)
                    {
                        string conflictedName = GetFullName(conflictAction);
                        ERebindOutcome eventOutcome = _options.ConflictPolicy == ERebindConflictPolicy.Cancel
                            ? ERebindOutcome.Cancelled
                            : ERebindOutcome.Conflict;
                        // Cancel 策略发布 Cancelled 事件、任务结果保持 Conflict 快照
                        CompleteTerminal(eventOutcome, null, conflictedName,
                            InputRebindResult.Conflict(_actionGroup, _actionName, conflictedName));
                        return;
                    }

                    if (conflictIndex >= 0)
                    {
                        // Override 策略：原绑定指回候选路径则显式解绑，否则清掉其覆写回落
                        var binding = conflictAction.bindings[conflictIndex];
                        if (string.Equals(binding.path, candidatePath, StringComparison.Ordinal))
                            conflictAction.ApplyBindingOverride(conflictIndex, string.Empty);
                        else
                            conflictAction.RemoveBindingOverride(conflictIndex);
                    }

                    int targetIndex = ResolveOverrideTargetIndex(_action, _options.PartName);
                    if (targetIndex < 0)
                    {
                        CompleteTerminal(ERebindOutcome.NotRebindable, null, null,
                            InputRebindResult.Failed(ERebindOutcome.NotRebindable, _actionGroup, _actionName));
                        return;
                    }

                    _action.ApplyBindingOverride(targetIndex, candidatePath);

                    string fullActionName = new InputActionKey(_actionGroup, _actionName).ToFullName();
                    string encoded = InputRebindSettingsPolicy.Encode(new InputBindingData(candidatePath, _options.PartName));
                    if (encoded != null) GameSettings.SetString(InputRebindSettingsPolicy.BindingKey(fullActionName), encoded);

                    string conflicted = conflictIndex >= 0 ? GetFullName(conflictAction) : null;
                    CompleteTerminal(ERebindOutcome.Applied, candidatePath, conflicted,
                        new InputRebindResult(ERebindOutcome.Applied, _actionGroup, _actionName, candidatePath, conflicted));
                }
                catch (Exception exception) when (_completion.Task.Status == UniTaskStatus.Pending)
                {
                    try
                    {
                        RestoreActionState();
                    }
                    finally
                    {
                        _owner.ClearActiveSession(this);
                        _completion.TrySetException(exception);
                    }
                    throw;
                }
            }

            private void CompleteTerminal(ERebindOutcome eventOutcome, string bindingPath, string conflictedAction,
                InputRebindResult taskResult)
            {
                Exception restoreException = null;
                try
                {
                    RestoreActionState();
                }
                catch (Exception exception)
                {
                    restoreException = exception;
                    throw;
                }
                finally
                {
                    _owner.ClearActiveSession(this);
                    if (restoreException != null) _completion.TrySetException(restoreException);
                }
                PublishAndComplete(
                    new InputRebindResult(eventOutcome, _actionGroup, _actionName, bindingPath, conflictedAction),
                    taskResult);
            }

            private void PublishAndComplete(InputRebindResult eventResult, InputRebindResult taskResult)
            {
                // 保持「先发事件、后完成任务」顺序；订阅方异常不得吞掉任务完成，避免 await 永久悬挂
                try
                {
                    EventBus.Publish(new InputRebindEvent(in eventResult));
                }
                finally
                {
                    _completion.TrySetResult(taskResult);
                }
            }

            private void DisposeSessionResources(bool cancelOperation)
            {
                try
                {
                    _cancelRegistration.Dispose();
                }
                catch (Exception exception)
                {
                    LogUtility.Error(exception.ToString());
                }

                var operation = _operation;
                _operation = null;
                if (operation == null) return;

                try
                {
                    if (cancelOperation) operation.Cancel();
                }
                catch (Exception exception)
                {
                    LogUtility.Error(exception.ToString());
                }
                finally
                {
                    try
                    {
                        operation.Dispose();
                    }
                    catch (Exception exception)
                    {
                        LogUtility.Error(exception.ToString());
                    }
                }
            }

            private void AbortFailedStart()
            {
                if (_finished) return;
                _finished = true;
                DisposeSessionResources(cancelOperation: true);
                RestoreActionState();
                _owner.ClearActiveSession(this);
            }

            private static string GetFullName(InputAction action)
            {
                return new InputActionKey(action.actionMap.name, action.name).ToFullName();
            }

            private void RestoreActionState()
            {
                if (_action.enabled) return;
                if (_owner.IsActionSuppressed(_action)) return;
                _action.Enable();
            }

            /// <summary>
            /// 压制恢复路径（Map 整体 Enable 会无条件复活单独禁用的动作）后补偿：监听期目标动作保持禁用。
            /// </summary>
            internal void KeepTargetDisabled()
            {
                if (_finished) return;
                if (_action.enabled) _action.Disable();
            }
        }
    }
}
#endif
