#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Moirai.Atropos.Input.Prompts
{
    /// <summary>
    /// 按键提示绑定目录：实例持有动作绑定索引、设备字形映射与活动设备状态，由静态门面持有唯一实例。
    /// </summary>
    /// <remarks>
    /// 动作索引按各动作资产的当前生效绑定建立；绑定覆写变化（重绑、重置、读档还原）或设备增删触发
    /// <see cref="InputSystem.onActionChange"/> 时立即重建动作索引，再通知订阅方刷新已显示的提示（设备字形映射只建一次）。 <br />
    /// 仅允许主线程同步调用；复用缓冲非重入，调用方不得在外部回调中重入本实例查询。
    /// </remarks>
    internal sealed class InputPromptCatalog
    {
        private static readonly Regex s_ActionTagRegex = new Regex(
            $@"\{InputSystemDevicePromptSettings.OPEN_TAG}(.*?)\{InputSystemDevicePromptSettings.CLOSE_TAG}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly InputSystemDevicePromptSettings _settings;
        private readonly GlyphMap _platformDeviceOverride;
        private Dictionary<string, List<ActionBindingMapEntry>> _actionBindingMap = new Dictionary<string, List<ActionBindingMapEntry>>(StringComparer.Ordinal);
        private readonly Dictionary<string, GlyphMap> _deviceDataBindingMap = new Dictionary<string, GlyphMap>(StringComparer.Ordinal);
        private readonly List<ActionGlyph> _promptScratch = new List<ActionGlyph>(16);
        private readonly List<InputDevice> _deviceScratch = new List<InputDevice>(16);
        private readonly StringBuilder _textScratch = new StringBuilder(256);
        private readonly StringBuilder _tagScratch = new StringBuilder(128);
        private InputDevice _activeDevice;

        /// <summary>绑定变化使动作索引重建后触发；供已显示的提示刷新。</summary>
        internal event Action onBindingsChanged;

        internal InputDevice ActiveDevice => _activeDevice;

        internal InputPromptCatalog(InputSystemDevicePromptSettings settings, GlyphMap platformDeviceOverride = null)
        {
            _settings = settings;
            _platformDeviceOverride = platformDeviceOverride;
            BuildActionBindingMap();
            BuildDeviceBindingMap();
            FindDefaultDevice();
            InputSystem.onActionChange += HandleActionChange;
        }

        /// <summary>
        /// 释放对 Input System 全局事件的订阅；目录弃用后必须调用。
        /// </summary>
        internal void Dispose()
        {
            InputSystem.onActionChange -= HandleActionChange;
            onBindingsChanged = null;
        }

        private void HandleActionChange(object actionOrMap, InputActionChange change)
        {
            // 覆写改写后引擎对曾启用过的动作表立即重新解析（当前停用也不例外）；先重建索引再通知，
            // 订阅组件在回调里立即查询时读到新绑定，且不会把重建推迟到可能占用复用缓冲的查询栈内
            if (change != InputActionChange.BoundControlsChanged) return;

            BuildActionBindingMap();
            onBindingsChanged?.Invoke();
        }

        internal bool HandleButtonPressed(InputControl button)
        {
            if (button == null || _activeDevice == button.device) return false;
            _activeDevice = button.device;
            return true;
        }

        internal bool HandleDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (device != _activeDevice) return false;
            if (change != InputDeviceChange.Disconnected && change != InputDeviceChange.Removed) return false;

            FindDefaultDevice();
            return true;
        }

        internal string InsertPromptSprites(string inputText, bool isComposite)
        {
            if (string.IsNullOrEmpty(inputText) || inputText.IndexOf('{') < 0) return inputText;

            var matches = s_ActionTagRegex.Matches(inputText);
            if (matches.Count == 0) return inputText;

            _textScratch.Length = 0;
            try
            {
                _textScratch.EnsureCapacity(inputText.Length);
                string formatter = _settings != null ? _settings.PromptSpriteFormatter : null;
                if (string.IsNullOrEmpty(formatter))
                    formatter = InputSystemDevicePromptSettings.PROMPT_SPRITE_FORMATTER_SPRITE_PLACEHOLDER;
                formatter = formatter.Replace(InputSystemDevicePromptSettings.PROMPT_SPRITE_FORMATTER_SPRITE_PLACEHOLDER, "{0}");

                int lastIndex = 0;
                for (int i = 0; i < matches.Count; i++)
                {
                    var match = matches[i];
                    _textScratch.Append(inputText, lastIndex, match.Index - lastIndex);

                    string actionName = match.Groups[1].Value.Trim();
                    string spriteTags = GetActionPathBindingTextSpriteTags(actionName, isComposite);
                    _textScratch.Append(string.Format(formatter, spriteTags));

                    lastIndex = match.Index + match.Length;
                }

                _textScratch.Append(inputText, lastIndex, inputText.Length - lastIndex);
                return _textScratch.ToString();
            }
            finally
            {
                _textScratch.Length = 0;
            }
        }

        internal Sprite GetActionPathBindingSprite(string inputTag, bool isComposite)
        {
            if (_platformDeviceOverride == null)
            {
                if (_activeDevice == null) return null;
                if (!_deviceDataBindingMap.ContainsKey(_activeDevice.name))
                    return _settings.GlyphCollection?.DisconnectGlyph?.Icon;
            }

            if (inputTag == null) return _settings.GlyphCollection?.NullGlyph?.Icon;
            string modifier = ExtractModifier(ref inputTag);
            // Whole-string casing preserves supplementary Unicode and current-culture semantics.
            string lowerCaseTag = inputTag.ToLower();
            if (!_actionBindingMap.TryGetValue(lowerCaseTag, out var entries))
                return _settings.GlyphCollection?.NullGlyph?.Icon;

            GlyphMap validDevice = ResolveGlyphMap();
            if (validDevice == null) return _settings.GlyphCollection?.UnboundGlyph?.Icon;

            _promptScratch.Clear();
            try
            {
                CollectMatchingPrompts(entries, validDevice, modifier, isComposite);
                if (_promptScratch.Count == 0) return _settings.GlyphCollection?.UnboundGlyph?.Icon;
                return _promptScratch[0].Icon;
            }
            finally
            {
                _promptScratch.Clear();
            }
        }

        internal Sprite GetDeviceSprite(string spriteName)
        {
            GlyphMap validDevice;
            if (_platformDeviceOverride != null)
            {
                validDevice = _platformDeviceOverride;
            }
            else
            {
                if (_activeDevice == null) return null;
                var activeDeviceName = _activeDevice.name;
                if (!_deviceDataBindingMap.TryGetValue(activeDeviceName, out validDevice))
                {
                    LogUtility.Error($"MISSING_DEVICE_ENTRIES '{activeDeviceName}'");
                    return null;
                }
            }

            var deviceGlyphs = validDevice.DeviceGlyphs;
            if (deviceGlyphs == null) return null;
            for (int i = 0; i < deviceGlyphs.Length; i++)
            {
                var sprite = deviceGlyphs[i];
                if (sprite != null && string.Equals(sprite.DeviceName, spriteName, StringComparison.CurrentCultureIgnoreCase))
                    return sprite.DeviceSprite;
            }
            return null;
        }

        /// <summary>
        /// 生成动作标签对应的 TMP sprite 文本，找不到匹配项时返回既有兜底提示文本。
        /// </summary>
        private string GetActionPathBindingTextSpriteTags(string inputTag, bool isComposite)
        {
            if (_platformDeviceOverride == null)
            {
                if (_activeDevice == null) return "NO_ACTIVE_DEVICE";
                var activeDeviceName = _activeDevice.name;
                if (!_deviceDataBindingMap.ContainsKey(activeDeviceName))
                {
                    return FormatFallbackGlyphTag(_settings.GlyphCollection?.DisconnectGlyph)
                        ?? $"MISSING_DEVICE_ENTRIES '{activeDeviceName}'";
                }
            }

            if (inputTag == null)
                return FormatFallbackGlyphTag(_settings.GlyphCollection?.NullGlyph) ?? "MISSING_ACTION ";

            string modifier = ExtractModifier(ref inputTag);
            // Whole-string casing preserves supplementary Unicode and current-culture semantics.
            string lowerCaseTag = inputTag.ToLower();
            if (!_actionBindingMap.TryGetValue(lowerCaseTag, out var entries))
            {
                return FormatFallbackGlyphTag(_settings.GlyphCollection?.NullGlyph)
                    ?? $"MISSING_ACTION {lowerCaseTag}";
            }

            GlyphMap validDevice = ResolveGlyphMap();
            if (validDevice == null)
            {
                return FormatFallbackGlyphTag(_settings.GlyphCollection?.UnboundGlyph)
                    ?? $"MISSING_PROMPT '{inputTag}'";
            }

            _promptScratch.Clear();
            _tagScratch.Length = 0;
            try
            {
                CollectMatchingPrompts(entries, validDevice, modifier, isComposite);
                if (_promptScratch.Count == 0)
                {
                    return FormatFallbackGlyphTag(_settings.GlyphCollection?.UnboundGlyph)
                        ?? $"MISSING_PROMPT '{inputTag}'";
                }

                string richTextTags = _settings.RichTextTags;
                for (int i = 0; i < _promptScratch.Count; i++)
                {
                    PromptGlyph targetPrompt = _promptScratch[i];
                    if (targetPrompt == null || targetPrompt.Icon == null)
                        targetPrompt = _settings.GlyphCollection?.NullGlyph;
                    if (targetPrompt?.Icon == null) continue;

                    _tagScratch.Append("<sprite=\"");
                    _tagScratch.Append(targetPrompt.TextMeshSpriteSheetName);
                    _tagScratch.Append("\" name=\"");
                    _tagScratch.Append(targetPrompt.Icon.name);
                    _tagScratch.Append("\" ");
                    _tagScratch.Append(richTextTags);
                    _tagScratch.Append('>');
                }
                return _tagScratch.ToString();
            }
            finally
            {
                _promptScratch.Clear();
                _tagScratch.Length = 0;
            }
        }

        /// <summary>
        /// 解析当前生效的字形映射（平台覆盖优先，其次活动设备名）。
        /// </summary>
        private GlyphMap ResolveGlyphMap()
        {
            if (_platformDeviceOverride != null) return _platformDeviceOverride;
            if (_activeDevice == null) return null;
            _deviceDataBindingMap.TryGetValue(_activeDevice.name, out var validDevice);
            return validDevice;
        }

        private string FormatFallbackGlyphTag(PromptGlyph prompt)
        {
            if (prompt?.Icon == null || string.IsNullOrEmpty(prompt.TextMeshSpriteSheetName)) return null;
            return $"<sprite=\"{prompt.TextMeshSpriteSheetName}\" name=\"{prompt.Icon.name}\" {_settings.RichTextTags}>";
        }

        /// <summary>
        /// 按原 clearBeforeAdd / findComposite 语义收集匹配字形到目标列表。
        /// </summary>
        private void CollectMatchingPrompts(List<ActionBindingMapEntry> entries, GlyphMap validDevice, string modifier, bool isComposite)
        {
            var glyphs = validDevice.ActionGlyphs;
            if (glyphs == null || entries == null) return;

            bool hasModifier = !string.IsNullOrEmpty(modifier);
            for (int i = 0; i < entries.Count; i++)
            {
                var actionBinding = entries[i];
                if (actionBinding == null) continue;

                ActionGlyph matchingPrompt = null;
                bool findComposite = false;
                if (actionBinding.IsComposite)
                {
                    if (isComposite)
                    {
                        matchingPrompt = FindGlyph(glyphs, actionBinding.CompositeName);
                        findComposite = matchingPrompt != null;
                        if (findComposite) _promptScratch.Clear();
                    }

                    if (matchingPrompt == null && hasModifier)
                    {
                        string bindingPath = GetModifiedCompositeSegment(actionBinding.CompositeName, modifier);
                        if (bindingPath != null)
                        {
                            matchingPrompt = FindGlyph(glyphs, bindingPath);
                            if (matchingPrompt != null) _promptScratch.Clear();
                        }
                    }
                }

                string usage = actionBinding.Usage;
                if (matchingPrompt == null && string.IsNullOrEmpty(usage))
                {
                    matchingPrompt = FindGlyph(glyphs, actionBinding.BindingPath);
                }
                else if (matchingPrompt == null)
                {
                    matchingPrompt = FindGlyphByUsage(glyphs, usage);
                }

                if (matchingPrompt != null)
                {
                    _promptScratch.Add(matchingPrompt);
                    if (findComposite) break;
                }
            }
        }

        private static ActionGlyph FindGlyph(ActionGlyph[] glyphs, string path)
        {
            for (int i = 0; i < glyphs.Length; i++)
            {
                var glyph = glyphs[i];
                if (glyph != null && string.Equals(glyph.ActionBindingPath, path, StringComparison.CurrentCultureIgnoreCase))
                    return glyph;
            }
            return null;
        }

        private ActionGlyph FindGlyphByUsage(ActionGlyph[] glyphs, string usage)
        {
            _deviceScratch.Clear();
            try
            {
                if (_activeDevice != null) _deviceScratch.Add(_activeDevice);
                var devices = InputSystem.devices;
                for (int i = 0; i < devices.Count; i++)
                {
                    var device = devices[i];
                    if (device != null && device != _activeDevice) _deviceScratch.Add(device);
                }

                for (int d = 0; d < _deviceScratch.Count; d++)
                {
                    var controls = _deviceScratch[d].allControls;
                    for (int c = 0; c < controls.Count; c++)
                    {
                        var control = controls[c];
                        var usages = control.usages;
                        for (int u = 0; u < usages.Count; u++)
                        {
                            if (!string.Equals(usages[u].ToString(), usage, StringComparison.CurrentCultureIgnoreCase))
                                continue;

                            var found = FindGlyphByControlName(glyphs, control.name);
                            if (found != null) return found;
                        }
                    }
                }
                return null;
            }
            finally
            {
                _deviceScratch.Clear();
            }
        }

        private static ActionGlyph FindGlyphByControlName(ActionGlyph[] glyphs, string controlName)
        {
            for (int i = 0; i < glyphs.Length; i++)
            {
                var glyph = glyphs[i];
                string path = glyph?.ActionBindingPath;
                if (path == null) continue;

                int slashIndex = path.LastIndexOf('/');
                int segmentStart = slashIndex >= 0 ? slashIndex + 1 : 0;
                int segmentLength = path.Length - segmentStart;
                if (segmentLength == controlName.Length &&
                    string.Compare(path, segmentStart, controlName, 0, segmentLength, StringComparison.CurrentCultureIgnoreCase) == 0)
                    return glyph;
            }
            return null;
        }

        private static string ExtractUsage(string actionBindingPath)
        {
            if (string.IsNullOrEmpty(actionBindingPath) || actionBindingPath.Length < 4) return string.Empty;
            return actionBindingPath.IndexOf("*/{", StringComparison.Ordinal) >= 0
                ? actionBindingPath.Substring(3, actionBindingPath.Length - 4)
                : string.Empty;
        }

        private static string ExtractModifier(ref string actionName)
        {
            int i = actionName.IndexOf(':');
            if (i <= 0) return string.Empty;
            string result = actionName.Substring(i + 1);
            actionName = actionName.Substring(0, i);
            return result.Trim();
        }

        private static string GetModifiedCompositeSegment(string compositeName, string modifier)
        {
            if (string.IsNullOrEmpty(compositeName)) return null;

            int targetIndex;
            if (string.Equals(modifier, "neg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(modifier, "up", StringComparison.OrdinalIgnoreCase))
                targetIndex = 0;
            else if (string.Equals(modifier, "pos", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(modifier, "down", StringComparison.OrdinalIgnoreCase))
                targetIndex = 1;
            else if (string.Equals(modifier, "left", StringComparison.OrdinalIgnoreCase))
                targetIndex = 2;
            else if (string.Equals(modifier, "right", StringComparison.OrdinalIgnoreCase))
                targetIndex = 3;
            else
                return compositeName;

            int start = 0;
            int current = 0;
            for (int i = 0; i <= compositeName.Length; i++)
            {
                if (i != compositeName.Length && compositeName[i] != '+') continue;
                if (current == targetIndex) return compositeName.Substring(start, i - start);
                current++;
                start = i + 1;
            }
            return null;
        }

        private void FindDefaultDevice()
        {
            _activeDevice = null;
            var priority = _settings?.DefaultDevicePriority;
            if (priority == null) return;

            var devices = InputSystem.devices;
            for (int p = 0; p < priority.Count; p++)
            {
                var deviceType = priority[p];
                for (int d = 0; d < devices.Count; d++)
                {
                    if (DeviceMatchesType(devices[d], deviceType))
                    {
                        _activeDevice = devices[d];
                        return;
                    }
                }
            }
        }

        private static bool DeviceMatchesType(InputDevice device, InputDeviceType type)
        {
            return type switch
            {
                InputDeviceType.Mouse => device is Mouse,
                InputDeviceType.Keyboard => device is Keyboard,
                InputDeviceType.GamePad => device is Gamepad,
                InputDeviceType.Touchscreen => device is Touchscreen,
                _ => false
            };
        }

        /// <summary>
        /// 按各动作资产的当前生效绑定重建动作索引（覆写变化后调用）。
        /// </summary>
        private void BuildActionBindingMap()
        {
            _actionBindingMap = new Dictionary<string, List<ActionBindingMapEntry>>(StringComparer.Ordinal);

            var actionAssets = _settings?.InputActionAssets;
            if (actionAssets == null) return;

            for (int a = 0; a < actionAssets.Count; a++)
            {
                var inputActionAsset = actionAssets[a];
                if (inputActionAsset == null) continue;
                var allActionMaps = inputActionAsset.actionMaps;
                for (int m = 0; m < allActionMaps.Count; m++)
                {
                    BuildActionMapEntries(allActionMaps[m]);
                }
            }
        }

        /// <summary>
        /// 建立设备名到字形映射的索引；设备字形配置在运行期不变，只建一次。
        /// </summary>
        private void BuildDeviceBindingMap()
        {
            _deviceDataBindingMap.Clear();

            var promptMaps = _settings?.GlyphCollection?.PromptMaps;
            if (promptMaps == null) return;
            for (int i = 0; i < promptMaps.Length; i++)
            {
                var devicePromptData = promptMaps[i];
                if (devicePromptData == null) continue;
                var deviceNames = devicePromptData.DeviceNames;
                for (int n = 0; n < deviceNames.Length; n++)
                {
                    var deviceName = deviceNames[n];
                    if (_deviceDataBindingMap.ContainsKey(deviceName))
                    {
                        LogUtility.Warning($"Duplicate device name found in InputSystemDevicePromptSettings: {deviceName}. Check your config");
                    }
                    else
                    {
                        _deviceDataBindingMap.Add(deviceName, devicePromptData);
                    }
                }
            }
        }

        private void BuildActionMapEntries(InputActionMap actionMap)
        {
            if (actionMap == null) return;
            var bindings = actionMap.bindings;

            // 第一遍：非复合头绑定（含复合部件），保持原顺序在前
            for (int i = 0; i < bindings.Count; i++)
            {
                var binding = bindings[i];
                if (binding.isComposite) continue;

                string bindingPath = binding.effectivePath;
                var entry = new ActionBindingMapEntry
                {
                    BindingPath = bindingPath,
                    IsComposite = false,
                    IsPartOfComposite = binding.isPartOfComposite,
                    CompositeName = binding.name,
                    Usage = ExtractUsage(bindingPath),
                };
                AddEntry($"{actionMap.name}/{binding.action}", entry);
            }

            // 第二遍：按部件聚合复合绑定，遇到下一个复合头先结算上一组，避免相邻复合串路径
            var partsBuilder = new StringBuilder(128);
            string currentActionKey = null;
            string headerEffectivePath = string.Empty;
            bool hasCompositeHeader = false;

            for (int i = 0; i < bindings.Count; i++)
            {
                var binding = bindings[i];
                if (binding.isPartOfComposite)
                {
                    if (partsBuilder.Length > 0) partsBuilder.Append('+');
                    // 按生效路径聚合：部件重绑后带修饰符的标签（:up 等）才会取到新键的图标
                    partsBuilder.Append(binding.effectivePath);
                    if (currentActionKey == null) currentActionKey = $"{actionMap.name}/{binding.action}";
                    if (!hasCompositeHeader) headerEffectivePath = binding.effectivePath;

                    if (i == bindings.Count - 1)
                    {
                        FlushCompositeEntry(currentActionKey, headerEffectivePath, partsBuilder);
                        partsBuilder.Length = 0;
                        currentActionKey = null;
                        headerEffectivePath = string.Empty;
                        hasCompositeHeader = false;
                    }
                }
                else
                {
                    if (partsBuilder.Length > 0)
                    {
                        FlushCompositeEntry(currentActionKey, headerEffectivePath, partsBuilder);
                        partsBuilder.Length = 0;
                        currentActionKey = null;
                        headerEffectivePath = string.Empty;
                        hasCompositeHeader = false;
                    }

                    if (binding.isComposite)
                    {
                        headerEffectivePath = binding.effectivePath;
                        hasCompositeHeader = true;
                    }
                }
            }
        }

        private void FlushCompositeEntry(string actionKey, string headerEffectivePath, StringBuilder partsBuilder)
        {
            if (string.IsNullOrEmpty(actionKey) || partsBuilder.Length == 0) return;
            var entry = new ActionBindingMapEntry
            {
                BindingPath = headerEffectivePath,
                IsComposite = true,
                IsPartOfComposite = false,
                CompositeName = partsBuilder.ToString(),
                Usage = ExtractUsage(headerEffectivePath),
            };
            AddEntry(actionKey, entry);
        }

        private void AddEntry(string key, ActionBindingMapEntry entry)
        {
            key = key.ToLower();
            if (_actionBindingMap.TryGetValue(key, out var list)) list.Add(entry);
            else _actionBindingMap.Add(key, new List<ActionBindingMapEntry> { entry });
        }
    }
}
#endif
