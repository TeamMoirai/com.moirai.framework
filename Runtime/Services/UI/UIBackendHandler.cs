using System;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// 后端驱动者配置项：可序列化的"启用哪一支后端"声明，替代旧 UI 的 <c>UIServiceHandler</c>。
    /// </summary>
    /// <remarks>
    /// 旧 handler 继承 <c>ServiceBase</c> 并依赖静态门面，删除旧 UI 后不可复用；本类只声明后端标识与工厂构造，
    /// 由 <see cref="UIServiceBuilder.WithSettings"/> 按 <c>UIServiceSettings.m_EnabledHandlers</c> 逐支装配。
    /// 与旧语义一致：清单为空即"没有后端被启用"，初始化当场抬错。
    /// </remarks>
    [Serializable]
    public abstract class UIBackendHandler
    {
        /// <summary>获取本配置项对应的后端标识。</summary>
        public abstract string BackendId { get; }

        /// <summary>获取后端描述符（登记公开目录用，不创建后端实例）。</summary>
        public abstract IUIBackendDescriptor Descriptor { get; }

        /// <summary>构造该后端的工厂。</summary>
        /// <returns>后端工厂；不得为空。</returns>
        public abstract IUIBackendFactory CreateFactory();
    }

    /// <summary>启用内置 UGUI 后端的配置项。</summary>
    [Serializable]
    public sealed class UGUIBackendHandler : UIBackendHandler
    {
        /// <inheritdoc />
        public override string BackendId => UGUIBackendDescriptor.BACKEND_ID;

        /// <inheritdoc />
        public override IUIBackendDescriptor Descriptor => new UGUIBackendDescriptor();

        /// <inheritdoc />
        public override IUIBackendFactory CreateFactory() => new UGUIBackendFactory();
    }

    /// <summary>
    /// 按公开登记目录中的后端标识启用后端：第三方后端无需新增 handler 子类即可进入启用清单。
    /// </summary>
    [Serializable]
    public sealed class CatalogBackendHandler : UIBackendHandler
    {
        [SerializeField] private string m_BackendId = string.Empty;

        /// <summary>构造空标识的目录后端配置项（供 Unity 序列化）。</summary>
        public CatalogBackendHandler()
        {
        }

        /// <summary>构造目录后端配置项。</summary>
        /// <param name="backendId">后端标识。</param>
        public CatalogBackendHandler(string backendId)
        {
            m_BackendId = backendId;
        }

        /// <inheritdoc />
        public override string BackendId => m_BackendId;

        /// <inheritdoc />
        public override IUIBackendDescriptor Descriptor
        {
            get
            {
                if (!UIBackendCatalog.TryGet(m_BackendId, out var descriptor, out _))
                {
                    throw new UIException(EUIErrorCode.BackendUnavailable,
                        $"UISERVICE: 启用清单中的后端 '{m_BackendId}' 未在 UIBackendCatalog 登记。");
                }

                return descriptor;
            }
        }

        /// <inheritdoc />
        public override IUIBackendFactory CreateFactory()
        {
            if (!UIBackendCatalog.TryGet(m_BackendId, out _, out var factory))
            {
                throw new UIException(EUIErrorCode.BackendUnavailable,
                    $"UISERVICE: 启用清单中的后端 '{m_BackendId}' 未在 UIBackendCatalog 登记。");
            }

            return factory;
        }
    }
}
