using Moirai.Atropos.UGUIGenerator;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.UI.Tests.EditorMode.UGUIGenerator
{
    /// <summary>
    /// 生成器策略的配置形态：设置直持策略引用，默认即内置实现，且引用可随资产往返。
    /// </summary>
    public sealed class UGUIGeneratorSettingsTests
    {
        private UGUIGeneratorSettings _settings;

        [SetUp]
        public void SetUp()
        {
            _settings = ScriptableObject.CreateInstance<UGUIGeneratorSettings>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_settings != null)
            {
                Object.DestroyImmediate(_settings);
            }
        }

        [Test]
        public void Defaults_新建设置_四项策略均为内置实现()
        {
            Assert.IsInstanceOf<DefaultUIIdentifierFormatter>(_settings.m_UIIdentifierFormatter);
            Assert.IsInstanceOf<DefaultUIResourcePathResolver>(_settings.m_UIResourcePathResolver);
            Assert.IsInstanceOf<DefaultUIScriptCodeEmitter>(_settings.m_UIScriptCodeEmitter);
            Assert.IsInstanceOf<DefaultUIScriptFileWriter>(_settings.m_UIScriptFileWriter);
        }

        [Test]
        public void RoundTrip_EditorJson往返_策略引用保持类型()
        {
            var restored = ScriptableObject.CreateInstance<UGUIGeneratorSettings>();
            try
            {
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(_settings), restored);

                Assert.IsInstanceOf<DefaultUIIdentifierFormatter>(restored.m_UIIdentifierFormatter);
                Assert.IsInstanceOf<DefaultUIResourcePathResolver>(restored.m_UIResourcePathResolver);
                Assert.IsInstanceOf<DefaultUIScriptCodeEmitter>(restored.m_UIScriptCodeEmitter);
                Assert.IsInstanceOf<DefaultUIScriptFileWriter>(restored.m_UIScriptFileWriter);
            }
            finally
            {
                Object.DestroyImmediate(restored);
            }
        }
    }
}
