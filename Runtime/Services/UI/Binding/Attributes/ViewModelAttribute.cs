using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// ViewModel 标记特性：声明视图类对应的 ViewModel 类型，供绑定源生成器校验与生成访问器。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class ViewModelAttribute : Attribute
    {
        /// <summary>获取 ViewModel 类型。</summary>
        public Type ViewModelType { get; }

        /// <summary>
        /// 构造 ViewModel 标记特性。
        /// </summary>
        /// <param name="viewModelType">ViewModel 类型；不得为空。</param>
        public ViewModelAttribute(Type viewModelType)
        {
            if (viewModelType == null)
            {
                throw new ArgumentException("UIBIND004: ViewModel 类型不得为空。", nameof(viewModelType));
            }

            ViewModelType = viewModelType;
        }
    }
}
