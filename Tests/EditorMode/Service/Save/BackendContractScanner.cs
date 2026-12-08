using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.UI.Runtime;
using UnityEditor;
using UnityEngine;

namespace Service.Save
{
    /// <summary>
    /// 后端契约套件的实现扫描器：<see cref="TypeCache"/> 遍历框架程序集内的后端实现，逐实现参数化契约用例。
    /// </summary>
    /// <remarks>
    /// 只收 <c>Moirai.</c> 命名空间的 public 具体类（内建 + 已编译进工程的外置后端）；测试桩命名空间（<c>Service.</c>）与抽象类排除。 <br />
    /// 插件后端接入方式：实现契约接口并落在框架可见程序集即可被本扫描器收入，无需改测试；工厂形态的后端在各自套件以工厂委托登记。
    /// </remarks>
    internal static class BackendContractScanner
    {
        /// <summary>
        /// 扫描 ISaveSerializer 全部内建/插件实现（每实现一实例）。
        /// </summary>
        internal static List<ISaveSerializer> ScanSerializers()
        {
            var result = new List<ISaveSerializer>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<ISaveSerializer>())
            {
                if (!Include(type))
                {
                    continue;
                }

                result.Add((ISaveSerializer)Activator.CreateInstance(type));
            }

            return result;
        }

        /// <summary>
        /// 扫描 SaveStorageBackend 全部派生实现（每实现一实例）。
        /// </summary>
        internal static List<SaveStorageBackend> ScanStorageBackends()
        {
            var result = new List<SaveStorageBackend>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<SaveStorageBackend>())
            {
                if (!Include(type))
                {
                    continue;
                }

                result.Add((SaveStorageBackend)Activator.CreateInstance(type));
            }

            return result;
        }

        /// <summary>
        /// 扫描 CompressionStrategy 全部派生实现（每实现一实例）。
        /// </summary>
        internal static List<CompressionStrategy> ScanCompressionProviders()
        {
            var result = new List<CompressionStrategy>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<CompressionStrategy>())
            {
                if (!Include(type))
                {
                    continue;
                }

                result.Add((CompressionStrategy)Activator.CreateInstance(type));
            }

            return result;
        }

        /// <summary>
        /// 扫描 UIBackendRegistration 全部派生实现（每实现一实例）。
        /// </summary>
        internal static List<UIBackendRegistration> ScanUiBackends()
        {
            var result = new List<UIBackendRegistration>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<UIBackendRegistration>())
            {
                if (!Include(type))
                {
                    continue;
                }

                result.Add((UIBackendRegistration)Activator.CreateInstance(type));
            }

            return result;
        }

        private static bool Include(Type type)
        {
            return type.IsClass
                && !type.IsAbstract
                && type.IsPublic
                && type.Namespace != null
                && type.Namespace.StartsWith("Moirai", StringComparison.Ordinal);
        }
    }
}
