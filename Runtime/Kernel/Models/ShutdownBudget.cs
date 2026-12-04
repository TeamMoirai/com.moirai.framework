using System;

namespace Moirai.Atropos
{
    /// <summary>
    /// 异步关闭预算：作用域总计与单个服务两档（方案 W4.6）。
    /// </summary>
    /// <remarks>
    /// 预算由宿主统一配置（<see cref="GameAppSettings"/>），容器在 <c>OnShutdownAsync</c> 外围计时，服务不得自行约定数值。 <br />
    /// 单服务等待取「单项上限」与「作用域剩余」的较小者；作用域预算耗尽后余下服务仍会被调用 <c>OnShutdownAsync</c>（同步段负责取消令牌），但不再等待。
    /// </remarks>
    public readonly struct ShutdownBudget : IEquatable<ShutdownBudget>
    {
        /// <summary>方案建议初值：单个作用域异步关闭总计 5 秒。</summary>
        public static readonly TimeSpan DefaultScopeTotal = TimeSpan.FromSeconds(5);

        /// <summary>方案建议初值：单个服务 2 秒。</summary>
        public static readonly TimeSpan DefaultPerService = TimeSpan.FromSeconds(2);

        /// <summary>默认预算（方案初值）。</summary>
        public static ShutdownBudget Default => new ShutdownBudget(DefaultScopeTotal, DefaultPerService);

        /// <summary>单个作用域内全部服务 <c>OnShutdownAsync</c> 的总计预算。</summary>
        public readonly TimeSpan ScopeTotal;

        /// <summary>单个服务 <c>OnShutdownAsync</c> 的预算上限。</summary>
        public readonly TimeSpan PerService;

        /// <summary>
        /// 构造关闭预算。
        /// </summary>
        /// <param name="scopeTotal">作用域总计预算（非负）。</param>
        /// <param name="perService">单服务预算上限（非负）。</param>
        /// <exception cref="ArgumentOutOfRangeException">任一预算为负。</exception>
        public ShutdownBudget(TimeSpan scopeTotal, TimeSpan perService)
        {
            if (scopeTotal < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(scopeTotal));
            if (perService < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(perService));

            ScopeTotal = scopeTotal;
            PerService = perService;
        }

        /// <summary>
        /// 解析某个服务的实际等待预算：单项上限与作用域剩余的较小者；作用域预算已耗尽返回 <see cref="TimeSpan.Zero"/>。
        /// </summary>
        /// <param name="scopeElapsed">作用域关闭已耗时。</param>
        /// <returns>该服务的等待预算；零表示不再等待。</returns>
        internal TimeSpan ResolveForService(TimeSpan scopeElapsed)
        {
            var remaining = ScopeTotal - scopeElapsed;
            if (remaining <= TimeSpan.Zero) return TimeSpan.Zero;

            return remaining < PerService ? remaining : PerService;
        }

        /// <inheritdoc />
        public bool Equals(ShutdownBudget other) => ScopeTotal == other.ScopeTotal && PerService == other.PerService;

        /// <inheritdoc />
        public override string ToString() => $"ScopeTotal={ScopeTotal.TotalSeconds:F1}s, PerService={PerService.TotalSeconds:F1}s";
    }
}
