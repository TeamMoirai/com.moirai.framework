using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 转场超时调度（内部）：以服务 <c>Tick</c> 注入的 realElapseSeconds 为唯一时间基准（不新增 IUIClock）。
    /// </summary>
    /// <remarks>
    /// 协调器在播开/关转场时 <see cref="Begin"/> 一轮；Tick 线性扫描活跃轮并结算到期完成源， <br />
    /// 稳态零分配（列表复用、无 LINQ、完成源只在到期分支构造结果）。
    /// </remarks>
    public sealed class UITransitionTimeoutScheduler
    {
        /// <summary>活跃超时轮。</summary>
        private readonly List<UITransitionTimeout> _active = new List<UITransitionTimeout>(4);

        /// <summary>转场超时秒数；不大于 0 表示不限。</summary>
        public float TimeoutSeconds { get; set; }

        /// <summary>
        /// 开始一次在播转场的超时轮。
        /// </summary>
        /// <returns>超时轮句柄；转场结束必须调用其 <see cref="UITransitionTimeout.End"/>。</returns>
        public UITransitionTimeout Begin()
        {
            var handle = new UITransitionTimeout(this);
            _active.Add(handle);
            return handle;
        }

        /// <summary>
        /// 推进时间并结算到期的转场轮。
        /// </summary>
        /// <param name="realElapseSeconds">本帧真实秒增量。</param>
        public void Tick(float realElapseSeconds)
        {
            var timeout = TimeoutSeconds;
            if (timeout <= 0f || _active.Count == 0)
            {
                return;
            }

            for (var i = _active.Count - 1; i >= 0; i--)
            {
                var handle = _active[i];
                handle.Age += realElapseSeconds;
                if (handle.Age < timeout)
                {
                    continue;
                }

                _active.RemoveAt(i);
                handle.Completion.TrySetResult();
            }
        }

        /// <summary>
        /// 移除一轮（转场自然完成时）。
        /// </summary>
        /// <param name="handle">待移除句柄。</param>
        private void Remove(UITransitionTimeout handle)
        {
            _active.Remove(handle);
        }

        /// <summary>
        /// 一次转场的超时轮：按值/引用皆可，结束必须 End。
        /// </summary>
        public sealed class UITransitionTimeout
        {
            /// <summary>所属调度器。</summary>
            private readonly UITransitionTimeoutScheduler _owner;

            /// <summary>已累计的真实秒数。</summary>
            internal float Age;

            /// <summary>获取超时完成源；到期时结算。</summary>
            internal UniTaskCompletionSource Completion { get; } = new UniTaskCompletionSource();

            /// <summary>
            /// 构造超时轮。
            /// </summary>
            /// <param name="owner">所属调度器。</param>
            internal UITransitionTimeout(UITransitionTimeoutScheduler owner)
            {
                _owner = owner;
            }

            /// <summary>
            /// 结束本轮（转场自然完成或被放弃时调用）；幂等。
            /// </summary>
            public void End()
            {
                _owner.Remove(this);
            }
        }
    }
}
