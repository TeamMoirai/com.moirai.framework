using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 交互租约：记录当前压制持有者；模态入栈取得租约，只有持有者能释放。
    /// </summary>
    /// <remarks>
    /// 线程契约：持有与释放都在主线程（与窗口栈同线程）。
    /// </remarks>
    public sealed class UIInteractionLease
    {
        /// <summary>当前租约持有者；无持有者时为无效句柄。</summary>
        public UIWindowHandle CurrentHolder { get; private set; }

        /// <summary>获取当前持有者是否为模态压制。</summary>
        public bool HasModalHolder { get; private set; }

        /// <summary>
        /// 登记一次交互取得：模态总是取得并取代持有者；非模态只在空闲或已持有时记录。
        /// </summary>
        /// <param name="handle">取得者句柄。</param>
        /// <param name="isModal">是否模态压制。</param>
        public void Acquire(UIWindowHandle handle, bool isModal)
        {
            if (!isModal && CurrentHolder.IsValid && !IsHeldBy(handle))
            {
                // 非模态不抢占在持的模态压制位。
                return;
            }

            CurrentHolder = handle;
            HasModalHolder = isModal;
        }

        /// <summary>
        /// 释放租约；只有持有者能释放，非持有者的释放被拒绝。
        /// </summary>
        /// <param name="handle">释放者句柄。</param>
        /// <returns>释放成功时为真。</returns>
        public bool Release(UIWindowHandle handle)
        {
            if (!IsHeldBy(handle))
            {
                return false;
            }

            CurrentHolder = default;
            HasModalHolder = false;
            return true;
        }

        /// <summary>
        /// 判断租约是否由指定句柄持有。
        /// </summary>
        /// <param name="handle">待判定句柄。</param>
        /// <returns>持有中为真。</returns>
        public bool IsHeldBy(UIWindowHandle handle)
        {
            return CurrentHolder.IsValid && CurrentHolder.Equals(handle);
        }

        /// <summary>
        /// 清空租约，仅供测试隔离使用。
        /// </summary>
        public void ResetForTests()
        {
            CurrentHolder = default;
            HasModalHolder = false;
        }
    }
}
