using System;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 绑定作用域契约：聚合一组绑定生命周期，由窗口 Core 统一释放。
    /// </summary>
    public interface IBindingScope : IDisposable
    {
        /// <summary>获取当前活跃绑定数。</summary>
        int BindingCount { get; }

        /// <summary>获取作用域是否已释放。</summary>
        bool IsDisposed { get; }

        /// <summary>
        /// 登记一个绑定生命周期；作用域释放时统一退订。
        /// </summary>
        void Register(IDisposable binding);
    }
}
