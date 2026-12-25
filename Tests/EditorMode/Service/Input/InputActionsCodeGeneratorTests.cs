using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Inp = Moirai.Atropos.Input;

namespace Service.Input
{
    /// <summary>
    /// 输入动作代码生成器的纯函数契约：参数类型与契约一致、空数组容错、替换字面量不被正则二次展开、非法标识符拦截。
    /// </summary>
    [TestFixture]
    public sealed class InputActionsCodeGeneratorTests
    {
        [Test]
        public void Generate_PackageTemplate_UsesInputServiceContractParameter()
        {
            string template = LoadTemplateText();
            string output = Inp.InputActionsCodeGenerator.Generate(template, "Moirai.Gameplay", "PlayerActions", "Player",
                new[] { "Jump", "Sprint" }, new[] { "Throttle" }, new[] { "Move" });

            Assert.IsTrue(output.Contains("public void SetValues(IInputService inputHandler)"),
                "生成的方法参数必须为主契约 IInputService，而非不存在的类型");
            Assert.IsTrue(output.Contains("public BoolAction @Jump;"));
            Assert.IsTrue(output.Contains("public FloatAction @Throttle;"));
            Assert.IsTrue(output.Contains("public Vector2Action @Move;"));
            Assert.IsTrue(output.Contains(".GetBool(\"Jump\", ACTIONS_GROUP)"));
            Assert.IsTrue(output.Contains(".GetFloat(\"Throttle\", ACTIONS_GROUP)"));
            Assert.IsTrue(output.Contains(".GetVector2(\"Move\", ACTIONS_GROUP)"));
        }

        [Test]
        public void Generate_NullActionArrays_ProducesEmptySectionsWithoutThrowing()
        {
            string template = LoadTemplateText();
            Assert.DoesNotThrow(() =>
            {
                string output = Inp.InputActionsCodeGenerator.Generate(template, "Moirai.Gameplay", "EmptyActions", "",
                    null, null, null);
                Assert.IsTrue(output.Contains("public struct EmptyActions"));
            });
        }

        [Test]
        public void Generate_DollarInActionsGroup_PreservesLiteralText()
        {
            string template = LoadTemplateText();
            string output = Inp.InputActionsCodeGenerator.Generate(template, "Moirai.Gameplay", "PlayerActions", "Group$&Suffix",
                Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

            Assert.IsTrue(output.Contains("private const string ACTIONS_GROUP = \"Group$&Suffix\";"),
                "替换文本中的 $ 不得被 Regex.Replace 当作分组替换符展开");
        }

        [Test]
        public void Generate_QuoteInActionsGroup_EscapesStringLiteral()
        {
            string template = LoadTemplateText();
            string output = Inp.InputActionsCodeGenerator.Generate(template, "Moirai.Gameplay", "PlayerActions", "My\"Group",
                Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

            Assert.IsTrue(output.Contains("private const string ACTIONS_GROUP = \"My\\\"Group\";"),
                "写入字符串字面量的分组名必须转义引号");
        }

        [Test]
        public void Generate_InvalidActionIdentifier_ThrowsArgumentException()
        {
            string template = LoadTemplateText();
            bool caught = ThrowsArgumentException(() => Inp.InputActionsCodeGenerator.Generate(
                template, "Moirai.Gameplay", "PlayerActions", "Player",
                new[] { "Move-X" }, null, null));

            Assert.IsTrue(caught, "非法标识符必须在生成前抛出 ArgumentException，而不是产出无法编译的源码");
        }

        [Test]
        public void Generate_InvalidNamespaceOrClassName_ThrowsArgumentException()
        {
            string template = LoadTemplateText();
            Assert.IsTrue(ThrowsArgumentException(() => Inp.InputActionsCodeGenerator.Generate(
                template, "Bad-Namespace", "PlayerActions", "", null, null, null)));
            Assert.IsTrue(ThrowsArgumentException(() => Inp.InputActionsCodeGenerator.Generate(
                template, "Moirai.Gameplay", "123Actions", "", null, null, null)));
        }

        private static bool ThrowsArgumentException(Action action)
        {
            try
            {
                action();
                return false;
            }
            catch (Exception exception)
            {
                for (Exception current = exception; current != null; current = current.InnerException)
                {
                    if (current is ArgumentException) return true;
                }
                return false;
            }
        }

        private static string LoadTemplateText()
        {
            string[] guids = AssetDatabase.FindAssets("template-input-actions t:TextAsset");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!path.EndsWith("template-input-actions.txt", StringComparison.Ordinal)) continue;
                var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (asset != null) return asset.text;
            }

            Assert.Fail("找不到包内模板 template-input-actions.txt");
            return null;
        }
    }
}
