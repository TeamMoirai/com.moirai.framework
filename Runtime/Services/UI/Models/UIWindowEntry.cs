using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 窗口栈条目：窗口实例与其入栈时的模态档快照成对，并承载在途开窗/关窗的操作状态。
    /// </summary>
    /// <remarks>
    /// 在途开窗：每个请求（含首个）都是独立等待者，各自持有完成源；最后一个等待者离开时取消共享装载令牌， <br />
    /// 单个等待者取消只放弃自己的等待并返回 Cancelled，不影响其他等待者。 <br />
    /// 装载中被请求关闭先取消共享装载，再由装载驱动在安全点清理并完成 <see cref="CloseCompletion"/>。
    /// </remarks>
    public sealed class UIWindowEntry
    {
        /// <summary>窗口实例。</summary>
        public UIWindow Window { get; private set; }

        /// <summary>入栈时的模态档快照。</summary>
        public bool IsModal { get; private set; }

        /// <summary>在途开窗等待者（含首个请求）；为空表示无在途开窗。</summary>
        private List<UIWindowOpenWaiter> _openWaiters;

        /// <summary>共享装载取消源租约；全部等待者离开时取消。</summary>
        internal UICtsLease OpenLoadLease { get; private set; }

        /// <summary>装载期间收到的关闭请求；装载驱动在安全点据此清理且不显示。</summary>
        internal bool CloseRequested { get; private set; }

        /// <summary>在途关窗完成源；非空表示关闭已提交、尚未终止。</summary>
        internal UniTaskCompletionSource CloseCompletion { get; private set; }

        /// <summary>是否已提交关闭（同步关窗路径可不创建完成源）。</summary>
        private bool _isClosing;

        /// <summary>获取窗口是否正在装载/开启。</summary>
        internal bool IsOpening => _openWaiters != null;

        /// <summary>获取窗口是否已提交关闭、尚未终止。</summary>
        internal bool IsClosing => _isClosing;

        /// <summary>
        /// 构造栈条目。
        /// </summary>
        /// <param name="window">窗口实例。</param>
        /// <param name="isModal">入栈时的模态档。</param>
        public UIWindowEntry(UIWindow window, bool isModal)
        {
            Window = window;
            IsModal = isModal;
        }

        /// <summary>
        /// 复用到重新压栈的窗口：清理上一轮开窗/关窗状态。
        /// </summary>
        /// <param name="window">窗口实例。</param>
        /// <param name="isModal">入栈模态档。</param>
        internal void Reset(UIWindow window, bool isModal)
        {
            Window = window;
            IsModal = isModal;
            _openWaiters = null;
            OpenLoadLease = null;
            CloseRequested = false;
            CloseCompletion = null;
            _isClosing = false;
        }

        /// <summary>
        /// 开始一次在途开窗：创建等待者列表与共享装载令牌。
        /// </summary>
        internal void BeginOpen()
        {
            _openWaiters = new List<UIWindowOpenWaiter>(2);
            OpenLoadLease = CtsPool.Rent();
        }

        /// <summary>获取共享装载取消令牌。</summary>
        internal CancellationToken OpenLoadToken => OpenLoadLease.Source.Token;

        /// <summary>
        /// 取消在途共享装载：关窗或装载超时接管时调用，幂等。
        /// </summary>
        internal void CancelOpenLoad()
        {
            OpenLoadLease?.Source.Cancel();
        }

        /// <summary>
        /// 登记一个新的等待者。
        /// </summary>
        /// <returns>等待者凭证；离开时必须调用 <see cref="UIWindowOpenWaiter.Leave"/>。</returns>
        internal UIWindowOpenWaiter JoinOpenWaiter()
        {
            var waiter = new UIWindowOpenWaiter(this);
            _openWaiters.Add(waiter);
            return waiter;
        }

        /// <summary>
        /// 一个等待者离开；最后一个离开时取消共享装载。
        /// </summary>
        /// <param name="waiter">离开的等待者。</param>
        internal void RemoveOpenWaiter(UIWindowOpenWaiter waiter)
        {
            if (_openWaiters == null)
            {
                return;
            }

            _openWaiters.Remove(waiter);
            if (_openWaiters.Count == 0 && OpenLoadLease != null)
            {
                OpenLoadLease.Source.Cancel();
            }
        }

        /// <summary>
        /// 结算在途开窗：唤醒仍在等待的全部等待者并归还装载令牌。
        /// </summary>
        /// <param name="result">最终开窗结果。</param>
        internal void EndOpen(UIOpenResult result)
        {
            var waiters = _openWaiters;
            _openWaiters = null;
            CtsPool.Return(OpenLoadLease);
            OpenLoadLease = null;
            if (waiters != null)
            {
                for (var i = 0; i < waiters.Count; i++)
                {
                    waiters[i].Succeed(result);
                }
            }
        }

        /// <summary>
        /// 登记关闭请求并返回共享的关窗完成源。
        /// </summary>
        /// <returns>关窗完成源；终止时完成。</returns>
        internal UniTaskCompletionSource RequestClose()
        {
            CloseRequested = true;
            _isClosing = true;
            return CloseCompletion ??= new UniTaskCompletionSource();
        }

        /// <summary>标记同步关窗（无异步终止，不创建完成源）。</summary>
        internal void BeginClose()
        {
            CloseRequested = true;
            _isClosing = true;
        }

        /// <summary>
        /// 结算关窗：清空在途标记并唤醒全部等待者。
        /// </summary>
        internal void CompleteClose()
        {
            CloseRequested = false;
            _isClosing = false;
            var completion = CloseCompletion;
            CloseCompletion = null;
            completion?.TrySetResult();
        }
    }

    /// <summary>
    /// 在途开窗等待者凭证：持有独立完成源，离开幂等，重复离开不重复移除。
    /// </summary>
    internal sealed class UIWindowOpenWaiter
    {
        private UIWindowEntry _entry;
        private int _left;

        /// <summary>本等待者的完成源；装载结算时投递最终结果。</summary>
        internal UniTaskCompletionSource<UIOpenResult> Completion { get; } =
            new UniTaskCompletionSource<UIOpenResult>();

        /// <summary>
        /// 构造等待者凭证。
        /// </summary>
        /// <param name="entry">所属栈条目。</param>
        public UIWindowOpenWaiter(UIWindowEntry entry)
        {
            _entry = entry;
        }

        /// <summary>
        /// 离开等待（调用方取消或结算后清理）；首个调用移除登记，后续调用为空操作。
        /// </summary>
        public void Leave()
        {
            var entry = Interlocked.Exchange(ref _entry, null);
            if (entry != null && Interlocked.Exchange(ref _left, 1) == 0)
            {
                entry.RemoveOpenWaiter(this);
            }
        }

        /// <summary>
        /// 投递最终结果（仅由条目结算调用）。
        /// </summary>
        /// <param name="result">最终开窗结果。</param>
        internal void Succeed(UIOpenResult result)
        {
            Completion.TrySetResult(result);
        }
    }
}
