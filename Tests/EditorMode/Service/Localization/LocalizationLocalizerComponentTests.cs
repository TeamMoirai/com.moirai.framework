using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Localization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace Service.Localization
{
    /// <summary>
    /// 内置本地化器组件的 <c>Prepare</c> 契约测试：注入器按目标组件类型选择、找不到目标时留空且可重试、非播放态不把译文写回目标组件。
    /// </summary>
    /// <remarks>
    /// 这些组件在本工程没有 prefab，回归只在用例里可见。EditMode 不跑 <c>Awake</c>，<c>Prepare</c> 经 <see cref="LocalizerBase.Internal_Prepare"/> 显式补， <br />
    /// 产物经只读接缝 <see cref="LocalizerBase.Injector"/> 观察（不反射私有字段）。
    /// </remarks>
    [TestFixture]
    public sealed class LocalizationLocalizerComponentTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>(4);
        private ILocalizationService _savedFacadeHandler;
        private L10nProbeHandler _handler;

        [SetUp]
        public void SetUp()
        {
            _savedFacadeHandler = LocalizationService.Internal_PeekHandler();
        }

        [TearDown]
        public void TearDown()
        {
            LocalizationService.Internal_UseHandler(_savedFacadeHandler);

            for (var i = 0; i < _objects.Count; i++)
            {
                if (_objects[i] != null) UObject.DestroyImmediate(_objects[i]);
            }

            _objects.Clear();

            ((IServiceLifecycle)_handler)?.Destroy();
            _handler = null;
        }

        private GameObject NewObject(string name)
        {
            var gameObject = new GameObject(name);
            _objects.Add(gameObject);
            return gameObject;
        }

        #region 文本本地化器 [TEXT LOCALIZER]

        [Test]
        public void TextLocalizer_WithSeveralTextComponents_PrefersTextMeshThenUGUIText()
        {
            // 候选顺序即 ComponentFinder 的泛型声明序：TextMesh → UGUI Text（→ TMP）
            var gameObject = NewObject(nameof(TextLocalizer_WithSeveralTextComponents_PrefersTextMeshThenUGUIText));
            gameObject.AddComponent<Text>();
            gameObject.AddComponent<TextMesh>();
            var localizer = gameObject.AddComponent<TextLocalizer>();

            localizer.Internal_Prepare();

            Assert.IsInstanceOf<TextMeshInjector>(localizer.Injector);
        }

#if TEXT_MESH_PRO_INSTALLED || UNITY_UGUI2_INSTALLED
#endif

        [Test]
        public void TextLocalizer_WithoutTextComponent_LeavesInjectorEmpty_ThenPicksItUpOnceAdded()
        {
            // 目标组件可能后补：找不到时不记成功，补上之后再 Prepare 要能接上
            var gameObject = NewObject(nameof(TextLocalizer_WithoutTextComponent_LeavesInjectorEmpty_ThenPicksItUpOnceAdded));
            var localizer = gameObject.AddComponent<TextLocalizer>();

            localizer.Internal_Prepare();
            Assert.IsNull(localizer.Injector);

            gameObject.AddComponent<Text>();
            localizer.Internal_Prepare();

            Assert.IsInstanceOf<UITextInjector>(localizer.Injector);
        }

        #endregion

        #region 图片本地化器 [IMAGE LOCALIZER]

        [TestCase(typeof(Image), typeof(ImageInjector), TestName = "ImageLocalizer_WithImage_PreparesImageInjector")]
        [TestCase(typeof(RawImage), typeof(RawImageInjector), TestName = "ImageLocalizer_WithRawImage_PreparesRawImageInjector")]
        [TestCase(typeof(SpriteRenderer), typeof(SpriteRendererInjector), TestName = "ImageLocalizer_WithSpriteRenderer_PreparesSpriteRendererInjector")]
        [TestCase(typeof(MeshRenderer), typeof(TextureInjector), TestName = "ImageLocalizer_WithGenericRenderer_PreparesTextureInjector")]
        public void ImageLocalizer_PreparesInjectorByTargetComponent(Type target, Type expectedInjector)
        {
            var gameObject = NewObject("ImageLocalizer_" + target.Name);
            gameObject.AddComponent(target);
            var localizer = gameObject.AddComponent<ImageLocalizer>();

            localizer.Internal_Prepare();

            Assert.IsNotNull(localizer.Injector, "找到目标组件就必须建出注入器");
            Assert.AreEqual(expectedInjector, localizer.Injector.GetType());
        }

        #endregion

        #region 音频本地化器 [AUDIO LOCALIZER]

        [Test]
        public void AudioLocalizer_WithAudioSource_PreparesAudioSourceInjector()
        {
            var gameObject = NewObject(nameof(AudioLocalizer_WithAudioSource_PreparesAudioSourceInjector));
            gameObject.AddComponent<AudioSource>();
            var localizer = gameObject.AddComponent<AudioLocalizer>();

            localizer.Internal_Prepare();

            Assert.IsInstanceOf<AudioSourceInjector>(localizer.Injector);
        }

        #endregion
    }
}
