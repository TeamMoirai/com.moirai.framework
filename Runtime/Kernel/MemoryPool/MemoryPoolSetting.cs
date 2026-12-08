using System;
using System.Collections.Generic;
using UnityEngine;
using Moirai.Atropos;

namespace Moirai.Atropos
{
    /// <summary>
    /// 内存池阶段。
    /// </summary>
    public enum EMemoryPoolPhase : byte
    {
        /// <summary>启动阶段。</summary>
        Boot = 0,

        /// <summary>加载阶段。</summary>
        Loading,

        /// <summary>游戏阶段。</summary>
        Gameplay,

        /// <summary>后台阶段。</summary>
        Background,

        /// <summary>低内存阶段。</summary>
        LowMemory
    }

    /// <summary>内存池服务。</summary>
    [FrameworkSetting("[框架]内存池配置", "空闲修剪、容量设置", -401)]
    public sealed class MemoryPoolSetting : FrameworkSettings<MemoryPoolSetting>
    {
        #region 序列化字段 [SERIALIZED FIELDS]

        [Header("空闲修剪设置 [Idle Trim Settings]")]
        [Tooltip("池空闲多少帧后开始衰减目标空闲水位。每 tick 驱逐数量由 Phase 预算决定（Gameplay=2）。@60fps: 1800帧≈30秒")]
        [SerializeField] private int m_ShortDecayStartFrames = 1800;

        [Tooltip("池空闲多少帧后加速衰减目标空闲水位。每 tick 驱逐数量由 Phase 预算决定（Background=16, LowMemory=32）。@60fps: 7200帧≈2分钟")]
        [SerializeField] private int m_LongDecayStartFrames = 7200;

        [Tooltip("池空闲多少帧后停止调度 Tick。@60fps: 18000帧≈5分钟")]
        [SerializeField] private int m_UnscheduleIdleFrames = 18000;

        [Tooltip("池空闲多少帧后允许目标空闲缓存降为 0。@60fps: 7200帧≈2分钟")]
        [SerializeField] private int m_ZeroFreeReserveStartFrames = 7200;

        [Tooltip("池空闲多少帧后，若已完全空闲则自动释放 Native 元数据。@60fps: 18000帧≈5分钟")]
        [SerializeField] private int m_AutoTrimNativeMetadataFrames = 18000;

        [Header("容量设置 [Capacity Settings]")]
        [Tooltip("默认空闲缓存软上限。新池会使用该值，运行时修改会同步到已创建池。")]
        [SerializeField] private int m_SoftFreeReserveLimit = 128;

        [Tooltip("默认空闲缓存硬上限。释放对象时超过该值会直接驱逐。")]
        [SerializeField] private int m_HardFreeReserveLimit = 512;

        [Header("上线排查设置 [Release Diagnostics Settings]")]
        [Tooltip("正式构建也保留主线程守卫。编辑器与开发构建本来就一直在守卫下；\n" +
                 "QA / soak 包打开后跨线程取还会当场报错，而不是把非托管页元数据改坏后以随机崩溃回来。\n" +
                 "代价是每个取还动作多一次线程 id 比较，正式包建议关闭。")]
        [SerializeField] private bool m_VerifyMainThreadInRelease = false;

        [Tooltip("存活（在外）对象数量上限的全局默认值，0 表示不限制。\n" +
                 "硬上限只约束空闲缓存、不约束总量：漏还一个就永久少一个，表现为缓慢上涨的 OOM。\n" +
                 "开启后越界会带池身份限流上报，开发期直接抛出。")]
        [SerializeField] private int m_DefaultLiveLimit = 0;

        [Header("异步承诺缓存 [UniTask Promise Cache]")]
        [Tooltip("UniTask 承诺对象缓存的每类型上限，0 表示不干预（UniTask 默认全缓存，缓存随并发峰值单调上涨）。\n" +
                 "超出上限后每次取用新建、用完丢弃，以少量分配换常驻内存有界。\n" +
                 "调优方法：L4 基准或 Profiler 里读 TaskPool.GetCacheSizeInfo() 的实际分布再定值。")]
        [SerializeField] private int m_UniTaskPromiseCacheSize = 1024;

        [Header("泄漏检查 [Leak Check]")]
        [Tooltip("退出 Play 时不报警的类型名（全名或短名，序数比较）。\n" +
                 "只豁免确知会跨会话持有对象的池；其余在外对象未归零一律视为漏还。")]
        [SerializeField] private string[] m_LeakCheckIgnoreTypes = Array.Empty<string>();

        /// <summary>退出 Play 泄漏检查的豁免类型名（全名或短名）；仅供编辑器检查器读取。</summary>
        internal IReadOnlyList<string> LeakCheckIgnoreTypes => m_LeakCheckIgnoreTypes;

        [NonSerialized] private EMemoryPoolPhase _previousPhase = EMemoryPoolPhase.Gameplay;

        #endregion

        #region 生命周期 [LIFECYCLE]

        private void OnValidate()
        {
            // 归一手头这份资产：OnValidate 跑在导入期，那时无效实例会按「暂不可用」回 null
            NormalizeSettings(this);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnInit()
        {
            NormalizeSettings(Instance);
            MemoryPool.ShortDecayStartFrames = Instance.m_ShortDecayStartFrames;
            MemoryPool.LongDecayStartFrames = Instance.m_LongDecayStartFrames;
            MemoryPool.UnscheduleIdleFrames = Instance.m_UnscheduleIdleFrames;
            MemoryPool.ZeroFreeReserveStartFrames = Instance.m_ZeroFreeReserveStartFrames;
            MemoryPool.AutoTrimNativeMetadataFrames = Instance.m_AutoTrimNativeMetadataFrames;
            MemoryPool.SetDefaultCapacity(Instance.m_SoftFreeReserveLimit, Instance.m_HardFreeReserveLimit);
            MemoryPool.VerifyMainThreadInRelease = Instance.m_VerifyMainThreadInRelease;
            MemoryPool.DefaultLiveLimit = Instance.m_DefaultLiveLimit;
            MemoryPoolRegistry.RefreshThreadGuard();
            MemoryPoolRegistry.Phase = EMemoryPoolPhase.Boot;

            // 承诺缓存常驻上限：0 = 不干预（保持 UniTask 默认全缓存）；启动期一次性生效，运行期不改
            if (Instance.m_UniTaskPromiseCacheSize > 0)
            {
                Cysharp.Threading.Tasks.TaskPool.SetMaxPoolSize(Instance.m_UniTaskPromiseCacheSize);
            }

            // 无域重载时本钩子每次进 Play 都重跑，而异常退出会跳过 OnShutdown 的摘除路径——
            // 先 -= 再 += 保证幂等，避免静态事件订阅跨会话累积（TickAll 每帧跑两遍即由此而来）
            Application.lowMemory -= OnLowMemory;
            Application.lowMemory += OnLowMemory;
            Application.focusChanged -= OnFocusChanged;
            Application.focusChanged += OnFocusChanged;
            GameApp.RemoveDestroyListener(OnShutdown);
            GameApp.AddDestroyListener(OnShutdown);

            GameApp.AddUpdateListener(OnUpdate);
            return;

            static void OnUpdate()
            {
                MemoryPoolRegistry.TickAll(Time.frameCount);
            }
        }

        private static void OnShutdown()
        {
            Application.lowMemory -= OnLowMemory;
            Application.focusChanged -= OnFocusChanged;

            MemoryPoolRegistry.ClearAll();
        }

        private static void OnLowMemory()
        {
            Instance._previousPhase = MemoryPoolRegistry.Phase;
            MemoryPoolRegistry.Phase = EMemoryPoolPhase.LowMemory;
            MemoryPoolRegistry.CompactAll();
            MemoryPoolRegistry.Phase = Instance._previousPhase;
        }

        private static void OnFocusChanged(bool hasFocus)
        {
            if (hasFocus)
            {
                MemoryPoolRegistry.Phase = Instance._previousPhase;
            }
            else
            {
                Instance._previousPhase = MemoryPoolRegistry.Phase;
                MemoryPoolRegistry.Phase = EMemoryPoolPhase.Background;
            }
        }

        #endregion

        #region 私有方法 [PRIVATE METHODS]

        private static void NormalizeSettings(MemoryPoolSetting target)
        {
            target.m_ShortDecayStartFrames = Mathf.Max(0, target.m_ShortDecayStartFrames);
            target.m_LongDecayStartFrames = Mathf.Max(target.m_ShortDecayStartFrames, target.m_LongDecayStartFrames);
            target.m_ZeroFreeReserveStartFrames = Mathf.Max(target.m_LongDecayStartFrames, target.m_ZeroFreeReserveStartFrames);
            target.m_UnscheduleIdleFrames = Mathf.Max(target.m_ZeroFreeReserveStartFrames, target.m_UnscheduleIdleFrames);
            target.m_AutoTrimNativeMetadataFrames = target.m_AutoTrimNativeMetadataFrames < 0
                ? -1
                : Mathf.Max(target.m_ZeroFreeReserveStartFrames, target.m_AutoTrimNativeMetadataFrames);
            target.m_SoftFreeReserveLimit = Mathf.Max(MemoryPool.MINIMUM_FREE_RESERVE_LIMIT, target.m_SoftFreeReserveLimit);
            target.m_HardFreeReserveLimit = Mathf.Max(target.m_SoftFreeReserveLimit, target.m_HardFreeReserveLimit);
            target.m_DefaultLiveLimit = Mathf.Max(0, target.m_DefaultLiveLimit);
            target.m_UniTaskPromiseCacheSize = Mathf.Max(0, target.m_UniTaskPromiseCacheSize);
            target.m_LeakCheckIgnoreTypes ??= Array.Empty<string>();
        }

        #endregion
    }
}
