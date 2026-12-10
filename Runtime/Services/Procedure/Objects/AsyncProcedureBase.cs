using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Procedure
{
    /// <summary>
    /// 异步流程基类：进入时启动 <see cref="RunAsync"/>，离开（切换或销毁）时取消。
    /// </summary>
    /// <remarks>
    /// <para>替代「OnEnter 起协程 + OnUpdate 轮询完成旗标」的写法：所有 IO 走 <c>UniTask</c>，所有 await 携带
    /// <see cref="LifetimeToken"/>，流程被切走时在途操作被取消，续体不会在旧流程上继续推进状态机。</para>
    /// <para>切换约定：<see cref="RunAsync"/> 结束时用 <see cref="TryChangeState{T}"/> 推进——它先查令牌，避免
    /// 「已取消的流程仍然切到下一步」。直接调 <c>ChangeState</c> 会把取消后的续体也接上，属使用错误。</para>
    /// <para>重试约定：<see cref="RetryAsync{T}(Func{CancellationToken, UniTask{T}}, CancellationToken)"/> 按
    /// <see cref="MaxRetryCount"/> / <see cref="RetryIntervalSeconds"/> 重试，用尽后记 Error 并停在当前步
    /// （不抛异常、不自杀进程）：启动失败停在可见步骤，比黑屏或崩溃更容易定位，也允许外部改配置后重试。</para>
    /// </remarks>
    public abstract class AsyncProcedureBase : ProcedureBase
    {
        private CancellationTokenSource _cts;

        /// <summary>是否处于「已进入且未离开」状态（离开后为 false，续体据此放弃后续推进）。</summary>
        protected bool IsRunning { get; private set; }

        /// <summary>本流程的取消令牌：离开流程即取消。</summary>
        /// <remarks>
        /// 仅在 <see cref="RunAsync"/> 与其派生调用链内有效。流程未进入时为 <c>default</c>（永不可取消）——
        /// 在 <see cref="RunAsync"/> 之外等待该令牌没有意义。
        /// </remarks>
        protected CancellationToken LifetimeToken => _cts?.Token ?? CancellationToken.None;

        /// <summary>单步操作的最大重试次数（不含首次尝试）。默认 3 次，派生类按步骤重要性覆写。</summary>
        protected virtual int MaxRetryCount => 3;

        /// <summary>重试间隔（秒，真实时间）。默认 3 秒。</summary>
        protected virtual float RetryIntervalSeconds => 3f;

        #region 生命周期 [LIFECYCLE]

        /// <inheritdoc />
        protected internal sealed override void OnEnter()
        {
            _cts = new CancellationTokenSource();
            IsRunning = true;
            RunAsync(_cts.Token).Forget(LogUnhandledException);
        }

        /// <inheritdoc />
        protected internal sealed override void OnLeave(bool isShutdown)
        {
            Stop();
        }

        /// <inheritdoc />
        protected internal sealed override void OnDestroy()
        {
            Stop();
        }

        /// <summary>
        /// 流程主体：进入时启动，离开时经 <see cref="LifetimeToken"/> 取消。
        /// </summary>
        /// <param name="cancellationToken">与 <see cref="LifetimeToken"/> 同一个令牌。</param>
        protected abstract UniTask RunAsync(CancellationToken cancellationToken);

        private void Stop()
        {
            IsRunning = false;

            CancellationTokenSource cts = _cts;
            _cts = null;
            if (cts == null)
            {
                return;
            }

            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Stop 幂等：OnLeave 与 OnDestroy 会各调一次，重复离开不再触发取消
            }
            // 不在此处 Dispose：RunAsync 的续体仍持有本 CTS 的 Token，立即释放会让
            // 已取消续体再次注册回调时抛 ObjectDisposedException；交给 GC 在续体结束后回收。
        }

        private static void LogUnhandledException(Exception exception)
        {
            // 取消是正常离开路径，不是异常
            if (exception is OperationCanceledException)
            {
                return;
            }

            LogUtility.Error("AsyncProcedure threw an unhandled exception: {0}", exception);
        }

        #endregion

#if UNITY_INCLUDE_TESTS
        // 测试接缝：生命周期由容器驱动，测试需要不经容器直接驱动以验证令牌/续体语义
        internal void EnterForTests() => OnEnter();
        internal void LeaveForTests(bool isShutdown) => OnLeave(isShutdown);
#endif

        #region 推进与重试 [ADVANCE & RETRY]

        /// <summary>
        /// 切换到下一流程；流程已离开或令牌已取消时不切并返回 <c>false</c>。
        /// </summary>
        /// <typeparam name="T">目标流程类型。</typeparam>
        /// <param name="cancellationToken">本流程的 <see cref="LifetimeToken"/>。</param>
        /// <returns>是否已发起切换。</returns>
        protected bool TryChangeState<T>(CancellationToken cancellationToken) where T : ProcedureBase
        {
            if (!IsRunning || cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            ChangeState<T>();
            return true;
        }

        /// <summary>
        /// 执行单步操作，失败按 <see cref="MaxRetryCount"/> / <see cref="RetryIntervalSeconds"/> 重试；用尽后停在当前步。
        /// </summary>
        /// <param name="attempt">待执行的操作。</param>
        /// <param name="cancellationToken">本流程的 <see cref="LifetimeToken"/>。</param>
        protected async UniTask RetryAsync(Func<CancellationToken, UniTask> attempt, CancellationToken cancellationToken)
        {
            await RetryAsync(async ct =>
            {
                await attempt(ct);
                return true;
            }, cancellationToken);
        }

        /// <summary>
        /// 执行单步操作并返回结果，失败重试；用尽后记 Error 并停在当前步（等待外部重试或人工介入）。
        /// </summary>
        /// <typeparam name="T">操作结果类型。</typeparam>
        /// <param name="attempt">待执行的操作。</param>
        /// <param name="cancellationToken">本流程的 <see cref="LifetimeToken"/>。</param>
        /// <returns>操作结果；重试用尽时永不返回（流程停在当前步）。</returns>
        protected async UniTask<T> RetryAsync<T>(Func<CancellationToken, UniTask<T>> attempt, CancellationToken cancellationToken)
        {
            for (var retryCount = 0;; retryCount++)
            {
                try
                {
                    return await attempt(cancellationToken);
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        // 离开流程时取消：按取消语义退出，不当作失败重试
                        return await UniTask.Never<T>(cancellationToken);
                    }

                    if (retryCount >= MaxRetryCount)
                    {
                        LogUtility.Error(
                            "[{0}] {1} 连续失败 {2} 次，已停止在当前步骤。最后一次错误：{3}",
                            GetType().Name, nameof(RetryAsync), MaxRetryCount, exception);

                        // 停在本步直到流程被切走（或外部重新发起）：不抛异常，避免把可恢复的启动失败升级为崩溃
                        return await UniTask.Never<T>(cancellationToken);
                    }

                    LogUtility.Warning(
                        "[{0}] {1} 第 {2}/{3} 次重试，{4} 秒后继续：{5}",
                        GetType().Name, nameof(RetryAsync), retryCount + 1, MaxRetryCount, RetryIntervalSeconds,
                        exception.Message);

                    await UniTask.Delay(TimeSpan.FromSeconds(RetryIntervalSeconds), DelayType.Realtime,
                        cancellationToken: cancellationToken);
                }
            }
        }

        #endregion
    }
}
