using System;
using Moirai.Atropos.Debugger;
using UnityEngine;
using UnityEngine.UIElements;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音频服务调试视图（原生 UI Toolkit，由音频后端实现 <see cref="IServiceDebuggerPanels"/> 自动登记进游戏内调试器 "Profiler/Audio"）。
    /// </summary>
    /// <remarks>提供主音量与各音轨（枚举全量生成）的音量/静音/暂停/恢复/停止实时控制，并支持写入音频设置。</remarks>
    public sealed class AudioServiceDebuggerWindow : ScrollableDebuggerWindowBase
    {
        #region 构建窗口 [BUILD WINDOW]

        /// <inheritdoc />
        protected override void BuildWindow(VisualElement root)
        {
            if (!GameApp.IsAvailable<IAudioService>())
            {
                root.Add(DebuggerUI.CreateSectionTitle("Audio Service"));
                root.Add(DebuggerUI.CreateHintLabel("Audio service not ready (enter Play Mode and finish initialization)."));
                return;
            }

            VisualElement masterCard = AddSection(root, "MASTER VOLUME");
            AddMasterControls(masterCard);

            VisualElement trackCard = AddSection(root, "TRACKS");
            var values = (EAudioTrack[])Enum.GetValues(typeof(EAudioTrack));
            for (int i = 0; i < values.Length; i++)
            {
                AddTrackControls(trackCard, values[i]);
            }

            VisualElement cacheCard = AddSection(root, "CLIP CACHE");
            AddCacheControls(cacheCard);

            VisualElement settingsCard = AddSection(root, "SETTINGS");
            VisualElement settingsRow = DebuggerUI.CreateToolbarRow();
            settingsRow.Add(DebuggerUI.CreateToolbarButton("Save Settings", () => GameApp.Audio.SetSettings(), DebuggerUI.EButtonStyle.Positive));
            settingsCard.Add(settingsRow);
        }

        #endregion

        #region 私有 [PRIVATE]

        /// <summary>
        /// Clip 缓存与 Ducking 概览（条目/容量/加载中/常驻/失败冷却/留池与混音快照状态）。
        /// </summary>
        private static void AddCacheControls(VisualElement card)
        {
            // 只有 Unity 后端持有 Clip 缓存；中间件后端经事件通路播放，这里为 null
            AudioClipCache cache = (AudioService.Internal_PeekBackend() as UnityAudioBackend)?.ClipCache;
            if (cache == null)
            {
                card.Add(DebuggerUI.CreateHintLabel("Current backend holds no clip leases (middleware plays through the event path)."));
                card.Add(DebuggerUI.CreateHintLabel(StringUtility.Format("Mix snapshot {0}", AudioMixController.Current)));
                return;
            }

            card.Add(DebuggerUI.CreateHintLabel(StringUtility.Format(
                "Entries {0}/{1} · Loading {2} · Pinned {3} · Failed cooldown {4} · TTL {5:0.#}s · Default policy {6}",
                cache.Count, cache.Capacity, cache.LoadingCount, cache.PinnedCount,
                cache.FailedAddressCount, cache.Ttl, cache.DefaultPolicy)));
            card.Add(DebuggerUI.CreateHintLabel(StringUtility.Format(
                "Pooled visible {0} · Mix snapshot {1} · Ducking {2}",
                cache.PoolReadOnly.Count, AudioMixController.Current,
                AudioVoiceDucking.IsDucking ? "Dialogue taken" : "Not taken")));

            const int MaxEntryRows = 8;
            int shown = 0;
            for (var entry = cache.FirstEntry; entry != null && shown < MaxEntryRows; entry = entry.AllNext)
            {
                float idle = Time.realtimeSinceStartup - entry.LastUseTime;
                card.Add(DebuggerUI.CreateHintLabel(StringUtility.Format("  {0}  ref {1} · {2} · {3} · {4:0.0}s ago",
                    entry.Address, entry.RefCount, entry.CachePolicy,
                    entry.Loading ? "Loading" : (entry.IsLoaded ? "Loaded" : "Empty"), idle)));
                shown++;
            }

            if (cache.Count > MaxEntryRows)
            {
                card.Add(DebuggerUI.CreateHintLabel(StringUtility.Format("  …{0} more not shown", cache.Count - MaxEntryRows)));
            }

            VisualElement row = DebuggerUI.CreateToolbarRow();
            row.Add(DebuggerUI.CreateToolbarButton("Clear Cache (Keep Playing)", () => GameApp.Audio.ClearClipCache(false)));
            row.Add(DebuggerUI.CreateToolbarButton("Force Clear", () => GameApp.Audio.ClearClipCache(true), DebuggerUI.EButtonStyle.Danger));
            card.Add(row);
        }

        private void AddMasterControls(VisualElement card)
        {
            AddMasterVolumeRow(card);

            VisualElement muteRow = DebuggerUI.CreateToolbarRow();
            muteRow.style.marginRight = 0f;
            VisualElement muteToggle = DebuggerUI.CreateToggle("Mute", GameApp.Audio.MasterMute, value => GameApp.Audio.MasterMute = value);
            muteToggle.style.minHeight = 26f;
            muteRow.Add(muteToggle);
            card.Add(muteRow);

            VisualElement actionRow = DebuggerUI.CreateToolbarRow();
            actionRow.Add(DebuggerUI.CreateToolbarButton("Pause All", () => GameApp.Audio.PauseAll()));
            actionRow.Add(DebuggerUI.CreateToolbarButton("Unpause All", () => GameApp.Audio.UnpauseAll()));
            actionRow.Add(DebuggerUI.CreateToolbarButton("Stop All", () => GameApp.Audio.StopAll(), DebuggerUI.EButtonStyle.Danger));
            card.Add(actionRow);
        }

        private static void AddTrackControls(VisualElement card, EAudioTrack track)
        {
            AddTrackVolumeRow(card, track.ToString(),
                () => GameApp.Audio.GetTrackVolume(track),
                value => GameApp.Audio.SetTrackVolume(track, value));

            AddTrackPitchRow(card, track + " Pitch",
                () => GameApp.Audio.GetTrackPitch(track),
                value => GameApp.Audio.SetTrackPitch(track, value));

            VisualElement actionRow = DebuggerUI.CreateToolbarRow();
            actionRow.style.marginRight = 0f;

            VisualElement muteToggle = DebuggerUI.CreateToggle("Mute", GameApp.Audio.GetTrackMute(track), value => GameApp.Audio.SetTrackMute(track, value));
            muteToggle.style.minHeight = 26f;
            actionRow.Add(muteToggle);

            actionRow.Add(DebuggerUI.CreateToolbarButton("Pause", () => GameApp.Audio.PauseTrack(track)));
            actionRow.Add(DebuggerUI.CreateToolbarButton("Unpause", () => GameApp.Audio.UnpauseTrack(track)));
            actionRow.Add(DebuggerUI.CreateToolbarButton("Stop", () => GameApp.Audio.StopTrack(track), DebuggerUI.EButtonStyle.Danger));
            card.Add(actionRow);
        }

        private static VisualElement CreateVolumeRow(string label)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("dbg-slider-row");
            row.AddToClassList("dbg-slider-row--narrow");

            Label titleLabel = new Label(label);
            titleLabel.AddToClassList("dbg-slider-row__title");
            row.Add(titleLabel);
            return row;
        }

        private static void AddMasterVolumeRow(VisualElement card)
        {
            VisualElement row = CreateVolumeRow("Master");

            Label valueLabel = new Label(StringUtility.Format("{0:P0}", GameApp.Audio.MasterVolume));
            valueLabel.AddToClassList("dbg-slider-value");

            Slider slider = DebuggerUI.CreateSlider(0f, 1f, GameApp.Audio.MasterVolume, value =>
            {
                GameApp.Audio.MasterVolume = value;
                valueLabel.text = StringUtility.Format("{0:P0}", value);
            });
            slider.RegisterValueChangedCallback(evt => valueLabel.text = StringUtility.Format("{0:P0}", evt.newValue));

            row.Add(slider);
            row.Add(valueLabel);
            card.Add(row);
        }

        /// <summary>
        /// 音轨音量行：SliderInt 0-100%（步进 1%），映射到 0~<see cref="AudioGroupConfig.MAXIMAL_VOLUME"/>。
        /// </summary>
        private static void AddTrackVolumeRow(VisualElement card, string label, Func<float> getter, Action<float> setter)
        {
            VisualElement row = CreateVolumeRow(label);

            Label valueLabel = new Label(FormatPercent(VolumeToPercent(getter())));
            valueLabel.AddToClassList("dbg-slider-value");

            SliderInt slider = new SliderInt(0, 100)
            {
                value = VolumeToPercent(getter())
            };
            slider.style.flexGrow = 1f;
            slider.style.minHeight = 24f;
            slider.RegisterValueChangedCallback(evt =>
            {
                setter(PercentToVolume(evt.newValue));
                valueLabel.text = FormatPercent(evt.newValue);
            });

            row.Add(slider);
            row.Add(valueLabel);
            card.Add(row);
        }

        /// <summary>
        /// 音轨音高行：Slider 0.01~3，显示为倍率。
        /// </summary>
        private static void AddTrackPitchRow(VisualElement card, string label, Func<float> getter, Action<float> setter)
        {
            VisualElement row = CreateVolumeRow(label);

            Label valueLabel = new Label(StringUtility.Format("x{0:F2}", getter()));
            valueLabel.AddToClassList("dbg-slider-value");

            Slider slider = DebuggerUI.CreateSlider(AudioGroupConfig.MINIMAL_PITCH, AudioGroupConfig.MAXIMAL_PITCH, getter(), value =>
            {
                setter(value);
                valueLabel.text = StringUtility.Format("x{0:F2}", value);
            });
            slider.style.flexGrow = 1f;
            slider.style.minHeight = 24f;
            slider.RegisterValueChangedCallback(evt => valueLabel.text = StringUtility.Format("x{0:F2}", evt.newValue));

            row.Add(slider);
            row.Add(valueLabel);
            card.Add(row);
        }

        private static int VolumeToPercent(float volume)
        {
            const float max = AudioGroupConfig.MAXIMAL_VOLUME;
            return Mathf.Clamp(Mathf.RoundToInt(volume / max * 100f), 0, 100);
        }

        private static float PercentToVolume(int percent)
        {
            return percent / 100f * AudioGroupConfig.MAXIMAL_VOLUME;
        }

        private static string FormatPercent(int percent) => StringUtility.Format("{0}%", percent);

        #endregion
    }
}
