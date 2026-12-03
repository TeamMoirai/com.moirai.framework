namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 后端宿主模式：决定后端如何接入合成空间（相机/Canvas/EventSystem 的归属）。
    /// </summary>
    /// <remarks>
    /// 多后端共存时必须只有一支后端拥有清屏相机；其余后端要么挂到合成根（<see cref="SharedRoot"/>），
    /// 要么只叠渲染不参与拾取（<see cref="Overlay"/>）。<br />
    /// <see cref="Auto"/> 以场景根为准：存在 <c>UGUIRootBinding</c> 时认领其画布，缺失时回退 <see cref="OwnRoot"/>。
    /// </remarks>
    // ReSharper disable once InconsistentNaming
    public enum EUIHostMode : byte
    {
        /// <summary>自带相机与 Canvas 根；首支 OwnRoot 后端自动升格为合成根。</summary>
        OwnRoot = 0,

        /// <summary>不自建相机，视图根挂到合成根的 Canvas 下（嵌套 Canvas + overrideSorting）。</summary>
        SharedRoot = 1,

        /// <summary>只叠渲染、不参与拾取、不受模态压制（特效 UI、调试叠层）。</summary>
        Overlay = 2,

        /// <summary>场景优先：认领 UGUIRootBinding 的 Canvas 与相机；场景根缺失时回退 OwnRoot。</summary>
        Auto = 3,
    }

    /// <summary>
    /// 声明后端的公开标识、展示名、能力矩阵与装配优先级。
    /// </summary>
    public interface IUIBackendDescriptor
    {
        /// <summary>获取后端标识。</summary>
        string Id { get; }

        /// <summary>获取后端展示名。</summary>
        string DisplayName { get; }

        /// <summary>获取后端能力矩阵。</summary>
        EUIBackendCapability Capabilities { get; }

        /// <summary>获取后端初始化优先级，数值小的先初始化。</summary>
        int InitializePriority { get; }

        /// <summary>获取后端关停优先级，数值小的先关停。</summary>
        int ShutdownPriority { get; }

        /// <summary>获取宿主接入模式：决定后端如何接入合成空间（相机/Canvas/EventSystem 归属）。</summary>
        EUIHostMode HostMode { get; }
    }
}
