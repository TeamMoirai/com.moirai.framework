using System;
using System.Collections.Generic;
using UnityEngine;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 安全区快照（值类型，测试可注入假屏幕）。
    /// </summary>
    public readonly struct UISafeAreaSnapshot
    {
        /// <summary>
        /// 构造快照。
        /// </summary>
        /// <param name="width">屏幕宽（像素）。</param>
        /// <param name="height">屏幕高（像素）。</param>
        /// <param name="safeArea">安全区矩形（屏幕坐标）。</param>
        public UISafeAreaSnapshot(int width, int height, Rect safeArea)
        {
            Width = width;
            Height = height;
            SafeArea = safeArea;
        }

        /// <summary>获取屏幕宽。</summary>
        public int Width { get; }

        /// <summary>获取屏幕高。</summary>
        public int Height { get; }

        /// <summary>获取安全区矩形（屏幕坐标）。</summary>
        public Rect SafeArea { get; }
    }

    /// <summary>
    /// 安全区适配（内部）：统一监听分辨率/安全区变化并推送各后端宿主。
    /// </summary>
    /// <remarks>
    /// 后端只做应用；屏幕空间到边距的换算在此收口。稳态零分配：首帧后两次整数/矩形比较即返回。 <br />
    /// 由 UI 服务 <c>Tick</c> 驱动；宿主按 <see cref="IUIHostProvider"/> 能力探测，缺席即跳过。
    /// </remarks>
    internal sealed class UISafeAreaController
    {
        /// <summary>后端实例列表（共享服务列表引用）。</summary>
        private readonly List<IUIBackend> _backends;

        private bool _initialized;
        private int _lastWidth;
        private int _lastHeight;
        private Rect _lastSafeArea;

        /// <summary>快照提供器（测试注入假屏幕；生产读 Screen）。</summary>
        internal Func<UISafeAreaSnapshot> SnapshotProvider { get; set; } =
            () => new UISafeAreaSnapshot(Screen.width, Screen.height, Screen.safeArea);

        /// <summary>
        /// 构造安全区适配器。
        /// </summary>
        /// <param name="backends">后端实例列表（共享服务列表引用）。</param>
        public UISafeAreaController(List<IUIBackend> backends)
        {
            _backends = backends ?? throw new ArgumentNullException(nameof(backends));
        }

        /// <summary>
        /// 推进一次检测：首帧或快照变化时向全部宿主推送安全区边距。
        /// </summary>
        public void Tick()
        {
            var snapshot = SnapshotProvider();
            if (_initialized
                && snapshot.Width == _lastWidth
                && snapshot.Height == _lastHeight
                && snapshot.SafeArea == _lastSafeArea)
            {
                return;
            }

            _initialized = true;
            _lastWidth = snapshot.Width;
            _lastHeight = snapshot.Height;
            _lastSafeArea = snapshot.SafeArea;

            var area = snapshot.SafeArea;
            var left = area.x;
            var right = snapshot.Width - area.xMax;
            var top = snapshot.Height - area.yMax;
            var bottom = area.y;
            for (var i = 0; i < _backends.Count; i++)
            {
                if (_backends[i] is IUIHostProvider provider)
                {
                    provider.Host?.ApplySafeArea(left, top, right, bottom);
                }
            }
        }
    }
}
