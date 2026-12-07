using System;
using Moirai.Atropos;

namespace Service.Kernel
{
    /// <summary>
    /// 静态门面测试接缝夹具：<c>WithAppService</c> 换入测试后端，<c>Dispose</c> 恢复原绑定。
    /// </summary>
    /// <remarks>
    /// 换入与恢复都走 <see cref="GameServices.SetAppServiceForTests"/>（默认世界 App 单契约替换；注册/注销递增 <c>AppBindingVersion</c> <br />
    /// ，门面缓存自动失效）。 <br />
    /// EditMode 测试默认串行执行，满足「同进程内使用静态门面的测试串行」约束。
    /// </summary>
    internal sealed class ServiceHostFixture : IDisposable
    {
        private Type _contractType;
        private object _saved;

        /// <summary>
        /// 换入测试后端并保存该契约当前绑定；Dispose 时恢复（原本无绑定则注销测试实例）。
        /// </summary>
        public ServiceHostFixture WithAppService<TContract>(TContract handler) where TContract : class
        {
            _saved = GameServices.SetAppServiceForTests(typeof(TContract), handler);
            _contractType = typeof(TContract);
            return this;
        }

        public void Dispose()
        {
            if (_contractType == null) return;

            _ = GameServices.SetAppServiceForTests(_contractType, _saved);
            _contractType = null;
            _saved = null;
        }
    }
}
