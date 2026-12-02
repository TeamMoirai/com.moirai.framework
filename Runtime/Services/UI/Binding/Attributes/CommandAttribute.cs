using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 命令绑定特性：把视图控件的触发事件绑定到 ViewModel 命令；命令签名与存在性的编译期诊断由绑定源生成器覆盖。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
    public sealed class CommandAttribute : Attribute
    {
        /// <summary>获取 ViewModel 命令名。</summary>
        public string CommandName { get; }

        /// <summary>
        /// 构造命令绑定特性。
        /// </summary>
        /// <param name="commandName">ViewModel 命令名；不得为空。</param>
        public CommandAttribute(string commandName)
        {
            if (string.IsNullOrEmpty(commandName))
            {
                throw new ArgumentException("UIBIND002: 绑定命令名不得为空。", nameof(commandName));
            }

            CommandName = commandName;
        }
    }
}
