namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 强类型动态开窗请求；参数按值传递，不经过 object 装箱通道。
    /// </summary>
    /// <typeparam name="TArgs">开窗参数类型。</typeparam>
    public readonly struct UIOpenRequest<TArgs> where TArgs : IUIParameterSet
    {
        /// <summary>获取窗口或路由标识。</summary>
        public string WindowId { get; }

        /// <summary>获取显式后端标识；空串使用默认后端。</summary>
        public string BackendId { get; }

        /// <summary>获取开窗参数。</summary>
        public TArgs Parameters { get; }

        /// <summary>
        /// 构造强类型开窗请求。
        /// </summary>
        public UIOpenRequest(string windowId, string backendId, TArgs parameters)
        {
            WindowId = windowId;
            BackendId = backendId;
            Parameters = parameters;
        }
    }
}
