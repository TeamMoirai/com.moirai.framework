namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档设置取数口：门面不直接引用设置类型。
    /// </summary>
    internal static class SaveSettingsPolicy
    {
        /// <summary>数据类型未显式声明序列化后端时的默认后端标识。</summary>
        internal static ushort DefaultBackend => SaveServiceSettings.DefaultBackend;

        /// <summary>截图缩略图的最长边（像素）。</summary>
        internal static int ScreenshotMaxDimension => SaveServiceSettings.ScreenshotMaxDimension;

        /// <summary>存档时是否联动截图。</summary>
        internal static bool CaptureScreenshotOnSave => SaveServiceSettings.CaptureScreenshotOnSave;
    }
}
