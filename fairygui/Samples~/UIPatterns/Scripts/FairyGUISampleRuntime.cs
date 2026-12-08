using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// 示例运行时桥：让示例窗口按句柄关闭自身，而不依赖宿主工程的全局 UI 服务。
    /// </summary>
    public static class FairyGUISampleRuntime
    {
        /// <summary>获取或设置示例引导器创建的本地 UI 服务。</summary>
        public static IUIService Service { get; internal set; }

        /// <summary>
        /// 按句柄关闭示例窗口。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        public static void Close(UIWindowHandle handle)
        {
            Service?.CloseAsync(handle).Forget();
        }
    }
}
