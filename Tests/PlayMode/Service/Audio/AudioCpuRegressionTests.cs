using System.Collections;
using Testing;
using System.Collections.Generic;
using System.Diagnostics;
using Moirai.Atropos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Service.Audio
{
    /// <summary>
    /// CPU 回归门禁：热路径在预算内完成，实际耗时写入测试日志。
    /// </summary>
    /// <remarks>
    /// 预算刻意放宽以避免 CI 抖动；数量级劣化的真实回归仍会被拦下。
    /// </remarks>
    [TestFixture]
    [Category("Performance")]
    public sealed class AudioCpuRegressionTests
    {
        private const int Iterations = 1000;
        private const double CachedPlayStopBudgetMs = 200.0;
        private const double TickBudgetMs = 100.0;
        private const double RequestBudgetMs = 150.0;

        private GameObject _root;
        private UnityAudioBackend _handler;
        private AudioClip _clip;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("[AudioCpuTest]");
            Object.DontDestroyOnLoad(_root);
            _root.AddComponent<AudioListener>();

            _clip = AudioClip.Create("cpu_tone", 44100 * 2, 1, 44100, false);
            _clip.SetData(new float[44100 * 2], 0);

            _handler = new UnityAudioBackend();
            ((Moirai.Atropos.IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            _handler?.StopAll(0f);
            if (_root != null) Object.Destroy(_root);
            if (_clip != null) Object.Destroy(_clip);
            _handler = null;
            _root = null;
            _clip = null;
        }

        [UnityTest]
        public IEnumerator CachedPlayStop_StaysWithinBudget()
        {
            if (_handler.AudioCategories == null || _handler.AudioCategories.Length == 0)
            {
                Assert.Ignore(AudioGroupIgnoreReasons.Skip("跳过 CPU 回归"));
                yield break;
            }

            var options = AudioPlayOptions.Create(EAudioTrack.Sfx);
            options.DoNotAutoRecycleIfNotDonePlaying = false;

            for (int i = 0; i < 32; i++)
            {
                AudioHandle h = _handler.Play(_clip, options);
                if (h .IsValid) _handler.Stop(h, 0f);
            }

            yield return null;

            var clock = Stopwatch.StartNew();
            for (int i = 0; i < Iterations; i++)
            {
                AudioHandle handle = _handler.Play(_clip, options);
                if (handle .IsValid) _handler.Stop(handle, 0f);
            }

            clock.Stop();
            TestContext.WriteLine($"CPU,cached-play-stop,{Iterations},{clock.Elapsed.TotalMilliseconds:F3}ms");
            Assert.Less(clock.Elapsed.TotalMilliseconds, CachedPlayStopBudgetMs,
                $"缓存命中 Play/Stop {Iterations} 次应低于 {CachedPlayStopBudgetMs}ms");
        }

    }
}
