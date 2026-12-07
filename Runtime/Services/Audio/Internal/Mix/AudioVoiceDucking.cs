using UnityEngine;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 自动 Ducking：Voice 音轨有声在播时把混音切到 <see cref="EMixSnapshot.Dialogue"/>，全部播完再回落。
    /// </summary>
    /// <remarks>
    /// 按「当前是否有 Voice 在播」由各后端声部表实算，不用播放/结束计数（计数漏减会永久压低混音，实算漏一次 Tick 下次自动纠正）。 <br />
    /// duck 请求被更高优先级状态挡下时不记为生效，回落也只在仍由本组件占着 Dialogue 时才做。
    /// </remarks>
    internal static class AudioVoiceDucking
    {
        private static bool _ducked;
        private static EMixSnapshot _beforeDuck = EMixSnapshot.Default;

#if UNITY_EDITOR
        /// <summary>
        /// 重置静态状态：兼容关闭 Domain Reload 的编辑器工作流（进入 Play 时清空上一会话残留）。
        /// </summary>
        /// <remarks>复用服务重启的清账逻辑 <see cref="Reset"/>（_ducked 归 false、_beforeDuck 归 Default），不另写第二份字段归位。</remarks>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Reset();
        }
#endif

        /// <summary>
        /// 由后端 Tick 驱动。
        /// </summary>
        /// <remarks>需 <see cref="AudioServiceSettings.AutoDuckingOnVoice"/> 打开且混音快照里注册了 Dialogue，否则整条路径零成本。</remarks>
        public static void Evaluate(IAudioService handler)
        {
            if (!AudioServiceSettings.AutoDuckingOnVoice)
            {
                // 运行中被关掉：把还挂着的 duck 落回去，不然混音会卡在 Dialogue
                if (_ducked) Release();
                return;
            }

            bool want = handler != null && handler.HasActiveAudioOn(EAudioTrack.Voice);
            if (want == _ducked) return;

            if (want)
            {
                // 已经停在 Dialogue 上（含上一轮因无 Default 快照而回落失败）：认领这层占用。
                // 不认领的话 Request 会因"目标即当前状态"返回 false，duck 从此不再记账、也再也不会回落。
                if (AudioMixController.Current == EMixSnapshot.Dialogue)
                {
                    _ducked = true;
                    return;
                }

                _beforeDuck = AudioMixController.Current;
                // Request 在优先级不足或无法施加时返回 false：此时不记为已 duck，回落也不做
                _ducked = AudioMixController.Request(EMixSnapshot.Dialogue, DuckBlendSeconds);
                return;
            }

            Release();
        }

        /// <summary>当前是否由本组件占用着 Dialogue（诊断用）。</summary>
        public static bool IsDucking => _ducked;

        /// <summary>
        /// 清空 duck 记账（服务重启/关停时调用）。
        /// </summary>
        public static void Reset()
        {
            _ducked = false;
            _beforeDuck = EMixSnapshot.Default;
        }

        private static void Release()
        {
            _ducked = false;

            // 只有还占着 Dialogue 才回收；已被其它状态接走说明归属已转移
            if (AudioMixController.Current != EMixSnapshot.Dialogue) return;

            // 回落必然是降优先级（Default 为 0），force 是这里的语义：归还自己借走的那一层
            var target = _beforeDuck == EMixSnapshot.Dialogue ? EMixSnapshot.Default : _beforeDuck;
            if (AudioMixController.Request(target, DuckBlendSeconds, force: true)) return;

            // 回不去（多为缺 Default 快照）：状态机保持 Dialogue，下次有声部活跃时会重新认领
            AudioWarnOnce.Warning("ducking:restore-refused",
                "[AudioDucking] 无法从 Dialogue 回落到 {0}：混音将继续压低，直到能施加回落为止（见 AudioMix 的同名告警）。",
                target);
        }

        /// <summary>duck 进/出的交叉淡变时长（秒）。</summary>
        public const float DuckBlendSeconds = 0.25f;
    }
}
