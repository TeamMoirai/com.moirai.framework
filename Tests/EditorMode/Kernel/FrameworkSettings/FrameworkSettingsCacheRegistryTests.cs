using System;
using Moirai.Atropos;
using NUnit.Framework;

namespace Kernel.FrameworkSettings
{
    /// <summary>
    /// 验证 <see cref="FrameworkSettingsCacheRegistry"/> 在会话重置时只清理仍存活的登记回调，且注销幂等不串用例。
    /// </summary>
    public class FrameworkSettingsCacheRegistryTests
    {
        [Test]
        public void ResetAllCachedInstances_InvokesLiveCallbacksEachSession()
        {
            int firstCalls = 0;
            int secondCalls = 0;
            IDisposable first = FrameworkSettingsCacheRegistry.Register(() => firstCalls++);
            IDisposable second = FrameworkSettingsCacheRegistry.Register(() => secondCalls++);
            try
            {
                FrameworkSettingsCacheRegistry.ResetAllCachedInstances();
                FrameworkSettingsCacheRegistry.ResetAllCachedInstances();

                Assert.AreEqual(2, firstCalls, "关闭 Domain Reload 时每个新会话都要清一次缓存");
                Assert.AreEqual(2, secondCalls);
            }
            finally
            {
                first.Dispose();
                second.Dispose();
            }
        }

        [Test]
        public void RegistrationDispose_StopsCallbackAndIsIdempotent()
        {
            int calls = 0;
            IDisposable token = FrameworkSettingsCacheRegistry.Register(() => calls++);
            token.Dispose();
            token.Dispose();
            try
            {
                FrameworkSettingsCacheRegistry.ResetAllCachedInstances();
                Assert.AreEqual(0, calls, "已注销回调不得在会话重置时再被调用");
            }
            finally
            {
                token.Dispose();
            }
        }

        [Test]
        public void ResetAllCachedInstances_WithDisposedRegistrations_DoesNotThrow()
        {
            IDisposable token = FrameworkSettingsCacheRegistry.Register(() => { });
            token.Dispose();

            Assert.DoesNotThrow(() => FrameworkSettingsCacheRegistry.ResetAllCachedInstances());
        }
    }
}
