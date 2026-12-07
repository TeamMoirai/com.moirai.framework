using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// ViewModel 基类：激活/停用/释放三段生命周期，派生按需覆写钩子。
    /// </summary>
    /// <remarks>
    /// 窗口停放时 ViewModel 停用保留，窗口销毁或路由历史截断时销毁；释放先停用，Dispose 幂等。
    /// </remarks>
    public abstract class ViewModelBase : IDisposable
    {
        /// <summary>获取是否已激活。</summary>
        public bool IsActivated { get; private set; }

        /// <summary>获取是否已释放。</summary>
        public bool IsDisposed { get; private set; }

        /// <summary>
        /// 激活：幂等，重复调用不重复回调。
        /// </summary>
        public void Activate()
        {
            if (IsDisposed || IsActivated)
            {
                return;
            }

            IsActivated = true;
            OnActivated();
        }

        /// <summary>
        /// 停用：幂等，未激活时为空操作。
        /// </summary>
        public void Deactivate()
        {
            if (!IsActivated)
            {
                return;
            }

            IsActivated = false;
            OnDeactivated();
        }

        /// <summary>
        /// 释放：先停用，幂等；释放后激活/停用为空操作。
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;
            Deactivate();
            OnDisposed();
        }

        /// <summary>
        /// 激活钩子。
        /// </summary>
        protected virtual void OnActivated()
        {
        }

        /// <summary>
        /// 停用钩子。
        /// </summary>
        protected virtual void OnDeactivated()
        {
        }

        /// <summary>
        /// 释放钩子。
        /// </summary>
        protected virtual void OnDisposed()
        {
        }
    }
}
