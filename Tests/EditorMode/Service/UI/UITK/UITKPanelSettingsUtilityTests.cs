using System;
using System.IO;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UITK;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.Tests.EditorMode.UITK
{
    public sealed class UITKPanelSettingsUtilityTests
    {
        private string _tempFolder;

        [SetUp]
        public void SetUp()
        {
            _tempFolder = "Assets/__UITKPanelSettingsUtilityTests_" + Guid.NewGuid().ToString("N");
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempFolder))
            {
                AssetDatabase.DeleteAsset(_tempFolder);
                _tempFolder = null;
            }
        }

        /// <summary>
        /// 原名：EnsureSettingsConfigured_UITK登记项缺少面板配置_生成配置并绑定到设置
        /// </summary>
        [Test]
        public void EnsureSettingsConfigured_MissingPanelSettings_GeneratesAndBindsToSettings()
        {
            CreateTempFolder();
            var settings = ScriptableObject.CreateInstance<UIServiceSettings>();
            var uitkRegistration = new UITKBackendRegistration();
            settings.OverrideEnabledHandlersForTests(new UIBackendRegistration[]
            {
                new UGUIBackendRegistration(),
                uitkRegistration,
            });
            var settingsPath = _tempFolder + "/UITKTestSettings.asset";
            AssetDatabase.CreateAsset(settings, settingsPath);

            UITKPanelSettingsUtility.EnsureSettingsConfigured(settings, _tempFolder);

            Assert.IsNotNull(uitkRegistration.m_PanelSettings);
            Assert.IsNotNull(uitkRegistration.m_PanelSettings.themeStyleSheet);
            Assert.AreEqual(_tempFolder + "/" + UITKPanelSettingsUtility.PANEL_SETTINGS_ASSET_NAME,
                AssetDatabase.GetAssetPath(uitkRegistration.m_PanelSettings));
            var reloaded = AssetDatabase.LoadAssetAtPath<UIServiceSettings>(settingsPath);
            Assert.IsNotNull(reloaded);
            Assert.AreEqual(2, reloaded.EnabledHandlers.Count);
            var reloadedRegistration = reloaded.EnabledHandlers[1] as UITKBackendRegistration;
            Assert.IsNotNull(reloadedRegistration);
            Assert.IsNotNull(reloadedRegistration.m_PanelSettings);
            Assert.IsNotNull(reloadedRegistration.m_PanelSettings.themeStyleSheet);
        }

        private void CreateTempFolder()
        {
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(_tempFolder));
        }
    }
}
