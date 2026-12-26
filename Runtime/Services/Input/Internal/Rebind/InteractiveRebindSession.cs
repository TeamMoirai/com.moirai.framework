#if ENABLE_INPUT_SYSTEM
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.InputSystem;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 一次交互式重绑的监听会话：驱动 <see cref="InputActionRebindingExtensions.RebindingOperation"/>，
    /// 候选路径经落点选择与冲突处置后由会话显式落绑并发布终态。
    /// </summary>
    /// <remarks>
    /// 保证：预取消令牌同步完成；跨线程取消切回主线程；事件订阅者异常不使等待任务悬挂；
    /// 后端关停取消未决监听；压制翻转时监听目标保持禁用（同一后端同时至多一个会话由后端保证）。 <br />
    /// 终态统一：事件与任务携带同一份结果。仅主线程驱动（令牌回调可能来自后台线程，只负责投递）。
    /// </remarks>
    internal sealed class InteractiveRebindSession
    {
        private const string CANCEL_CONTROL_PATH = "<Keyboard>/escape";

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

        public InteractiveRebindSession(UnityInputSystemBackend owner, InputAction action, string actionGroup,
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

        /// <summary>
        /// 开始监听；返回在终态完成的任务。
        /// </summary>
        public UniTask<InputRebindResult> Run()
        {
            _mainThreadId = Thread.CurrentThread.ManagedThreadId;
            if (_cancelToken.CanBeCanceled)
            {
                _cancelRegistration = _cancelToken.Register(
                    static state => ((InteractiveRebindSession)state).OnTokenCancelled(), this);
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
                var operation = _action.PerformInteractiveRebinding()
                    .OnApplyBinding(OnApplyBinding)
                    .OnComplete(OnOperationComplete)
                    .OnCancel(OnOperationCancel);

                if (!_options.IncludeMouseAndTouch)
                {
                    operation.WithControlsExcluding("<Mouse>");
                    operation.WithControlsExcluding("<Touchscreen>");
                }

                if (!string.IsNullOrEmpty(_options.PartName))
                    operation.WithExpectedControlType(ResolvePartExpectedLayout());
                string targetDevice = BindingSelector.NormalizeDeviceLayout(_options.TargetDevice);
                if (!string.IsNullOrEmpty(targetDevice))
                    operation.WithControlsHavingToMatchPath(FormatDevicePath(targetDevice));
                if (_options.TimeoutSeconds > 0f) operation.WithTimeout(_options.TimeoutSeconds);
                operation.WithCancelingThrough(CANCEL_CONTROL_PATH);

                _operation = operation;
                operation.Start();
                return _completion.Task;
            }
            catch
            {
                AbortFailedStart();
                throw;
            }
        }

        /// <summary>
        /// 以指定终态取消监听（用户取消控件、令牌触发或后端关停）。
        /// </summary>
        public void Cancel(ERebindOutcome outcome)
        {
            if (_finished) return;
            _finished = true;

            DisposeSessionResources(cancelOperation: true);
            CompleteTerminal(InputRebindResult.Failed(outcome, _actionGroup, _actionName));
        }

        /// <summary>
        /// 压制恢复路径（Map 整体 Enable 会无条件复活单独禁用的动作）后补偿：监听期目标动作保持禁用。
        /// </summary>
        internal void KeepTargetDisabled()
        {
            if (_finished) return;
            if (_action.enabled) _action.Disable();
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

        private void OnApplyBinding(InputActionRebindingExtensions.RebindingOperation operation, string path)
        {
            // 落绑由会话在完成时显式执行（需要先选落点、判冲突），这里只记候选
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
            CompleteTerminal(result);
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
                    CompleteTerminal(InputRebindResult.Failed(ERebindOutcome.Cancelled, _actionGroup, _actionName));
                    return;
                }

                int targetIndex = BindingSelector.ResolveForRebind(_action, _options.PartName, _options.TargetDevice, candidatePath);
                if (targetIndex < 0)
                {
                    // 候选控件所属设备在该动作上没有可改的绑定：不改掉别的设备的绑定
                    CompleteTerminal(InputRebindResult.Failed(ERebindOutcome.NotRebindable, _actionGroup, _actionName));
                    return;
                }

                // 会话持有的是发起时的动作引用：资产运行期被替换时仍落在原资产上
                var asset = _action.actionMap.asset;
                int conflictIndex = BindingPathOverlap.FindConflict(asset, _action, candidatePath,
                    _options.ConflictOnNestedControls, out var conflictAction);
                var policy = _options.ConflictPolicy;
                if (conflictIndex >= 0 && policy != ERebindConflictPolicy.Override && policy != ERebindConflictPolicy.Swap)
                {
                    // Fail 与 Cancel 都不落绑，终态统一为 Conflict
                    CompleteTerminal(InputRebindResult.Conflict(_actionGroup, _actionName, GetFullName(conflictAction)));
                    return;
                }

                string previousPath = _action.bindings[targetIndex].effectivePath;
                _action.ApplyBindingOverride(targetIndex, candidatePath);

                string conflictedAction = null;
                if (conflictIndex >= 0)
                {
                    ResolveConflict(policy, conflictAction, conflictIndex, candidatePath, previousPath,
                        _options.ConflictOnNestedControls);
                    conflictedAction = GetFullName(conflictAction);
                }

                BindingOverrideStore.Save(asset);

                CompleteTerminal(new InputRebindResult(ERebindOutcome.Applied, _actionGroup, _actionName, candidatePath, conflictedAction));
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

        /// <summary>
        /// 冲突处置（目标动作已落新绑定之后执行，处置结果随整体覆写一并落盘）。
        /// </summary>
        private static void ResolveConflict(ERebindConflictPolicy policy, InputAction conflictAction, int conflictIndex,
            string candidatePath, string previousPath, bool conflictOnNested)
        {
            if (policy == ERebindConflictPolicy.Swap && !string.IsNullOrEmpty(previousPath))
            {
                // 交换：占用方接手目标动作原先的生效绑定
                conflictAction.ApplyBindingOverride(conflictIndex, previousPath);
                return;
            }

            // Override（或 Swap 而目标原先无绑定）：原绑定按同一冲突口径与候选重叠则显式解绑，否则清掉其覆写回落
            var binding = conflictAction.bindings[conflictIndex];
            if (BindingPathOverlap.IsConflict(BindingPathOverlap.Compare(binding.path, candidatePath), conflictOnNested))
                conflictAction.ApplyBindingOverride(conflictIndex, string.Empty);
            else
                conflictAction.RemoveBindingOverride(conflictIndex);
        }

        private void CompleteTerminal(InputRebindResult result)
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

            // 保持「先发事件、后完成任务」顺序；订阅方异常不得吞掉任务完成，避免 await 永久悬挂
            try
            {
                EventBus.Publish(new InputRebindEvent(in result));
            }
            finally
            {
                _completion.TrySetResult(result);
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

        private static string FormatDevicePath(string deviceLayout)
        {
            string trimmed = deviceLayout.Trim();
            return trimmed.Length > 1 && trimmed[0] == '<' && trimmed[trimmed.Length - 1] == '>'
                ? trimmed
                : string.Concat("<", trimmed, ">");
        }

        /// <summary>
        /// 复合部件的期望控件类型：按部件所属复合定义推导（如 2DVector 部件期望 Axis，按键与摇杆轴均可命中）；无法推导时退回 Button。
        /// </summary>
        private string ResolvePartExpectedLayout()
        {
            int partIndex = BindingSelector.FindPart(_action, _options.PartName, _options.TargetDevice);
            if (partIndex >= 0)
            {
                var bindings = _action.bindings;
                int compositeIndex = partIndex - 1;
                while (compositeIndex >= 0 && !bindings[compositeIndex].isComposite) compositeIndex--;
                if (compositeIndex >= 0)
                {
                    string composite = bindings[compositeIndex].GetNameOfComposite();
                    string expectedLayout = InputBindingComposite.GetExpectedControlLayoutName(composite, bindings[partIndex].name);
                    if (!string.IsNullOrEmpty(expectedLayout)) return expectedLayout;
                }
            }
            return "Button";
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
    }
}
#endif
