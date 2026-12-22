using System;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.UGUI;
using Moirai.Atropos.UI.UGUI.Binding;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// 后端驱动者配置项：可序列化的"启用哪一支后端"声明，替代旧 UI 的 <c>UIServiceHandler</c>。
    /// </summary>
    /// <remarks>
    /// 本类只声明后端标识与工厂构造，由 <see cref="UIServiceBuilder.WithSettings"/> 按 <c>UIServiceSettings.m_EnabledHandlers</c> 逐支装配。
    /// 清单为空即"没有后端被启用"，初始化当场抬错。
    /// </remarks>
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos.UI.Runtime", "Moirai.Atropos", "UIBackendHandler")]
    public abstract class UIBackendRegistration
    {
        /// <summary>获取本配置项对应的后端标识。</summary>
        public abstract string BackendId { get; }

        /// <summary>获取后端描述符（标识与能力矩阵，供装配与诊断使用，不创建后端实例）。</summary>
        public abstract IUIBackendDescriptor Descriptor { get; }

        /// <summary>
        /// 构造该后端的工厂。
        /// </summary>
        /// <returns>后端工厂；不得为空。</returns>
        public abstract IUIBackendFactory CreateFactory();

        /// <summary>
        /// 构造该后端专属的集合绑定增量落地器；默认返回 null，走 SetItemCount 水位回退。
        /// </summary>
        /// <returns>集合落地器；无专属实现时返回 null。</returns>
        public virtual Binding.ICollectionBindDispatcher CreateCollectionDispatcher() => null;
    }

    /// <summary>
    /// 启用内置 UGUI 后端的配置项。
    /// </summary>
    [Serializable]
    [ProviderDisplay(title: "UGUI 后端", description: "内置 UGUI 后端：Canvas 窗口与控件、列表、拖拽、导航、安全区及池化能力")]
    [MovedFrom(true, "Moirai.Atropos.UI.Runtime", "Moirai.Atropos", "UGUIBackendHandler")]
    public sealed class UGUIBackendRegistration : UIBackendRegistration
    {
        [Tooltip("宿主接入模式：Auto 按 UIRootBinding 的三档解析认领 UI 根（绑定 → 同名场景根 → 自建兜底）并取根下的 Canvas，OwnRoot 自带相机与画布且完全不碰 UI 根。")]
        [SerializeField] private EUIHostMode m_HostMode = EUIHostMode.Auto;

        /// <inheritdoc />
        public override string BackendId => UGUIBackendDescriptor.BACKEND_ID;

        /// <inheritdoc />
        public override IUIBackendDescriptor Descriptor => new UGUIBackendDescriptor(m_HostMode);

        /// <inheritdoc />
        public override IUIBackendFactory CreateFactory() => new UGUIBackendFactory();

        /// <inheritdoc />
        public override ICollectionBindDispatcher CreateCollectionDispatcher()
            => new UGUICollectionBindDispatcher();
    }
}
