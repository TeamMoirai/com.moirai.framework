using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 集合绑定特性：把视图列表控件绑定到 ViewModel 集合；列表变更经结构化增量事件转发。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
    public sealed class CollectionBindAttribute : Attribute
    {
        /// <summary>获取 ViewModel 集合属性名。</summary>
        public string PropertyName { get; }

        /// <summary>
        /// 构造集合绑定特性。
        /// </summary>
        /// <param name="propertyName">ViewModel 集合属性名；不得为空。</param>
        public CollectionBindAttribute(string propertyName)
        {
            if (string.IsNullOrEmpty(propertyName))
            {
                throw new ArgumentException("UIBIND003: 集合绑定属性名不得为空。", nameof(propertyName));
            }

            PropertyName = propertyName;
        }
    }
}
