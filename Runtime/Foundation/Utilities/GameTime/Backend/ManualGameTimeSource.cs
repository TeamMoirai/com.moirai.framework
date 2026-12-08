using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 可控时钟：只在被推进时走字的时间源，供手动驱动与编辑态驱动使用。
    /// </summary>
    /// <remarks>
    /// 由 <see cref="PlayerLoopDriver"/> 经 <see cref="GameTime.Handler"/> 换入与换出，不进 Provider 下拉。 <br />
    /// 缩放时间与非缩放时间同速前进，速率比取推进当时的 <c>Time.timeScale</c>。 <br />
    /// 仅主线程读写。
    /// </remarks>
    internal sealed class ManualGameTimeSource : GameTimeSource
    {
        #region 状态 [STATE]

        private double _scaledTime;
        private double _unscaledTime;
        private float _scaledDelta;
        private float _unscaledDelta;
        private int _frameCount;

        #endregion

        #region 时间源 [GAME TIME SOURCE]

        /// <inheritdoc/>
        public override double ScaledNow => _scaledTime;

        /// <inheritdoc/>
        public override double UnscaledNow => _unscaledTime;

        /// <inheritdoc/>
        public override float DeltaTime => _scaledDelta;

        /// <inheritdoc/>
        public override float UnscaledDeltaTime => _unscaledDelta;

        /// <inheritdoc/>
        public override float FixedDeltaTime => Time.fixedDeltaTime;

        /// <inheritdoc/>
        public override int FrameCount => _frameCount;

        #endregion

        #region 推进 [ADVANCE]

        /// <summary>
        /// 对齐到另一时间源的当前读数，帧增量清零。
        /// </summary>
        internal void SyncTo(GameTimeSource source)
        {
            _scaledTime = source.ScaledNow;
            _unscaledTime = source.UnscaledNow;
            _frameCount = source.FrameCount;
            _scaledDelta = 0f;
            _unscaledDelta = 0f;
        }

        /// <summary>
        /// 推进一步：非缩放时间前进 <paramref name="deltaTime"/>，缩放时间按 <c>Time.timeScale</c> 同步前进。
        /// </summary>
        internal void Advance(double deltaTime)
        {
            MoveBy(deltaTime);

            _unscaledDelta = (float)deltaTime;
            _scaledDelta = (float)(deltaTime * Time.timeScale);
            _frameCount++;
        }

        /// <summary>
        /// 把表针拨到指定的非缩放时间，缩放时间按同一差值平移。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Seek(double unscaledTime)
        {
            MoveBy(unscaledTime - _unscaledTime);
        }

        private void MoveBy(double unscaledDelta)
        {
            _unscaledTime += unscaledDelta;
            _scaledTime += unscaledDelta * Time.timeScale;
        }

        #endregion
    }
}
