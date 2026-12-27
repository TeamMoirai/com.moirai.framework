#if UNITY_EDITOR
namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化编辑器预览缓存状态（非播放态 Inspector / Scene 专用）。
    /// </summary>
    /// <remarks>门面不持有业务静态字段，状态集中在门面外的域内容器；播放态恒不使用。</remarks>
    internal static class LocalizationPreviewState
    {
        // 预览用全语言列的存储；语言变了就重取
        internal static LocalizationTextStore s_PreviewStore;

        // 缓存键 = 当时的编辑器语言
        internal static string s_PreviewLanguageSetting;

        // 预览数据取不到时只认一次，Inspector 每帧重绘不能每帧刷一条 Error
        internal static bool s_PreviewFailed;

        // 本方法挂在 projectChanged 上，而它读设置（Instance → 缺资产时创建 → 再派发 projectChanged）。
        // 重入时只丢本地缓存、不再回头读写设置，切断这条同步自递归。
        internal static bool s_IsInvalidating;
    }
}
#endif
