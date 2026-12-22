using UnityEngine.Scripting.APIUpdating;
using System;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 默认游戏时间处理器：直读 <see cref="Time"/> 引擎时钟，作为 <see cref="GameTime.Handler"/> 的缺省后端。
    /// </summary>
    /// <remarks>
    /// 全部时间读取经 <see cref="GameTimeSource.ScaledNow"/>/<see cref="GameTimeSource.UnscaledNow"/> 双精度入口统一供出。 <br />
    /// 测试可整体替换为自定义 <see cref="GameTimeSource"/>（虚拟时钟）实现确定性推进。
    /// </remarks>
    [Serializable]
    [ProviderDisplay(title: "Unity 时钟", description: "默认：直读 UnityEngine.Time 的缩放/非缩放时间、帧间隔与帧计数")]
    [MovedFrom(true, "Moirai.Atropos", "Moirai.Atropos", "DefaultGameTimeHandler")]
    internal sealed class DefaultGameTimeSource : GameTimeSource
    {
        /// <inheritdoc/>
        public override double ScaledNow => Time.timeAsDouble;

        /// <inheritdoc/>
        public override double UnscaledNow => Time.unscaledTimeAsDouble;

        /// <inheritdoc/>
        public override double RealtimeNow => Time.realtimeSinceStartupAsDouble;

        /// <inheritdoc/>
        public override float DeltaTime => Time.deltaTime;

        /// <inheritdoc/>
        public override float UnscaledDeltaTime => Time.unscaledDeltaTime;

        /// <inheritdoc/>
        public override float FixedDeltaTime => Time.fixedDeltaTime;

        /// <inheritdoc/>
        public override int FrameCount => Time.frameCount;
    }
}
