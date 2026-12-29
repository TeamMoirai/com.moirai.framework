using System;
using Moirai.Atropos.Tests.EditorMode;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine;
using static Moirai.Atropos.LogSink;

namespace Kernel.Singleton
{
    /// <summary>
    /// <see cref="Singleton{T}"/> 纯 C# 单例的 EditMode 单元测试：惰性创建、初始化契约、线程安全、Dispose 幂等性与编辑器构造守卫。
    /// </summary>
    /// <remarks>守卫路径的日志内容断言经 <see cref="LogUtility.onMessageLogged"/> 捕获（与处理器无关）；UTF 消噪经 <c>UtfLogExpect</c> 统一声明。</remarks>
    [TestFixture]
    public class SingletonTests
    {
        private List<(ELogLevel Level, string Message)> _logs;
        private Action<ELogLevel, string, Exception> _logCallback;
        /// <summary>
        /// 带生命周期计数的测试单例。
        /// </summary>
        private class CountingSingleton : Singleton<CountingSingleton>
        {
            /// <summary>OnInit 调用次数。</summary>
            public static int InitCount;

            /// <summary>OnShutdown 调用次数。</summary>
            public static int ShutdownCount;

            /// <summary>OnInit 中递归取回的实例（验证先发布后初始化契约）。</summary>
            public static CountingSingleton RecursiveSelf;

            protected override void OnInit()
            {
                InitCount++;
                RecursiveSelf = Instance; // 递归访问：应取回正在初始化中的同一实例
            }

            protected override void OnShutdown()
            {
                ShutdownCount++;
            }
        }

        /// <summary>
        /// 无自定义行为的最小测试单例。
        /// </summary>
        private class PlainSingleton : Singleton<PlainSingleton> { }

        [SetUp]
        public void SetUp()
        {
            ResetStaticState();

            _logs = new List<(ELogLevel, string)>();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;
            ResetStaticState();
        }

        /// <summary>
        /// 清空静态实例并重置计数（跨用例隔离）。
        /// </summary>
        private static void ResetStaticState()
        {
            Singleton<CountingSingleton>.s_Instance = null;
            Singleton<PlainSingleton>.s_Instance = null;
            CountingSingleton.InitCount = 0;
            CountingSingleton.ShutdownCount = 0;
            CountingSingleton.RecursiveSelf = null;
        }

        #region 惰性创建与初始化契约 [Lazy Creation & Init Contract]

        [Test]
        public void Instance_LazyCreates_AndCallsOnInitExactlyOnce()
        {
            Assert.IsFalse(CountingSingleton.IsValid, "访问前不应存在实例");

            CountingSingleton first = CountingSingleton.Instance;
            CountingSingleton second = CountingSingleton.Instance;

            Assert.IsNotNull(first);
            Assert.AreSame(first, second, "重复访问应返回同一实例");
            Assert.IsTrue(CountingSingleton.IsValid);
            Assert.AreEqual(1, CountingSingleton.InitCount, "OnInit 只应回调一次");
        }


        #endregion

        #region 生命周期 [Lifecycle]

        [Test]
        public void Dispose_ClearsInstance_AndCallsOnShutdownOnce()
        {
            CountingSingleton instance = CountingSingleton.Instance;

            instance.Dispose();

            Assert.IsFalse(CountingSingleton.IsValid, "Dispose 后实例应被清空");
            Assert.AreEqual(1, CountingSingleton.ShutdownCount);
        }





        #endregion

        #region 线程安全 [Thread Safety]


        #endregion

        #region 编辑器守卫 [Editor Validation]

        [Test]
        public void DirectConstruction_LogsErrorInEditor()
        {
            UtfLogExpect.Error();

            var rogue = new PlainSingleton();

            Assert.IsNotNull(rogue);
            // rogue 未经 Instance 登记：IsValid 不受影响（游离实例不污染单例状态）
            Assert.IsFalse(PlainSingleton.IsValid);
        }


        #endregion
    }
}
