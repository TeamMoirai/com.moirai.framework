using System.Collections.Generic;
using System.Threading;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 可池化 CancellationTokenSource 租约：归还时只 Dispose 已取消源，活源解除计时后复用。
    /// </summary>
    /// <remarks>
    /// 移植自旧框架 <c>Internal/UICtsLease.cs</c> 的"取消是不可逆终态"语义；纯 C#，零 Unity 依赖。
    /// 主线程契约。注意：linked CTS 不可池化（token 组合在构造时固定），本池只服务独立等待/超时源。
    /// </remarks>
    public sealed class UICtsLease
    {
        private CancellationTokenSource _source;

        /// <summary>获取租约持有的取消源（惰性创建）。</summary>
        public CancellationTokenSource Source => _source ??= new CancellationTokenSource();

        /// <summary>
        /// 归还前清理：已取消源 Dispose 后置空；活源解除可能挂着的 CancelAfter 计时，避免误伤下个租户。
        /// </summary>
        public void ClearForPool()
        {
            if (_source == null)
            {
                return;
            }

            if (_source.IsCancellationRequested)
            {
                _source.Dispose();
                _source = null;
            }
            else
            {
                _source.CancelAfter(Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>
    /// 独立取消源对象池：供窗口等待/超时等短生命周期场景复用，降低稳态分配。
    /// </summary>
    public static class CtsPool
    {
        private static readonly Stack<UICtsLease> s_Pool = new Stack<UICtsLease>(16);

        /// <summary>
        /// 租出一个 CTS 租约。
        /// </summary>
        public static UICtsLease Rent() => s_Pool.Count > 0 ? s_Pool.Pop() : new UICtsLease();

        /// <summary>
        /// 归还 CTS 租约：先清理再入池；空租约忽略。
        /// </summary>
        /// <param name="lease">待归还租约。</param>
        public static void Return(UICtsLease lease)
        {
            if (lease == null)
            {
                return;
            }

            lease.ClearForPool();
            s_Pool.Push(lease);
        }

        /// <summary>
        /// 清空对象池，仅供测试隔离使用。
        /// </summary>
        public static void ResetForTests() => s_Pool.Clear();
    }
}
