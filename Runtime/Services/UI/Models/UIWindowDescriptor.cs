namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 保存窗口注册时解析好的层级、资源、模态与缓存元数据。
    /// </summary>
    public readonly struct UIWindowDescriptor
    {
        /// <summary>窗口层级。</summary>
        public readonly int WindowLayer;

        /// <summary>是否从内置资源装载。</summary>
        public readonly bool FromResources;

        /// <summary>是否为全屏窗口。</summary>
        public readonly bool FullScreen;

        /// <summary>模态档原值。</summary>
        public readonly byte Modal;

        /// <summary>隐藏后转关闭的秒数；不大于零时隐藏即关。</summary>
        public readonly int HideTimeToClose;

        /// <summary>停放销毁秒数；零表示不缓存，正数表示延时销毁，负数表示永久停放。</summary>
        public readonly float CacheTimeToDestroy;

        /// <summary>
        /// 构造窗口描述符。
        /// </summary>
        /// <param name="windowLayer">窗口层级。</param>
        /// <param name="fromResources">是否从内置资源装载。</param>
        /// <param name="fullScreen">是否为全屏窗口。</param>
        /// <param name="modal">模态档原值。</param>
        /// <param name="hideTimeToClose">隐藏后转关闭的秒数。</param>
        /// <param name="cacheTimeToDestroy">停放销毁秒数。</param>
        public UIWindowDescriptor(int windowLayer, bool fromResources, bool fullScreen,
            byte modal, int hideTimeToClose, float cacheTimeToDestroy)
        {
            WindowLayer = windowLayer;
            FromResources = fromResources;
            FullScreen = fullScreen;
            Modal = modal;
            HideTimeToClose = hideTimeToClose;
            CacheTimeToDestroy = cacheTimeToDestroy;
        }
    }
}
