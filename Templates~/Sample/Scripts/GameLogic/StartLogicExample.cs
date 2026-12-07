using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Audio;
using Moirai.Atropos.Localization;
using Moirai.Atropos.Scene;
using Moirai.Atropos.UI;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Contracts;
using Moirai.GameLogic.UI;

namespace Moirai.GameLogic
{
    partial class HotfixEntry
    {
        private static partial void StartGameLogic()
        {
            LogUtility.Info("Starting GameLogic...");
            TestService().Forget();
        }

        private static async UniTaskVoid TestService()
        {
            // 多语言测试
            LogUtility.Debug("Test Localization => {0}",
                LocalizationService.Localize("[l10n]test:{l10n:test} | [i18n]test_only_zh:{i18n:test_only_zh} | [g11n]test_only_en:{g11n:test_only_en}"));

            await UniTask.Delay(10 * 1000);

            // 场景加载（默认 Single）：main 场景被卸载，UIRoot/CameraRig 是持久单例故跨场景存活。
            await SceneService.LoadSceneAsync("Assets/AssetRaw/Default/Scene/start.unity");

            // 示例入口：场景加载完成后才开窗，StartScreen 作为 HUD 常驻；Esc 关闭上层示例。
            var uiService = UIServiceHost.Service;
            UIOpenResult openResult = await uiService.OpenAsync<StartScreen, string>("start",
                "Select a sample UI (Esc closes the opened one)", default, CancellationToken.None);
            if (!openResult.IsSuccess)
            {
                LogUtility.Error("UIOPEN: StartScreen failed: {0}", openResult.ErrorCode);
            }

            // 播放音频
            var coinsHandle = AudioService.Play("Assets/AssetRaw/Default/Audio/Coins.wav", AudioPlayOptions.CreateLooping(EAudioTrack.Sfx));
            await UniTask.Delay(5 * 1000);
            AudioService.Stop(coinsHandle);
        }
    }
}