using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 异步 UI 命令：UniTask 执行、防重入、可取消，运行态参与门卫并通知变化。
    /// </summary>
    /// <remarks>
    /// 执行器异常经状态恢复后向上传播（await 侧观察）；<see cref="IUICommand.Execute"/> 为即发即弃，异常交给 UniTask 未观察异常通道。
    /// </remarks>
    public sealed class AsyncUICommand : IUICommand
    {
        private readonly Func<CancellationToken, UniTask> _execute;
        private readonly Func<bool> _canExecute;
        private CancellationTokenSource _currentCancellation;

        /// <summary>获取是否正在运行。</summary>
        public bool IsRunning { get; private set; }

        /// <summary>获取命令是否已启用。</summary>
        public bool IsEnabled { get; internal set; } = true;

        /// <inheritdoc />
        public bool CanExecute => IsEnabled && !IsRunning && (_canExecute?.Invoke() ?? true);

        /// <inheritdoc />
        public event Action CanExecuteChanged;

        /// <summary>
        /// 构造异步命令。
        /// </summary>
        public AsyncUICommand(Func<CancellationToken, UniTask> execute, Func<bool> canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        /// <summary>
        /// 异步执行命令；门卫关闭或运行中时返回已完成任务。
        /// </summary>
        public UniTask ExecuteAsync(CancellationToken ct)
        {
            return CanExecute ? RunAsync(ct) : UniTask.CompletedTask;
        }

        /// <summary>
        /// 取消当前运行。
        /// </summary>
        public void Cancel()
        {
            _currentCancellation?.Cancel();
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUICommand.Execute()
        {
            ExecuteAsync(CancellationToken.None).Forget();
        }

        private async UniTask RunAsync(CancellationToken ct)
        {
            var linkedToCaller = ct.CanBeCanceled;
            var linked = CancellationPool.Rent(linkedToCaller, ct);
            _currentCancellation = linked;
            IsRunning = true;
            try
            {
                RaiseCanExecuteChanged();
                await _execute(linked.Token);
            }
            finally
            {
                _currentCancellation = null;
                IsRunning = false;
                CancellationPool.Return(linked, linkedToCaller);
                RaiseCanExecuteChanged();
            }
        }

        private void RaiseCanExecuteChanged()
        {
            CanExecuteChanged?.Invoke();
        }

        /// <summary>
        /// 设置命令启用状态并通知可执行性变化。
        /// </summary>
        public void SetEnabled(bool isEnabled)
        {
            IsEnabled = isEnabled;
            RaiseCanExecuteChanged();
        }

        private static class CancellationPool
        {
            private const int MAX_POOL_SIZE = 16;
            private static readonly Stack<CancellationTokenSource> s_Pool = new Stack<CancellationTokenSource>(MAX_POOL_SIZE);

            public static CancellationTokenSource Rent(bool linkedToCaller, CancellationToken ct)
            {
                if (linkedToCaller)
                {
                    return CancellationTokenSource.CreateLinkedTokenSource(ct);
                }

                return s_Pool.Count > 0 ? s_Pool.Pop() : new CancellationTokenSource();
            }

            public static void Return(CancellationTokenSource source, bool linkedToCaller)
            {
                if (linkedToCaller || source.IsCancellationRequested || s_Pool.Count >= MAX_POOL_SIZE)
                {
                    source.Dispose();
                    return;
                }

                s_Pool.Push(source);
            }
        }
    }
}
