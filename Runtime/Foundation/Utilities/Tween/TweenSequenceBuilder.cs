using System;

namespace Moirai.Atropos
{
    /// <summary>
    /// 补间序列构建器：把已创建的补间按起点编排到一条时间轴上，Append 顺接、Join 并行、Insert 定点。
    /// </summary>
    /// <remarks>
    /// 成员先各自创建再交给本构建器，<see cref="Run"/> 时编成序列并移交成员句柄。 <br />
    /// <see cref="Run"/> 之后成员已归序列，再次 <see cref="Run"/> 会因成员已被接管而抛错。
    /// </remarks>
    public sealed class TweenSequenceBuilder
    {
        private readonly TweenEngine _engine;
        private long[] _tweenIds = new long[4];
        private float[] _offsets = new float[4];
        private int _count;

        /// <summary>上一个 Append 的结束点，下一次 Append 从这里起播。</summary>
        private float _tail;

        /// <summary>上一个 Append 的起点，Join 从这里起播。</summary>
        private float _appendStart;
        private float _length;

        internal TweenSequenceBuilder(TweenEngine engine)
        {
            _engine = engine;
        }

        /// <summary>已编排的成员数量。</summary>
        public int Count => _count;

        /// <summary>当前时间轴长度（秒）：最晚成员的结束点。</summary>
        public float Length => _length;

        /// <summary>
        /// 顺接：成员在上一个 Append 的结束点起播。
        /// </summary>
        public TweenSequenceBuilder Append(long tweenId)
        {
            Add(tweenId, _tail);
            _appendStart = _tail;
            _tail += _engine.GetTotalDuration(tweenId);
            return this;
        }

        /// <summary>
        /// 并行：成员与上一个 Append 同起点起播。
        /// </summary>
        public TweenSequenceBuilder Join(long tweenId)
        {
            Add(tweenId, _appendStart);
            return this;
        }

        /// <summary>
        /// 定点：成员在序列时间 <paramref name="position"/> 起播。
        /// </summary>
        public TweenSequenceBuilder Insert(float position, long tweenId)
        {
            if (position < 0f)
                throw new GameException("Tween sequence position must be >= 0.");

            Add(tweenId, position);
            return this;
        }

        /// <summary>
        /// 顺接一段空等：只推移下一次 Append 的起点，不增加成员。
        /// </summary>
        public TweenSequenceBuilder AppendInterval(float seconds)
        {
            if (seconds < 0f)
                throw new GameException("Tween sequence interval must be >= 0.");

            _tail += seconds;
            _length = Math.Max(_length, _tail);
            return this;
        }

        /// <summary>
        /// 编成序列并开始播放。
        /// </summary>
        /// <remarks>缓动与循环模式作用在序列的整体进度上，回程周期成员沿各自轨迹倒放。</remarks>
        public long Run(int cycles = 1, TweenUtility.ECycleMode cycleMode = TweenUtility.ECycleMode.Restart,
            TweenEase ease = default, float startDelay = 0f, bool useUnscaledTime = false, Action onComplete = null)
        {
            return _engine.Sequence(new ReadOnlySpan<long>(_tweenIds, 0, _count), new ReadOnlySpan<float>(_offsets, 0, _count),
                startDelay, cycles, cycleMode, ease, useUnscaledTime, onComplete);
        }

        private void Add(long tweenId, float offset)
        {
            if (_count == _tweenIds.Length)
            {
                Array.Resize(ref _tweenIds, _count * 2);
                Array.Resize(ref _offsets, _count * 2);
            }

            _tweenIds[_count] = tweenId;
            _offsets[_count] = offset;
            _count++;
            _length = Math.Max(_length, offset + _engine.GetTotalDuration(tweenId));
        }
    }
}
