using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 公开后端注册目录：第三方后端经公开 API 自注册；能力校验与解析只读查询，不创建后端实例。
    /// </summary>
    public static class UIBackendCatalog
    {
        private static readonly Dictionary<string, UIBackendCatalogEntry> s_Entries =
            new Dictionary<string, UIBackendCatalogEntry>(StringComparer.Ordinal);

        /// <summary>登记顺序快照：同优先级按登记先后稳定排序。</summary>
        private static readonly List<string> s_Order = new List<string>(4);

        /// <summary>获取当前登记条目数。</summary>
        public static int RegisteredCount => s_Entries.Count;

        /// <summary>
        /// 判断后端是否具备全部必需能力。
        /// </summary>
        /// <param name="actual">后端实际能力矩阵。</param>
        /// <param name="required">请求必需能力矩阵。</param>
        /// <returns>实际能力覆盖全部必需能力时为真。</returns>
        public static bool HasCapabilities(EUIBackendCapability actual, EUIBackendCapability required)
        {
            return (actual & required) == required;
        }

        /// <summary>
        /// 登记后端描述符与工厂；重复标识、空标识或空成员抛出 <see cref="UIException"/>。
        /// </summary>
        /// <param name="backendId">后端标识。</param>
        /// <param name="descriptor">后端描述符。</param>
        /// <param name="factory">后端工厂。</param>
        public static void Register(string backendId, IUIBackendDescriptor descriptor, IUIBackendFactory factory)
        {
            if (string.IsNullOrEmpty(backendId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "UIBACKEND: 后端标识为空，无法登记。");
            }

            if (descriptor == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest, $"UIBACKEND: 后端 '{backendId}' 的描述符为空，无法登记。");
            }

            if (factory == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest, $"UIBACKEND: 后端 '{backendId}' 的工厂为空，无法登记。");
            }

            if (s_Entries.ContainsKey(backendId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, $"UIBACKEND: 后端 '{backendId}' 已登记，禁止重复登记。");
            }

            s_Entries.Add(backendId, new UIBackendCatalogEntry(descriptor, factory));
            s_Order.Add(backendId);
        }

        /// <summary>
        /// 按标识查询后端描述符与工厂。
        /// </summary>
        /// <param name="backendId">后端标识。</param>
        /// <param name="descriptor">命中的后端描述符；未命中为空。</param>
        /// <param name="factory">命中的后端工厂；未命中为空。</param>
        /// <returns>已登记时为真。</returns>
        public static bool TryGet(string backendId, out IUIBackendDescriptor descriptor, out IUIBackendFactory factory)
        {
            if (!string.IsNullOrEmpty(backendId) && s_Entries.TryGetValue(backendId, out var entry))
            {
                descriptor = entry.Descriptor;
                factory = entry.Factory;
                return true;
            }

            descriptor = null;
            factory = null;
            return false;
        }

        /// <summary>
        /// 按初始化优先级升序导出登记快照（同优先级保持登记先后），供组合根装配使用；不创建后端实例。
        /// </summary>
        /// <remarks>
        /// 使用稳定插入排序，避免 LINQ/闭包分配；结果写调用方提供的列表，目录本身顺序不被改变。
        /// </remarks>
        /// <param name="output">输出列表，将被清空后填充。</param>
        /// <returns>写入的条目数。</returns>
        public static int ExportOrderedRegistrations(List<UIBackendRegistration> output)
        {
            if (output == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "UIBACKEND: 快照输出列表为空。");
            }

            output.Clear();
            for (var i = 0; i < s_Order.Count; i++)
            {
                var backendId = s_Order[i];
                if (!s_Entries.TryGetValue(backendId, out var entry))
                {
                    continue;
                }

                var registration = new UIBackendRegistration(backendId, entry.Descriptor, entry.Factory);
                var insertAt = output.Count;
                while (insertAt > 0
                    && output[insertAt - 1].Descriptor.InitializePriority > registration.Descriptor.InitializePriority)
                {
                    insertAt--;
                }

                output.Insert(insertAt, registration);
            }

            return output.Count;
        }

        /// <summary>
        /// 清空登记目录，仅供测试隔离使用。
        /// </summary>
        public static void ResetForTests()
        {
            s_Entries.Clear();
            s_Order.Clear();
        }

        /// <summary>
        /// 登记快照：标识、描述符与工厂的只读三元组。
        /// </summary>
        public readonly struct UIBackendRegistration
        {
            /// <summary>后端标识。</summary>
            public readonly string Id;

            /// <summary>后端描述符。</summary>
            public readonly IUIBackendDescriptor Descriptor;

            /// <summary>后端工厂。</summary>
            public readonly IUIBackendFactory Factory;

            /// <summary>
            /// 构造登记快照。
            /// </summary>
            public UIBackendRegistration(string id, IUIBackendDescriptor descriptor, IUIBackendFactory factory)
            {
                Id = id;
                Descriptor = descriptor;
                Factory = factory;
            }
        }

        /// <summary>
        /// 登记目录的条目。
        /// </summary>
        private readonly struct UIBackendCatalogEntry
        {
            /// <summary>后端描述符。</summary>
            public readonly IUIBackendDescriptor Descriptor;

            /// <summary>后端工厂。</summary>
            public readonly IUIBackendFactory Factory;

            /// <summary>
            /// 构造登记条目。
            /// </summary>
            /// <param name="descriptor">后端描述符。</param>
            /// <param name="factory">后端工厂。</param>
            public UIBackendCatalogEntry(IUIBackendDescriptor descriptor, IUIBackendFactory factory)
            {
                Descriptor = descriptor;
                Factory = factory;
            }
        }
    }
}
