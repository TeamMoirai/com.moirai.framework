using System;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 宿主控件适配器映射：组件类型名 → 适配器类型全名。
    /// </summary>
    /// <remarks>框架内置控件自带映射；自定义控件由宿主在生成设置里追加，避免框架代码硬编码宿主命名空间。</remarks>
    [Serializable]
    public sealed class UIBinderAdapterMapping
    {
        /// <summary>组件类型名（如 <c>UILabel_TMP</c>）。</summary>
        public string ComponentTypeName;

        /// <summary>适配器类型全名（如 <c>Game.UI.Adapters.UILabelView</c>）。</summary>
        public string AdapterTypeFullName;

        /// <summary>
        /// 构造映射。
        /// </summary>
        /// <param name="componentTypeName">组件类型名。</param>
        /// <param name="adapterTypeFullName">适配器类型全名。</param>
        public UIBinderAdapterMapping(string componentTypeName, string adapterTypeFullName)
        {
            ComponentTypeName = componentTypeName;
            AdapterTypeFullName = adapterTypeFullName;
        }
    }
}
