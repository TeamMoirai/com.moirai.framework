using Moirai.Atropos.UI.Editor.UIGenerator;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using Moirai.Atropos.UI.Editor.UIGenerator;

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

        [Test]
        public void Defaults_新建设置_四项策略均为内置实现()
        {
            Assert.IsInstanceOf<DefaultUIIdentifierFormatter>(_settings.m_UIIdentifierFormatter);
            Assert.IsInstanceOf<DefaultUIResourcePathResolver>(_settings.m_UIResourcePathResolver);
            Assert.IsInstanceOf<DefaultUIScriptCodeEmitter>(_settings.m_UIScriptCodeEmitter);
            Assert.IsInstanceOf<DefaultUIScriptFileWriter>(_settings.m_UIScriptFileWriter);
        }

        [Test]
        public void Reset_新建设置_适配器映射带示例条目()
        {
            _settings.Reset();

            Assert.IsNotEmpty(_settings.m_BinderAdapterMappings);
            foreach (var mapping in _settings.m_BinderAdapterMappings)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(mapping.ComponentTypeName), "示例条目缺少组件类型名。");
                Assert.IsFalse(string.IsNullOrWhiteSpace(mapping.AdapterTypeFullName), "示例条目缺少适配器类型全名。");
            }
        }

        [Test]
        public void RoundTrip_EditorJson往返_策略引用保持类型()
        {
            var restored = ScriptableObject.CreateInstance<UIBindGeneratorSettings>();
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
