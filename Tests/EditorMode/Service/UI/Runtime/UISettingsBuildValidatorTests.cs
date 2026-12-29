using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Editor.BuildPipeline;
using Moirai.Atropos.UI.Runtime;
using UnityEngine;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// 构建期 UI 配置自检：清单判据与开严开关的优先顺序。
    /// </summary>
    public sealed class UISettingsBuildValidatorTests
    {
        private UIServiceSettings _settings;
        private string _originalStrict;

        [SetUp]
        public void SetUp()
        {
            _settings = ScriptableObject.CreateInstance<UIServiceSettings>();
            _originalStrict = Environment.GetEnvironmentVariable(UISettingsBuildValidator.STRICT_ENVIRONMENT_VARIABLE);
            Environment.SetEnvironmentVariable(UISettingsBuildValidator.STRICT_ENVIRONMENT_VARIABLE, null);
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable(UISettingsBuildValidator.STRICT_ENVIRONMENT_VARIABLE, _originalStrict);
            if (_settings != null)
            {
                UnityEngine.Object.DestroyImmediate(_settings);
                _settings = null;
            }
        }

        /// <summary>
        /// 原名：收集问题_空槽位与重复标识_逐项报出
        /// </summary>
        [Test]
        public void CollectProblems_EmptySlotAndDuplicateId_ReportsEach()
        {
            _settings.OverrideEnabledHandlersForTests(new UIBackendRegistration[]
            {
                null,
                new UGUIBackendRegistration(),
                new UGUIBackendRegistration()
            });

            var problems = UISettingsBuildValidator.CollectProblems(_settings);

            Assert.AreEqual(2, problems.Count);
            StringAssert.Contains("空槽位", problems[0]);
            StringAssert.Contains("重复", problems[1]);
        }

        /// <summary>
        /// 原名：开严_显式覆写优先于构建档
        /// </summary>
        [Test]
        public void IsStrictMode_ExplicitOverride_TakesPrecedenceOverBuildReport()
        {
            Environment.SetEnvironmentVariable(UISettingsBuildValidator.STRICT_ENVIRONMENT_VARIABLE, "1");
            Assert.IsTrue(UISettingsBuildValidator.IsStrictMode(null), "显式 1 强制开严。");

            Environment.SetEnvironmentVariable(UISettingsBuildValidator.STRICT_ENVIRONMENT_VARIABLE, "0");
            Assert.IsFalse(UISettingsBuildValidator.IsStrictMode(null), "显式 0 强制关严。");
        }

    }
}
