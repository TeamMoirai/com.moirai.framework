using Moirai.Atropos.UI.Editor.UIGenerator;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.UI.Tests.EditorMode.UIGenerator
{
    /// <summary>
    /// 生成器策略的配置形态：设置直持策略引用，默认即内置实现，且引用可随资产往返。
    /// </summary>
    public sealed class UIBindGeneratorSettingsTests
    {
        private UIBindGeneratorSettings _settings;

        [SetUp]
        public void SetUp()
        {
            _settings = ScriptableObject.CreateInstance<UIBindGeneratorSettings>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_settings != null)
            {
                Object.DestroyImmediate(_settings);
            }
        }

        /// <summary>
        /// 原名：RoundTrip_EditorJson往返_策略引用保持类型
        /// </summary>
        [Test]
        public void RoundTrip_EditorJson_RestoresStrategyReferenceTypes()
        {
            var restored = ScriptableObject.CreateInstance<UIBindGeneratorSettings>();
            try
            {
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(_settings), restored);

                Assert.IsInstanceOf<DefaultUIIdentifierFormatter>(restored.m_UIIdentifierFormatter);
                Assert.IsInstanceOf<DefaultUIResourcePathResolver>(restored.m_UIResourcePathResolver);
                Assert.IsInstanceOf<DefaultUIScriptFileWriter>(restored.m_UIScriptFileWriter);
            }
            finally
            {
                Object.DestroyImmediate(restored);
            }
        }
    }
}
