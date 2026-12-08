namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 后端描述符的默认实现；各后端可派生补充自身元数据。
    /// </summary>
    public class UIBackendDescriptor : IUIBackendDescriptor
    {
        /// <inheritdoc />
        public string Id { get; }

        /// <inheritdoc />
        public string DisplayName { get; }

        /// <inheritdoc />
        public EUIBackendCapability Capabilities { get; }

        /// <inheritdoc />
        public int InitializePriority { get; }

        /// <inheritdoc />
        public int ShutdownPriority { get; }

        /// <inheritdoc />
        public EUIHostMode HostMode { get; }

        /// <summary>
        /// 构造后端描述符（宿主模式默认 <see cref="EUIHostMode.OwnRoot"/>）。
        /// </summary>
        /// <param name="id">后端标识。</param>
        /// <param name="displayName">后端展示名。</param>
        /// <param name="capabilities">后端能力矩阵。</param>
        /// <param name="initializePriority">初始化优先级，数值小的先初始化。</param>
        /// <param name="shutdownPriority">关停优先级，数值小的先关停。</param>
        public UIBackendDescriptor(string id, string displayName,
            EUIBackendCapability capabilities, int initializePriority, int shutdownPriority)
            : this(id, displayName, capabilities, initializePriority, shutdownPriority, EUIHostMode.OwnRoot)
        {
        }

        /// <summary>
        /// 构造后端描述符。
        /// </summary>
        /// <param name="id">后端标识。</param>
        /// <param name="displayName">后端展示名。</param>
        /// <param name="capabilities">后端能力矩阵。</param>
        /// <param name="initializePriority">初始化优先级，数值小的先初始化。</param>
        /// <param name="shutdownPriority">关停优先级，数值小的先关停。</param>
        /// <param name="hostMode">宿主接入模式。</param>
        public UIBackendDescriptor(string id, string displayName,
            EUIBackendCapability capabilities, int initializePriority, int shutdownPriority,
            EUIHostMode hostMode)
        {
            Id = id;
            DisplayName = displayName;
            Capabilities = capabilities;
            InitializePriority = initializePriority;
            ShutdownPriority = shutdownPriority;
            HostMode = hostMode;
        }
    }
}
