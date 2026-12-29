using System;
using System.Collections.Generic;
using System.Reflection;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine;

namespace Service.Kernel
{
    /// <summary>
    /// 组合根注册清单（BuiltinServiceRegistrationGenerator）的契约守卫。
    /// </summary>
    /// <remarks>
    /// 清单形态 = 纯服务后端预热：RegisterAll 只发射 <c>WarmHandler</c>（[AutoRegisterService] 实例注册已整体退役删除）。 <br />
    /// ① RegisterAll 注册的契约键恰好覆盖全部 [ProviderHandlerHost] 接口契约宿主，实现都是 ServiceBase 派生后端； <br />
    /// ② 漏注册审计——程序集内全部可实例化非 MonoBehaviour 服务必须落在服务后端豁免面内。
    /// </remarks>
    [TestFixture]
    public class BuiltinServiceRegistrationTests
    {
        private static readonly Assembly s_FrameworkAssembly = typeof(GameApp).Assembly;

        [TearDown]
        public void TearDown()
        {
            // RegisterAll 的预热把 settings handler 回填进缓存槽并注册进默认世界；本测试不消费槽位，
            // 关掉世界让兜底销毁驱动失效钩子清槽，避免跨夹具残留（EditMode 同域共享静态态）。
            GameServices.Shutdown();
        }

        [Test]
        public void BuiltinServices_AllInstantiableServices_AreRegisteredBackends()
        {
            // 本守卫：程序集内全部可实例化的非 MonoBehaviour IService 实现，必须全部落在豁免面内——
            // 服务后端（契约接口实现 / UI 家族基座派生）由 settings 选型或 UI 认轨注册，不走程序集扫描。
            var providerContracts = CollectProviderContractInterfaces();
            var violators = new List<string>();

            foreach (var type in s_FrameworkAssembly.GetTypes())
            {
                if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition)
                    continue;
                if (!typeof(IService).IsAssignableFrom(type))
                    continue;
                // Scene/Gameplay 的 MonoBehaviour 服务（ServiceMono）走 Awake 自注册，不参与组合根清单
                if (typeof(MonoBehaviour).IsAssignableFrom(type))
                    continue;
                // 豁免 1：实现某 ProviderHandlerHost 契约接口的 ServiceBase 派生类（settings 选型驱动）
                if (IsServiceHandlerBackend(type, providerContracts))
                    continue;

                violators.Add(type.FullName);
            }

            Assert.IsEmpty(violators,
                "以下可实例化服务不在服务后端豁免面内（漏注册）："
                + string.Join(", ", violators));
        }

        /// <summary>
        /// 全部 static [ProviderHandlerHost] 接口契约宿主自报的契约接口类型集合。
        /// </summary>
        /// <remarks>非 static 宿主不进预热清单（预热只认绑定即注册的 static 门面）。</remarks>
        private static HashSet<Type> CollectProviderContractInterfaces()
        {
            var contracts = new HashSet<Type>();
            foreach (var type in s_FrameworkAssembly.GetTypes())
            {
                var attr = type.GetCustomAttribute<ProviderHandlerHostAttribute>();
                if (attr?.HandlerType == null || !attr.HandlerType.IsInterface)
                    continue;

                // static class 在反射里表现为 abstract + sealed；非 static 宿主为懒装配入口，不预热。
                if (!type.IsAbstract || !type.IsSealed)
                    continue;

                contracts.Add(attr.HandlerType);
            }

            return contracts;
        }

        /// <summary>
        /// 服务后端判据：实现某宿主契约接口的 ServiceBase 派生类。
        /// </summary>
        private static bool IsServiceHandlerBackend(Type type, HashSet<Type> providerContracts)
        {
            if (!typeof(ServiceBase).IsAssignableFrom(type))
                return false;

            foreach (Type contract in providerContracts)
            {
                if (contract.IsAssignableFrom(type))
                    return true;
            }

            return false;
        }
    }
}
