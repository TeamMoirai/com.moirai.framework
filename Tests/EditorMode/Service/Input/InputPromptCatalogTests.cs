#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using Prompts = Moirai.Atropos.Input.Prompts;

namespace Service.Input
{
    /// <summary>
    /// 按键提示目录的纯逻辑契约：文本标签替换、相邻复合索引、修饰符边界、字形设备名缓存失效，
    /// 以及绑定覆写变化后的动作索引失效。
    /// </summary>
    /// <remarks>配置字段通过 SerializedObject 写入测试自建的内存对象，不使用字段反射；OnValidate 调用属生命周期白名单。</remarks>
    [TestFixture]
    public sealed class InputPromptCatalogTests
    {
        private readonly List<UnityEngine.Object> _objects = new List<UnityEngine.Object>();
        private readonly List<Prompts.InputPromptCatalog> _catalogs = new List<Prompts.InputPromptCatalog>();
        private Texture2D _texture;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            _objects.Add(_texture);
        }

        [TearDown]
        public void TearDown()
        {
            // 目录订阅了 Input System 全局事件，用例结束必须释放，避免跨用例残留订阅
            for (int i = _catalogs.Count - 1; i >= 0; i--) _catalogs[i].Dispose();
            _catalogs.Clear();

            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                if (_objects[i] != null) UnityEngine.Object.DestroyImmediate(_objects[i]);
            }
            _objects.Clear();
        }

        /// <summary>登记目录实例， TearDown 统一释放其对 Input System 全局事件的订阅。</summary>
        private Prompts.InputPromptCatalog Track(Prompts.InputPromptCatalog catalog)
        {
            _catalogs.Add(catalog);
            return catalog;
        }

        [Test]
        public void InsertPromptSprites_MissingActionTag_FormatsMissingActionText()
        {
            var glyphMap = CreateGlyphMap("TestPad",
                new[] { "<Gamepad>/buttonSouth" }, new[] { CreateSprite("SouthIcon") });
            var asset = CreateJumpAsset("<Gamepad>/buttonSouth");
            var settings = CreateSettings(new[] { asset }, CreateGlyphCollection(glyphMap));
            var catalog = Track(new Prompts.InputPromptCatalog(settings, glyphMap));

            string result = catalog.InsertPromptSprites("Press {action:UI/Submit}", false);
            Assert.AreEqual("Press MISSING_ACTION ui/submit", result);

            string jumpText = catalog.InsertPromptSprites("Press {action:JumpTag}", false);
            Assert.AreEqual("Press MISSING_ACTION jumptag", jumpText);
        }

        [Test]
        public void InsertPromptSprites_MatchingCompactTag_PreservesTagFormat()
        {
            var glyphMap = CreateGlyphMap("TestPad",
                new[] { "<Gamepad>/buttonSouth" }, new[] { CreateSprite("SouthIcon") });
            var asset = CreateJumpAsset("<Gamepad>/buttonSouth", actionName: "Jump", mapName: "Player");
            var settings = CreateSettings(new[] { asset }, CreateGlyphCollection(glyphMap));
            var catalog = Track(new Prompts.InputPromptCatalog(settings, glyphMap));

            string result = catalog.InsertPromptSprites("Press {action:Player/Jump}", false);

            Assert.AreEqual("Press <sprite=\"Sheet\" name=\"SouthIcon\" >", result);
        }

        [Test]
        public void GetActionPathBindingSprite_AfterOverrideChange_ReflectsEffectiveBinding()
        {
            // B5：提示索引只在构造时建一次——重绑 / 读档 / 重置改写覆写后，提示必须跟随新的生效绑定
            var southIcon = CreateSprite("SouthIcon");
            var northIcon = CreateSprite("NorthIcon");
            var glyphMap = CreateGlyphMap("TestPad",
                new[] { "<Gamepad>/buttonSouth", "<Gamepad>/buttonNorth" }, new[] { southIcon, northIcon });
            var asset = CreateJumpAsset("<Gamepad>/buttonSouth", actionName: "Jump", mapName: "Player");
            // 字形表里有重复设备名：构造时告警一次，之后仅重建动作索引时不得重复告警
            var duplicateMap = CreateGlyphMap("TestPad", new[] { "<Gamepad>/buttonSouth" }, new[] { southIcon });
            var settings = CreateSettings(new[] { asset }, CreateGlyphCollection(glyphMap, duplicateMap));
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate device name"));
            var catalog = Track(new Prompts.InputPromptCatalog(settings, glyphMap));
            Assert.AreSame(southIcon, catalog.GetActionPathBindingSprite("Player/Jump", false), "前置：默认绑定的图标");

            // 曾启用过的动作表上改写覆写：引擎重新解析绑定并发 BoundControlsChanged
            asset.Enable();
            try
            {
                var jump = asset.FindAction("Player/Jump");
                jump.ApplyBindingOverride(0, "<Gamepad>/buttonNorth");
                Assert.AreSame(northIcon, catalog.GetActionPathBindingSprite("Player/Jump", false),
                    "覆写变化后提示应跟随新的生效绑定");
                Assert.IsTrue(catalog.InsertPromptSprites("{action:Player/Jump}", false).Contains("NorthIcon"),
                    "文本替换同样跟随新的生效绑定");

                jump.RemoveBindingOverride(0);
                Assert.AreSame(southIcon, catalog.GetActionPathBindingSprite("Player/Jump", false),
                    "覆写移除后提示回到默认绑定");
            }
            finally
            {
                asset.Disable();
            }

            LogAssert.NoUnexpectedReceived();
        }

        private Sprite CreateSprite(string name)
        {
            var sprite = Sprite.Create(_texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));
            sprite.name = name;
            _objects.Add(sprite);
            return sprite;
        }

        private InputActionAsset CreateJumpAsset(string binding, string actionName = "Jump", string mapName = "Player")
        {
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            _objects.Add(asset);
            var map = new InputActionMap(mapName);
            map.AddAction(actionName, InputActionType.Button, binding);
            asset.AddActionMap(map);
            return asset;
        }

        private Prompts.GlyphMap CreateGlyphMap(string deviceName, string[] paths, Sprite[] icons)
        {
            var map = ScriptableObject.CreateInstance<Prompts.GlyphMap>();
            _objects.Add(map);
            SetDeviceNames(map, string.IsNullOrEmpty(deviceName) ? Array.Empty<string>() : new[] { deviceName });

            var so = new SerializedObject(map);
            var glyphs = so.FindProperty("m_ActionGlyphs");
            Assert.IsNotNull(glyphs);
            glyphs.arraySize = paths.Length;
            so.ApplyModifiedPropertiesWithoutUndo();
            so.Update();

            for (int i = 0; i < paths.Length; i++)
            {
                var element = glyphs.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("m_ActionBindingPath").stringValue = paths[i];
                element.FindPropertyRelative("m_Icon").objectReferenceValue = icons[i];
                element.FindPropertyRelative("m_TextMeshSpriteSheetName").stringValue = "Sheet";
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return map;
        }

        private static void SetDeviceNames(Prompts.GlyphMap map, string[] names)
        {
            var so = new SerializedObject(map);
            var devices = so.FindProperty("m_DeviceGlyphs");
            Assert.IsNotNull(devices);
            devices.arraySize = names.Length;
            so.ApplyModifiedPropertiesWithoutUndo();
            so.Update();

            for (int i = 0; i < names.Length; i++)
                devices.GetArrayElementAtIndex(i).FindPropertyRelative("m_DeviceName").stringValue = names[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private Prompts.GlyphCollection CreateGlyphCollection(params Prompts.GlyphMap[] maps)
        {
            var collection = ScriptableObject.CreateInstance<Prompts.GlyphCollection>();
            _objects.Add(collection);
            var so = new SerializedObject(collection);
            var promptMaps = so.FindProperty("m_PromptMaps");
            Assert.IsNotNull(promptMaps);
            promptMaps.arraySize = maps.Length;
            for (int i = 0; i < maps.Length; i++)
                promptMaps.GetArrayElementAtIndex(i).objectReferenceValue = maps[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return collection;
        }

        private Prompts.InputSystemDevicePromptSettings CreateSettings(InputActionAsset[] assets,
            Prompts.GlyphCollection collection)
        {
            var settings = ScriptableObject.CreateInstance<Prompts.InputSystemDevicePromptSettings>();
            _objects.Add(settings);
            var so = new SerializedObject(settings);
            var assetList = so.FindProperty("m_InputActionAssets");
            Assert.IsNotNull(assetList);
            assetList.arraySize = assets.Length;
            for (int i = 0; i < assets.Length; i++)
                assetList.GetArrayElementAtIndex(i).objectReferenceValue = assets[i];
            so.FindProperty("m_GlyphCollection").objectReferenceValue = collection;
            so.FindProperty("m_PromptSpriteFormatter").stringValue =
                Prompts.InputSystemDevicePromptSettings.PROMPT_SPRITE_FORMATTER_SPRITE_PLACEHOLDER;
            so.FindProperty("m_RichTextTags").stringValue = "";
            so.ApplyModifiedPropertiesWithoutUndo();
            return settings;
        }
    }
}
#endif
