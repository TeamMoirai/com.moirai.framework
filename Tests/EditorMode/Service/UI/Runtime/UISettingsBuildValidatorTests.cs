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

        [Test]
        public void 收集问题_空清单_报装配失败()
        {
            _settings.OverrideEnabledHandlersForTests(Array.Empty<UIBackendRegistration>());

            var problems = UISettingsBuildValidator.CollectProblems(_settings);

            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("启用清单为空", problems[0]);
        }

        [Test]
        public void 收集问题_空槽位与重复标识_逐项报出()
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

        [Test]
        public void 收集问题_合法清单_无问题()
        {
            _settings.OverrideEnabledHandlersForTests(new UIBackendRegistration[] { new UGUIBackendRegistration() });

            var problems = UISettingsBuildValidator.CollectProblems(_settings);

            Assert.AreEqual(0, problems.Count);
        }

        [Test]
        public void 收集问题_空设置_报空资产()
        {
            var problems = UISettingsBuildValidator.CollectProblems(null);

            Assert.AreEqual(1, problems.Count);
        }

        [Test]
        public void 开严_显式覆写优先于构建档()
        {
            Environment.SetEnvironmentVariable(UISettingsBuildValidator.STRICT_ENVIRONMENT_VARIABLE, "1");
            Assert.IsTrue(UISettingsBuildValidator.IsStrictMode(null), "显式 1 强制开严。");

            Environment.SetEnvironmentVariable(UISettingsBuildValidator.STRICT_ENVIRONMENT_VARIABLE, "0");
            Assert.IsFalse(UISettingsBuildValidator.IsStrictMode(null), "显式 0 强制关严。");
        }

        [Test]
        public void 开严_未设变量且无构建报告_抬错()
        {
            Assert.Throws<ArgumentNullException>(() => UISettingsBuildValidator.IsStrictMode(null));
        }
    }
}
