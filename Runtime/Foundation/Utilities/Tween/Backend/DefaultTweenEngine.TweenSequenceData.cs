namespace Moirai.Atropos
{
    internal sealed partial class DefaultTweenEngine
    {
        /// <summary>
        /// 序列编排数据：成员句柄与其在序列时间轴上的起点。
        /// </summary>
        internal sealed class TweenSequenceData
        {
            public long[] TweenIds;
            public float[] Offsets;
            public int Count;

            /// <summary>序列时间轴长度（秒）：最晚成员的结束点。</summary>
            public float Length;
        }
    }
}
