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

        [Test]
        public void EnsurePanelSettingsAsset_目录缺失_生成带默认主题的面板配置()
        {
            var nestedFolder = _tempFolder + "/Nested";

            var panelSettings = UITKPanelSettingsUtility.EnsurePanelSettingsAsset(nestedFolder);

            Assert.IsNotNull(panelSettings);
            Assert.AreEqual(nestedFolder + "/" + UITKPanelSettingsUtility.PANEL_SETTINGS_ASSET_NAME,
                AssetDatabase.GetAssetPath(panelSettings));
            Assert.IsNotNull(panelSettings.themeStyleSheet);
            Assert.AreEqual(nestedFolder + "/" + UITKPanelSettingsUtility.THEME_ASSET_NAME,
                AssetDatabase.GetAssetPath(panelSettings.themeStyleSheet));
        }

        [Test]
        public void EnsureThemeConfigured_面板资产无主题_生成主题并回写面板()
        {
            CreateTempFolder();
            var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.themeStyleSheet = null;
            var panelPath = _tempFolder + "/ExistingPanelSettings.asset";
            AssetDatabase.CreateAsset(panelSettings, panelPath);
            panelSettings.themeStyleSheet = null;

            var isChanged = UITKPanelSettingsUtility.EnsureThemeConfigured(panelSettings, _tempFolder);

            Assert.IsTrue(isChanged);
            Assert.IsNotNull(panelSettings.themeStyleSheet);
            Assert.AreEqual(_tempFolder + "/" + UITKPanelSettingsUtility.THEME_ASSET_NAME,
                AssetDatabase.GetAssetPath(panelSettings.themeStyleSheet));
            var reloaded = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
            Assert.IsNotNull(reloaded);
            Assert.IsNotNull(reloaded.themeStyleSheet);
        }

        [Test]
        public void EnsureSettingsConfigured_UITK登记项缺少面板配置_生成配置并绑定到设置()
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
