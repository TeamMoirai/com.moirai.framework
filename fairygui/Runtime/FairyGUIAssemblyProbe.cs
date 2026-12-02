using System;
using System.Linq;

namespace Moirai.Atropos.UI.FairyGUI
{
    /// <summary>
    /// 生产探测实现：经反射查询 FairyGUI 官方程序集是否已加载。
    /// </summary>
    /// <remarks>
    /// 结果按调用缓存（后端持缓存，不进每帧路径）；本探针自身无状态、无编译期依赖。
    /// </remarks>
    public sealed class FairyGUIAssemblyProbe : IFairyGUIRuntimeProbe
    {
        /// <summary>官方运行库程序集名。</summary>
        public const string FAIRYGUI_ASSEMBLY_NAME = "FairyGUI";

        /// <summary>探测缓存：null 未探测、true/false 已探测。</summary>
        private bool? _cached;

        /// <inheritdoc />
        public bool IsAvailable
        {
            get
            {
                if (_cached.HasValue)
                {
                    return _cached.Value;
                }

                _cached = AppDomain.CurrentDomain.GetAssemblies()
                    .Any(assembly => string.Equals(assembly.GetName().Name, FAIRYGUI_ASSEMBLY_NAME, StringComparison.Ordinal));
                return _cached.Value;
            }
        }
    }
}
