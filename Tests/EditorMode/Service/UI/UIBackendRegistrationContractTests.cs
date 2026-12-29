using System.Collections.Generic;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.Save;
using NUnit.Framework;
using Service.Save;

namespace Service.UI
{
    /// <summary>
    /// UI 后端契约套件：以 <see cref="BackendContractScanner"/> 遍历框架内全部 <see cref="UIBackendRegistration"/> 派生，逐实现跑同一组契约。
    /// </summary>
    /// <remarks>
    /// UI 后端为三成员轻契约（BackendId/Descriptor/CreateFactory）； <br />
    /// 装配与渲染行为面由 UI 域既有验收覆盖（FacadeTestSeamTests/FacadeAppScopeTests），契约套件钉标识与工厂面。 <br />
    /// 新 UI 后端接入：派生 <see cref="UIBackendRegistration"/> 落在 <c>Moirai.</c> 命名空间即被扫描收入。
    /// </remarks>
    public class UIBackendRegistrationContractTests
    {
        private static IEnumerable<TestCaseData> BackendCases()
        {
            foreach (UIBackendRegistration backend in BackendContractScanner.ScanUiBackends())
            {
                yield return new TestCaseData(backend).SetName($"UiBackendContract_{backend.GetType().Name}");
            }
        }

        /// <summary>
        /// 原名：BackendId_非空字符串
        /// </summary>
        [Test, TestCaseSource(nameof(BackendCases))]
        public void BackendId_NonEmptyString(UIBackendRegistration backend)
        {
            Assert.IsNotEmpty(backend.BackendId, "后端标识不得为空（宿主装配与调试面板按此区分后端）");
        }

        /// <summary>
        /// 原名：Descriptor_产出非空
        /// </summary>
        [Test, TestCaseSource(nameof(BackendCases))]
        public void Descriptor_ProducesNonNull(UIBackendRegistration backend)
        {
            Assert.IsNotNull(backend.Descriptor, "能力描述符不得为 null（宿主按描述符协商后端能力）");
        }

        /// <summary>
        /// 原名：CreateFactory_产出非空
        /// </summary>
        [Test, TestCaseSource(nameof(BackendCases))]
        public void CreateFactory_ProducesNonNull(UIBackendRegistration backend)
        {
            IUIBackendFactory factory = backend.CreateFactory();

            Assert.IsNotNull(factory, "后端工厂不得为 null（未配置资产时按后端默认值兜底）");
        }
    }
}
