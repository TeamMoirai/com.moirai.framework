using System;
using System.Diagnostics;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 为 <see cref="SerializeReference"/> 字段或类型名字段提供实现类下拉菜单。
    /// </summary>
    /// <remarks>
    /// 引用模式（推荐）：配合 <see cref="SerializeReference"/>，字段为抽象类，选中后直接存实例并展开编辑子字段。 <br />
    /// 类型名模式：字段为 <c>string</c>，存类型全名，运行时经 <c>ReflectionUtility.ResolveImplType&lt;T&gt;</c> 创建实例，适用于接口类型。 <br />
    /// 数组 / <c>List&lt;T&gt;</c> 字段同样适用（元素为 managed reference 时）：字段行与全部子元素包在一层分组 box 里标示从属关系，<br />
    /// 行首箭头 + 整行点击收展，右侧 <c>+</c> 弹同一类型菜单新增元素；子元素以浅黑底色盒包裹、行尾 ✕ 竖条删除；<br />
    /// 非 managed reference 元素（string / 普通 PPtr）与只读集合交回 Odin 原生列表 UI；<c>Label</c> 只覆写集合根行与单字段行的标签，集合元素行不显示「字段 [n]」式自动标签。 <br />
    /// 集合模式默认禁止重复类型；仅当 <see cref="AllowDuplicates"/> 显式置为 <c>true</c> 时，新增菜单才允许再次选择已在清单中的类型。 <br />
    /// 候选实现类可标注 <see cref="ProviderDisplayAttribute"/> 提供显示元数据：<c>Title</c> 替换下拉行与选中态的类型名，<c>Description</c> 在下拉详情面板置顶优先显示。
    /// </remarks>
    /// <example>
    /// 引用模式：
    /// <code>
    /// [ProviderDropdown]
    /// [SerializeReference] private CustomHandler m_CustomHandler = new DefaultCustomHandler();
    /// </code>
    /// 类型名模式：
    /// <code>
    /// [ProviderDropdown(typeof(ICustomHelper), "Custom Helper")]
    /// [SerializeField] private string m_CustomHelperTypeName;
    /// </code>
    /// 集合模式（数组与 <c>List&lt;T&gt;</c> 同理）：
    /// <code>
    /// [ProviderDropdown]
    /// [SerializeReference] private CustomHandler[] m_CustomHandlers = { new DefaultCustomHandler() };
    /// </code>
    /// </example>
    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class ProviderDropdownAttribute : PropertyAttribute
    {
        /// <summary>要搜索的基类类型。为 null 时从字段类型自动推断（引用模式）。</summary>
        public Type BaseType { get; }

        /// <summary>可选的下拉框标签覆写。为空时从字段名自动推导。</summary>
        public string Label { get; }

        /// <summary>下拉是否显示 "(None)" 项，默认 <c>false</c>。</summary>
        /// <remarks>基类下无任何可选派生类时强制显示 "(None)"，避免空下拉。</remarks>
        public bool ShowNone { get; }

        /// <summary>集合模式下是否允许添加已在清单中的元素类型，默认 <c>false</c>。</summary>
        public bool AllowDuplicates { get; }

        /// <param name="baseType">基类类型，用于搜索所有派生类。null 时从字段类型推断。</param>
        /// <param name="label">可选的下拉框显示名称。</param>
        /// <param name="showNone">
        /// 是否显示 "(None)" 项（默认 <c>false</c>）。<c>true</c> 时显示，除非无任何可选候选类型。
        /// </param>
        /// <param name="allowDuplicates">集合模式下是否允许添加已在清单中的元素类型（默认 <c>false</c>）；<c>true</c> 时才允许重复选择，否则新增菜单过滤已在清单中的类型。</param>
        public ProviderDropdownAttribute(Type baseType = null, string label = null, bool showNone = false,
            bool allowDuplicates = false)
        {
            BaseType = baseType;
            Label = label;
            ShowNone = showNone;
            AllowDuplicates = allowDuplicates;
        }
    }
}
