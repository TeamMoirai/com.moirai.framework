namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 保存开窗操作的选项。
    /// </summary>
    public readonly struct UIOpenOptions
    {
        /// <summary>获取显式后端标识；空串表示按注册优先级选择默认后端。</summary>
        public string BackendId { get; }

        /// <summary>
        /// 构造开窗选项。
        /// </summary>
        /// <param name="backendId">显式后端标识。</param>
        public UIOpenOptions(string backendId = null)
        {
            BackendId = backendId;
        }
    }
}
