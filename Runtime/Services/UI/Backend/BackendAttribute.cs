using System;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 标记后端实现的后端标识，供源生成模块初始化器登记公开目录。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class BackendAttribute : Attribute
    {
        /// <summary>获取后端标识。</summary>
        public string BackendId { get; }

        /// <summary>
        /// 构造后端标记特性。
        /// </summary>
        /// <param name="backendId">后端标识。</param>
        public BackendAttribute(string backendId)
        {
            BackendId = backendId;
        }
    }
}
