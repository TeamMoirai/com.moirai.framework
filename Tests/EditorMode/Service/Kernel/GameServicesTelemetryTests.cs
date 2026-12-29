using System;
using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;

namespace Service.Kernel
{
    /// <summary>
    /// 统一遥测验收：通道注册/解除/异常隔离、必须上报事件挂点（服务初始化失败）、诊断快照公开面。
    /// </summary>
    /// <remarks>
    /// 初始化失败挂点经隔离 <see cref="ServiceWorld"/> 驱动（业务测试桩沙盒，不依赖内置服务）； <br />
    /// 关闭超预算挂点依赖真实异步关闭超时（编辑器实时等待），不在此重放——挂点与详细日志同点位，由用例断言钉住； <br />
    /// 存档迁移结果挂点由 Save 域验收覆盖。
    /// </remarks>
    public class GameServicesTelemetryTests
    {
        /// <summary>
        /// 记录型上报通道（可注入故障）。
        /// </summary>
        private sealed class RecordingSink : ITelemetrySink
        {
            public readonly List<TelemetryEvent> Events = new List<TelemetryEvent>();
            public bool ThrowOnReport;
            private int _calls;

            public void Report(in TelemetryEvent telemetryEvent)
            {
                _calls++;
                if (ThrowOnReport)
                {
                    throw new InvalidOperationException("sink fault");
                }

                Events.Add(telemetryEvent);
            }
        }

        private interface ITelemetryProbeContract : IService
        {
        }

        /// <summary>
        /// 初始化即抛的探针（触发 ServiceInitFailed 挂点）。
        /// </summary>
        private sealed class TelemetryProbeFailing : ServiceBase, ITelemetryProbeContract
        {
            protected override void OnInit()
            {
                throw new InvalidOperationException("probe init failure");
            }
        }

        [SetUp]
        public void SetUp() => GameServices.SetTelemetrySink(null);

        [TearDown]
        public void TearDown() => GameServices.SetTelemetrySink(null);

        /// <summary>
        /// 原名：SetTelemetrySink_注册后上报_事件结构化字段完整
        /// </summary>
        [Test]
        public void SetTelemetrySink_AfterRegister_ReportsStructuredFields()
        {
            var sink = new RecordingSink();
            GameServices.SetTelemetrySink(sink);

            var utcTicks = DateTime.UtcNow.Ticks;
            GameServices.ReportTelemetry(new TelemetryEvent(
                ETelemetryEventKind.ServiceInitFailed, "Service.Kernel.Probe", 7, utcTicks));

            Assert.AreEqual(1, sink.Events.Count, "注册通道后事件应到达");
            TelemetryEvent received = sink.Events[0];
            Assert.AreEqual(ETelemetryEventKind.ServiceInitFailed, received.Kind);
            Assert.AreEqual("Service.Kernel.Probe", received.ContractFullName);
            Assert.AreEqual(7, received.DetailCode);
            Assert.AreEqual(utcTicks, received.UtcTicks);
        }

        /// <summary>
        /// 原名：ReportTelemetry_sink抛异常_就地隔离且新通道仍可达
        /// </summary>
        [Test]
        public void ReportTelemetry_SinkThrows_IsIsolatedAndNewSinkStillReceives()
        {
            var faulty = new RecordingSink { ThrowOnReport = true };
            GameServices.SetTelemetrySink(faulty);

            Assert.DoesNotThrow(() => GameServices.ReportTelemetry(new TelemetryEvent(
                ETelemetryEventKind.ServiceShutdownTimeout, "Service.Kernel.Probe", 0, DateTime.UtcNow.Ticks)),
                "上报通道异常必须就地隔离，不得影响业务管线");

            var healthy = new RecordingSink();
            GameServices.SetTelemetrySink(healthy);
            GameServices.ReportTelemetry(new TelemetryEvent(
                ETelemetryEventKind.ServiceShutdownTimeout, "Service.Kernel.Probe", 0, DateTime.UtcNow.Ticks));

            Assert.AreEqual(1, healthy.Events.Count, "换入健康通道后事件仍可达");
            Assert.AreEqual(0, faulty.Events.Count, "故障通道的失败调用不应入账");
        }

        /// <summary>
        /// 原名：ServiceInitFailed_服务初始化抛出_产生结构化事件
        /// </summary>
        [Test]
        public void ServiceInitFailed_ServiceInitThrows_EmitsStructuredEvent()
        {
            var sink = new RecordingSink();
            GameServices.SetTelemetrySink(sink);
            var probe = new TelemetryProbeFailing();

            using (var world = new ServiceWorld())
            {
                world.Register(EServiceScopeKind.App, typeof(ITelemetryProbeContract), probe);
                try
                {
                    world.Initialize();
                    Assert.Fail("初始化失败应上抛（摘除轮询列表后 rethrow 契约）");
                }
                catch (InvalidOperationException)
                {
                    // 预期路径：异常穿透世界初始化
                }
            }

            Assert.AreEqual(1, sink.Events.Count, "服务初始化失败必须产生遥测事件（三类必须上报之一）");
            TelemetryEvent received = sink.Events[0];
            Assert.AreEqual(ETelemetryEventKind.ServiceInitFailed, received.Kind);
            Assert.AreEqual(typeof(TelemetryProbeFailing).FullName, received.ContractFullName);
        }

    }
}
