#if ENABLE_INPUT_SYSTEM
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace Moirai.Atropos.Input.Prompts
{
    /// <summary>
    /// 输入设备提示门面：持有当前提示目录实例并桥接 Input System 的全局按键与设备事件。
    /// </summary>
    public static class InputDevicePromptSystem
    {
        /// <summary>当前是否已初始化。</summary>
        private static bool s_Initialized;

        /// <summary>是否已尝试过初始化——失败后不再重复尝试，避免每次调用重复刷告警。</summary>
        private static bool s_InitializeAttempted;

        /// <summary>设置文件。</summary>
        private static InputSystemDevicePromptSettings s_Settings;

        /// <summary>平台覆盖字形映射。</summary>
        private static GlyphMap s_PlatformDeviceOverride;

        /// <summary>提示目录实例。</summary>
        private static InputPromptCatalog s_Catalog;

        /// <summary>当活动设备更改时委派。</summary>
        public static Action<InputDevice> OnActiveDeviceChanged = delegate { };

        /// <summary>当绑定变化（重绑、重置、读档还原覆写）时委派：已显示的按键提示需重新取图标。</summary>
        public static Action OnBindingsChanged = delegate { };

        /// <summary>输入系统上按钮按下的事件侦听器。</summary>
        private static IDisposable s_EventListener;

        /// <summary>
        /// 获取平台覆盖的按键提示映射；未配置平台覆盖时返回 false。
        /// </summary>
        public static bool GetPlatformDeviceOverride(out GlyphMap inputDevice)
        {
            if (s_PlatformDeviceOverride != null)
            {
                inputDevice = s_PlatformDeviceOverride;
                return true;
            }

            if (s_Settings == null)
            {
                inputDevice = null;
                return false;
            }

            var platform = Application.platform;
            var overrides = s_Settings.RuntimePlatformsOverride;
            if (overrides != null)
            {
                for (int i = 0; i < overrides.Count; i++)
                {
                    var platformOverride = overrides[i];
                    if (platformOverride != null && platformOverride.platform == platform)
                    {
                        inputDevice = platformOverride.devicePromptData;
                        return true;
                    }
                }
            }

            inputDevice = null;
            return false;
        }

        /// <summary>
        /// 初始化数据结构和加载设置，首次使用时调用。
        /// </summary>
        private static void Initialize()
        {
            s_InitializeAttempted = true;
            LogUtility.Info("Initialising InputDevicePromptSystem");
            s_Settings = InputSystemDevicePromptSettings.Instance;

            if (s_Settings == null)
            {
                LogUtility.Warning("InputSystemDevicePromptSettings missing");
                return;
            }

            if (s_Settings.GlyphCollection == null)
            {
                LogUtility.Warning("Glyph Collection missing");
                return;
            }

            if (s_Settings.PromptSpriteFormatter == null ||
                !s_Settings.PromptSpriteFormatter.Contains(InputSystemDevicePromptSettings.PROMPT_SPRITE_FORMATTER_SPRITE_PLACEHOLDER))
            {
                LogUtility.Error($"{nameof(InputSystemDevicePromptSettings.PromptSpriteFormatter)} must include {InputSystemDevicePromptSettings.PROMPT_SPRITE_FORMATTER_SPRITE_PLACEHOLDER} or no sprites will be shown.");
            }

            GetPlatformDeviceOverride(out s_PlatformDeviceOverride);
            s_Catalog = new InputPromptCatalog(s_Settings, s_PlatformDeviceOverride);
            s_Catalog.onBindingsChanged += HandleBindingsChanged;

            s_EventListener = InputSystem.onAnyButtonPress.Call(OnButtonPressed);
            InputSystem.onDeviceChange += OnDeviceChange;
            s_Initialized = true;
        }

        private static void EnsureInitialized()
        {
            if (s_Initialized || s_InitializeAttempted) return;
            Initialize();
        }

        /// <summary>
        /// 释放事件订阅并清空提示目录状态。
        /// </summary>
        public static void Shutdown()
        {
            s_EventListener?.Dispose();
            s_EventListener = null;
            InputSystem.onDeviceChange -= OnDeviceChange;

            if (s_Catalog != null)
            {
                s_Catalog.onBindingsChanged -= HandleBindingsChanged;
                s_Catalog.Dispose();
                s_Catalog = null;
            }

            s_PlatformDeviceOverride = null;
            s_Settings = null;
            s_Initialized = false;
            s_InitializeAttempted = false;
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsForDomainReloadDisabled()
        {
            Shutdown();
        }
#endif

        private static void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (s_Catalog != null && s_Catalog.HandleDeviceChange(device, change))
                OnActiveDeviceChanged?.Invoke(s_Catalog.ActiveDevice);
        }

        private static void HandleBindingsChanged()
        {
            OnBindingsChanged?.Invoke();
        }

        /// <summary>
        /// 将给定字符串中的标记替换为 TMPPro 字符串以插入设备提示 sprite。
        /// </summary>
        /// <param name="inputText">包含动作标记的原始文本。</param>
        /// <param name="isComposite">如果按键动作为复合，是否尝试获取合成后的图标。</param>
        /// <returns>替换后的富文本字符串。</returns>
        public static string InsertPromptSprites(string inputText, bool isComposite)
        {
            EnsureInitialized();
            if (!s_Initialized || s_Catalog == null) return "InputSystemDevicePrompt Settings missing - please create using menu item 'Window/Input System Device Prompts/Create Settings'";
            return s_Catalog.InsertPromptSprites(inputText, isComposite);
        }

        /// <summary>
        /// 获取给定输入标签的第一个匹配精灵。
        /// </summary>
        /// <param name="inputTag">动作标签（例如 Player/Jump，可带 :修饰符）。</param>
        /// <param name="isComposite">如果按键动作为复合，是否尝试获取合成后的图标。</param>
        /// <returns>匹配的 Sprite，无法解析时为兜底图标或 null。</returns>
        public static Sprite GetActionPathBindingSprite(string inputTag, bool isComposite)
        {
            EnsureInitialized();
            if (!s_Initialized || s_Catalog == null) return null;
            return s_Catalog.GetActionPathBindingSprite(inputTag, isComposite);
        }

        /// <summary>
        /// 获取给定自定义名称在当前设备上的匹配设备图标。
        /// </summary>
        /// <param name="spriteName">设备字形条目名。</param>
        /// <returns>匹配的设备图标，找不到时为 null。</returns>
        public static Sprite GetDeviceSprite(string spriteName)
        {
            EnsureInitialized();
            if (!s_Initialized || s_Catalog == null) return null;
            return s_Catalog.GetDeviceSprite(spriteName);
        }

        private static void OnButtonPressed(InputControl button)
        {
            if (s_Catalog != null && s_Catalog.HandleButtonPressed(button))
                OnActiveDeviceChanged?.Invoke(s_Catalog.ActiveDevice);
        }
    }
}
#endif
