using Moirai.Atropos.UI.Editor.UIGenerator;
using NUnit.Framework;

namespace Moirai.Atropos.UI.Tests.EditorMode.UIGenerator
{
    /// <summary>
    /// 生成设置解析：按 Prefab 路径命中 UIScriptGenerateConfigs，取命名空间与输出目录。
    /// </summary>
    public sealed class UIGeneratorSettingsAdapterTests
    {
        [Test]
        public void Resolve_命中配置_返回命名空间与输出目录()
        {
            var gameUi = UIGeneratorSettingsAdapter.Resolve(
                "Assets/AssetRaw/Default/UI/Window/2_Popup/ConfirmDialog.prefab");
            Assert.AreEqual("Moirai.GameLogic.UI", gameUi.Namespace);
            Assert.AreEqual("Assets/Scripts/GameLogic/UI/Window", gameUi.OutputDirectory);
            Assert.IsFalse(gameUi.FromResources);

            var mainUi = UIGeneratorSettingsAdapter.Resolve(
                "Assets/Resources/UI/Window/Hud.prefab");
            Assert.AreEqual("Moirai.GameMain.UI", mainUi.Namespace);
            Assert.AreEqual("Assets/Scripts/GameBase/Launcher/UI", mainUi.OutputDirectory);
            Assert.IsTrue(mainUi.FromResources);
        }

        [Test]
        public void Resolve_未命中或非资产路径_输出目录为空()
        {
            Assert.IsEmpty(UIGeneratorSettingsAdapter.Resolve("Packages/com/x/Prefab.prefab").OutputDirectory);
            Assert.IsEmpty(UIGeneratorSettingsAdapter.Resolve(string.Empty).OutputDirectory);
        }
    }
}
