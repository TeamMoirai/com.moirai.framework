using System;
using UnityEngine;
using UnityEngine.UIElements;
using Moirai.Atropos;

namespace Moirai.Atropos.Debugger
{
    /// <summary>
    /// 游戏应用设置窗口：FrameRate / GameSpeed 实时控制与本地设置键值清单。
    /// </summary>
    public sealed class GameAppInformationWindow : PollingDebuggerWindowBase
    {
        #region 常量 [CONSTANTS]

        private static readonly float[] s_GameSpeedPresets = { 0f, 0.01f, 0.1f, 0.25f, 0.5f, 1f, 1.5f, 2f, 4f, 8f };

        // 0x 是"定格"而不是"暂停"：它只把期望速度调到 0，IsGamePaused 仍为 false
        private static readonly string[] s_GameSpeedLabels = { "0x Freeze", "0.01x", "0.1x", "0.25x", "0.5x", "1x", "1.5x", "2x", "4x", "8x" };

        private const int MIN_FRAME_RATE = 1;
        private const int MAX_FRAME_RATE = 300;

        #endregion

        #region 构造 [CONSTRUCTOR]

        /// <summary>
        /// 初始化游戏应用设置窗口的新实例。
        /// </summary>
        public GameAppInformationWindow() : base(1f)
        {
        }

        #endregion

        #region 构建窗口 [BUILD WINDOW]

        /// <inheritdoc />
        protected override void BuildWindow(VisualElement root)
        {
            BuildRuntimeControls(root);
            BuildSettingStore(root);
        }

        #endregion

        #region 分区 [SECTIONS]

        private void BuildRuntimeControls(VisualElement root)
        {
            VisualElement card = AddSection(root, "RUNTIME CONTROLS");

            // 暂停与冻结是两件事，只给一行必然被误读：前者是 PauseGame 的引用计数，后者是引擎实况
            AddRow(card, "Is Paused",
                GameApp.IsGamePaused ? StringUtility.Format("Yes (depth {0})", GameApp.PauseDepth) : "No");
            AddRow(card, "Time Frozen", Time.timeScale <= 0f ? "Frozen" : "Running");

            AddRow(card, "Framework", GameApp.IsShutdown ? "Shutdown" : "Active");

            card.Add(BuildFrameRateRow());
            card.Add(BuildGameSpeedRow());

            VisualElement presetRow = DebuggerUI.CreateToolbarRow();
            for (int i = 0; i < s_GameSpeedPresets.Length; i++)
            {
                int index = i;
                presetRow.Add(DebuggerUI.CreateActionButton(s_GameSpeedLabels[i], () =>
                {
                    GameApp.GameSpeed = s_GameSpeedPresets[index];
                    Rebuild();
                }, IsSelectedSpeed(s_GameSpeedPresets[i]) ? DebuggerUI.EButtonStyle.Active : DebuggerUI.EButtonStyle.Default));
            }

            card.Add(presetRow);
        }

        private void BuildSettingStore(VisualElement root)
        {
            VisualElement card = AddSection(root, "SETTING STORE");
            int count = GameSettings.Count;
            if (count < 0)
            {
                card.Add(DebuggerUI.CreateHintLabel("<Unknown>"));
                return;
            }

            AddRow(card, "Count", count.ToString());
            if (count > 0)
            {
                string[] settingNames = GameSettings.GetAllSettingNames();
                for (int i = 0; i < settingNames.Length; i++)
                {
                    AddRow(card, settingNames[i], GameSettings.GetString(settingNames[i]));
                }
            }

            VisualElement buttonRow = DebuggerUI.CreateToolbarRow();
            buttonRow.Add(DebuggerUI.CreateActionButton("Save Settings", () => GameSettings.Save(), DebuggerUI.EButtonStyle.Positive));
            buttonRow.Add(DebuggerUI.CreateActionButton("Remove All Settings", () =>
            {
                GameSettings.RemoveAllSettings();
                Rebuild();
            }, DebuggerUI.EButtonStyle.Danger));
            card.Add(buttonRow);
        }

        #endregion

        #region 私有 [PRIVATE]

        private static VisualElement BuildFrameRateRow()
        {
            VisualElement row = NewSliderRow("Frame Rate");

            SliderInt slider = new SliderInt(MIN_FRAME_RATE, MAX_FRAME_RATE)
            {
                value = GameApp.FrameRate
            };
            slider.style.flexGrow = 1f;
            slider.style.minHeight = 24f;

            Label valueLabel = NewSliderValueLabel();
            valueLabel.text = StringUtility.Format("{0} FPS", GameApp.FrameRate);
            slider.RegisterValueChangedCallback(evt =>
            {
                GameApp.FrameRate = evt.newValue;
                valueLabel.text = StringUtility.Format("{0} FPS", evt.newValue);
            });

            row.Add(slider);
            row.Add(valueLabel);
            return row;
        }

        private static VisualElement BuildGameSpeedRow()
        {
            VisualElement row = NewSliderRow("Game Speed");

            // 默认主题滑条（与目标帧率行同款外观）——自绘样式曾与默认主题不一致
            Slider slider = new Slider(0f, 8f)
            {
                value = GameApp.GameSpeed
            };
            slider.style.flexGrow = 1f;
            slider.style.minHeight = 24f;

            Label valueLabel = NewSliderValueLabel();
            valueLabel.text = StringUtility.Format("{0:F2}x", GameApp.GameSpeed);
            slider.RegisterValueChangedCallback(evt =>
            {
                GameApp.GameSpeed = evt.newValue;
                valueLabel.text = StringUtility.Format("{0:F2}x", evt.newValue);
            });

            row.Add(slider);
            row.Add(valueLabel);
            return row;
        }

        private static VisualElement NewSliderRow(string title)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("dbg-slider-row");

            Label titleLabel = new Label(title);
            titleLabel.AddToClassList("dbg-slider-row__title");
            row.Add(titleLabel);
            return row;
        }

        private static Label NewSliderValueLabel()
        {
            Label valueLabel = new Label();
            valueLabel.AddToClassList("dbg-slider-value");
            return valueLabel;
        }

        private static bool IsSelectedSpeed(float speed)
        {
            return Math.Abs(GameApp.GameSpeed - speed) < 0.001f;
        }

        #endregion
    }
}
