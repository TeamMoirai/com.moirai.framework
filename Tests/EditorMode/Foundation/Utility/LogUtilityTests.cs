using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using static Moirai.Atropos.LogSink;

namespace Foundation.Utility
{
    /// <summary>
    /// <c>LogUtility</c> 外观与 <c>LogSink</c> 抽象的单元测试。
    /// </summary>
    /// <remarks>
    /// 不创建 <c>LogSink</c> 子类（避免 <c>[SerializeReference]</c> Inspector 下拉污染）， <br />
    /// 用 <c>DefaultLogSink</c> + <see cref="LogUtility.onMessageLogged"/> 事件捕获日志条目；UTF 消噪经 <c>UtfLogExpect</c> 统一声明。
    /// </remarks>
    public class LogUtilityTests
    {
        private List<(ELogLevel Level, string Message, Exception Exception)> _entries;
        private DefaultLogSink _handler;
        private Action<ELogLevel, string, Exception> _callback;

        [SetUp]
        public void SetUp()
        {
            _entries = new();
            _handler = new DefaultLogSink { MinimumLevel = ELogLevel.Debug };
            LogUtility.Backend = _handler;

            _callback = (level, msg, ex) => _entries.Add((level, msg, ex));
            LogUtility.onMessageLogged += _callback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _callback;
            LogUtility.ResetStatics();
            LogUtility.Backend = new DefaultLogSink();
        }

        #region 处理器 [HANDLER]




        #endregion

        #region 日志路由 [LOG ROUTING]

        [Test]
        public void Log_Levels_AreRouted()
        {
            _handler.MinimumLevel = ELogLevel.Verbose;

            LogUtility.Verbose("v");
            LogUtility.Debug("d");
            LogUtility.Info("i");
            LogUtility.Warning("w");
            // UTF 消噪经 UtfLogExpect 统一声明（处理器可见性判定收在那一处）；内容断言走 onMessageLogged
            UtfLogExpect.Error();
            LogUtility.Error("e");

            Assert.AreEqual(5, _entries.Count);
            Assert.AreEqual(ELogLevel.Verbose, _entries[0].Level);
            Assert.AreEqual(ELogLevel.Debug, _entries[1].Level);
            Assert.AreEqual(ELogLevel.Info, _entries[2].Level);
            Assert.AreEqual(ELogLevel.Warning, _entries[3].Level);
            Assert.AreEqual(ELogLevel.Error, _entries[4].Level);
        }


        [Test]
        public void Log_FormatOverloads_FormatMessage()
        {
            LogUtility.Info("A={0}, B={1}", 1, "b");
            LogUtility.Warning("C={0} D={1} E={2} F={3} G={4} H={5}", 1, 2, 3, 4, 5, 6);

            Assert.AreEqual("A=1, B=b", _entries[0].Message);
            StringAssert.StartsWith("C=1 D=2 E=3 F=4 G=5 H=6", _entries[1].Message);
        }



        #endregion

        #region 异常重载 [EXCEPTION OVERLOADS]



        [Test]
        public void DefaultLogHandler_Fatal_DoesNotThrow()
        {
            UtfLogExpect.Error();
            Assert.DoesNotThrow(() => LogUtility.Fatal("unrecoverable"));
            UtfLogExpect.Exception();
            Assert.DoesNotThrow(() => LogUtility.Fatal(new InvalidOperationException("boom")));
        }



        #endregion

        #region 事件回调 [MESSAGE LOGGED EVENT]




        #endregion

        #region 遥测接缝 [TELEMETRY SEAM]

        [Test]
        public void OnFatalLogged_FatalOnly_FiresWithPayload()
        {
            var fatalEntries = new List<(string Message, Exception Exception)>();
            Action<string, Exception> fatalCallback = (msg, ex) => fatalEntries.Add((msg, ex));
            LogUtility.onFatalLogged += fatalCallback;

            try
            {
                UtfLogExpect.Warning();
                LogUtility.Warning("warn");
                Assert.AreEqual(0, fatalEntries.Count, "非 Fatal 级不触发遥测面");

                UtfLogExpect.Exception();
                var ex = new InvalidOperationException("fatal boom");
                LogUtility.Fatal(ex);

                Assert.AreEqual(1, fatalEntries.Count, "Fatal 级触发遥测面一次");
                Assert.AreSame(ex, fatalEntries[0].Exception);
            }
            finally
            {
                LogUtility.onFatalLogged -= fatalCallback;
            }
        }

        [Test]
        public void OnAnyMessageLogged_PassesFilter_FiresWithPayload()
        {
            var entries = new List<(string Message, Exception Exception)>();
            Action<string, Exception> callback = (msg, ex) => entries.Add((msg, ex));
            LogUtility.onAnyMessageLogged += callback;

            try
            {
                _handler.MinimumLevel = ELogLevel.Warning;
                LogUtility.Debug("filtered");
                Assert.AreEqual(0, entries.Count, "低于最小等级的日志不触发公开正文接缝");

                UtfLogExpect.Warning();
                LogUtility.Warning("warn-visible");
                Assert.AreEqual(1, entries.Count, "通过过滤的日志触发公开正文接缝");
                Assert.AreEqual("warn-visible", entries[0].Message);
                Assert.IsNull(entries[0].Exception);
            }
            finally
            {
                LogUtility.onAnyMessageLogged -= callback;
            }
        }



        #endregion

        #region 全局拦截 [GLOBAL INTERCEPTION]


        #endregion
    }
}
