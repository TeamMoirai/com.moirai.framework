namespace Moirai.Atropos.UI.FairyGUI
{
    /// <summary>
    /// FairyGUI 官方运行库探测契约：判断运行库是否已安装并可用。
    /// </summary>
    /// <remarks>
    /// 生产实现经反射查询 FairyGUI 程序集（不产生对官方运行库的编译期依赖）；测试注入可控探针。
    /// </remarks>
    public interface IFairyGUIRuntimeProbe
    {
        /// <summary>获取 FairyGUI 运行库是否可用。</summary>
        bool IsAvailable { get; }
    }
}
