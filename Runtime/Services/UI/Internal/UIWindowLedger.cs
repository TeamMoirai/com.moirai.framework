using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 共享窗口栈：按层级稳定插入、同层保持开启序的单列表栈，附按窗口标识的停放表与模态租约。
    /// </summary>
    /// <remarks>
    /// 栈是所有后端共用的唯一窗口序；交互策略为「上方存在模态即压制」。<br />
    /// 停放表以窗口标识为键；重取时经 <see cref="TakeParked"/> 取回并由调用方重新压栈。<br />
    /// 线程契约：压栈、出栈、停放与查询都在主线程。
    /// </remarks>
    public sealed class UIWindowLedger
    {
        /// <summary>共享窗口栈：层级稳定插入，索引越大越靠顶。</summary>
        private readonly List<UIWindowEntry> _stack = new List<UIWindowEntry>(32);

        /// <summary>停放表：窗口标识到停放窗口。</summary>
        private readonly Dictionary<string, UIWindow> _parked =
            new Dictionary<string, UIWindow>(32, StringComparer.Ordinal);

        /// <summary>停放计时：窗口标识到已停放秒数（与 _parkedTtls 成对）。</summary>
        private readonly Dictionary<string, float> _parkedAges = new Dictionary<string, float>(16);

        /// <summary>停放计时：窗口标识到销毁倒计时；负值（永久停放）不计时。</summary>
        private readonly Dictionary<string, float> _parkedTtls = new Dictionary<string, float>(16);

        /// <summary>模态交互租约。</summary>
        private readonly UIInteractionLease _lease = new UIInteractionLease();

        /// <summary>获取模态交互租约。</summary>
        public UIInteractionLease InteractionLease => _lease;

        /// <summary>获取最上层模态窗口；无模态时为 <c>null</c>。</summary>
        public UIWindow CurrentModal
        {
            get
            {
                for (var i = _stack.Count - 1; i >= 0; i--)
                {
                    if (_stack[i].IsModal)
                    {
                        return _stack[i].Window;
                    }
                }

                return null;
            }
        }

        /// <summary>
        /// 压栈一个窗口：已停放的同标识窗口先移出停放表；按层级稳定插入后重算交互与租约。
        /// </summary>
        /// <param name="window">待压栈窗口。</param>
        /// <returns>入栈的条目；窗口为空时为 <c>null</c>。</returns>
        public UIWindowEntry Push(UIWindow window)
        {
            if (window == null)
            {
                return null;
            }

            _parked.Remove(window.WindowId);
            _parkedAges.Remove(window.WindowId);
            _parkedTtls.Remove(window.WindowId);

            var layer = window.WindowLayer;
            // 手写循环定位插入点：FindIndex 的 lambda 闭包会在热路径分配（0GC 门禁）。
            var index = -1;
            for (var i = 0; i < _stack.Count; i++)
            {
                if (_stack[i].Window.WindowLayer > layer)
                {
                    index = i;
                    break;
                }
            }

            var entry = window.LedgerEntry;
            if (entry == null)
            {
                entry = new UIWindowEntry(window, window.IsModal);
                window.LedgerEntry = entry;
            }
            else
            {
                entry.Reset(window, window.IsModal);
            }

            if (index < 0)
            {
                _stack.Add(entry);
            }
            else
            {
                _stack.Insert(index, entry);
            }

            RecalculateInteractable();
            return entry;
        }

        /// <summary>
        /// 按句柄出栈；释放租约并重算交互。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <returns>出栈成功时为真。</returns>
        public bool Pop(UIWindowHandle handle)
        {
            var index = FindIndex(handle);
            if (index < 0)
            {
                return false;
            }

            var entry = _stack[index];
            _stack.RemoveAt(index);
            if (_lease.IsHeldBy(handle))
            {
                _lease.Release(handle);
            }

            RecalculateInteractable();
            return true;
        }

        /// <summary>
        /// 按句柄停放窗口：移出栈进入停放表，重算交互。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <returns>停放成功时为真。</returns>
        public bool Park(UIWindowHandle handle)
        {
            var index = FindIndex(handle);
            if (index < 0)
            {
                return false;
            }

            var entry = _stack[index];
            _stack.RemoveAt(index);
            if (_lease.IsHeldBy(handle))
            {
                _lease.Release(handle);
            }

            _parked[entry.Window.WindowId] = entry.Window;
            // 停放计时以描述符 CacheTimeToDestroy 为倒计时（Tick 注入 realElapseSeconds 推进）。
            if (UIWindowRegistry.TryGetDescriptor(entry.Window.GetType(), out var parkedDescriptor))
            {
                _parkedTtls[entry.Window.WindowId] = parkedDescriptor.CacheTimeToDestroy;
                _parkedAges[entry.Window.WindowId] = 0f;
            }

            RecalculateInteractable();
            return true;
        }

        /// <summary>
        /// 按窗口标识取栈内窗口；停放中的窗口不参与此查询。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="window">命中的窗口；未命中为 <c>null</c>。</param>
        /// <returns>命中时为真。</returns>
        public bool TryGet(string windowId, out UIWindow window)
        {
            for (var i = 0; i < _stack.Count; i++)
            {
                if (string.Equals(_stack[i].Window.WindowId, windowId, StringComparison.Ordinal))
                {
                    window = _stack[i].Window;
                    return true;
                }
            }

            window = null;
            return false;
        }

        /// <summary>
        /// 查询停放窗口但不移除缓存项。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="window">停放中的窗口；未停放为 <c>null</c>。</param>
        /// <returns>命中为真。</returns>
        public bool TryGetParked(string windowId, out UIWindow window)
        {
            return _parked.TryGetValue(windowId, out window);
        }

        /// <summary>
        /// 从停放表取回窗口并移除缓存项；调用方负责重新压栈。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <returns>停放中的窗口；未停放为 <c>null</c>。</returns>
        public UIWindow TakeParked(string windowId)
        {
            if (!_parked.TryGetValue(windowId, out var window))
            {
                return null;
            }

            _parked.Remove(windowId);
            _parkedAges.Remove(windowId);
            _parkedTtls.Remove(windowId);
            return window;
        }

        /// <summary>
        /// 按窗口标识取栈内条目（含在途操作状态）；停放中的窗口不参与此查询。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="entry">命中的条目；未命中为 <c>null</c>。</param>
        /// <returns>命中时为真。</returns>
        internal bool TryGetEntry(string windowId, out UIWindowEntry entry)
        {
            for (var i = 0; i < _stack.Count; i++)
            {
                if (string.Equals(_stack[i].Window.WindowId, windowId, StringComparison.Ordinal))
                {
                    entry = _stack[i];
                    return true;
                }
            }

            entry = null;
            return false;
        }

        /// <summary>
        /// 按句柄取栈内条目（含在途操作状态）。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="entry">命中的条目；未命中为 <c>null</c>。</param>
        /// <returns>命中时为真。</returns>
        internal bool TryGetEntryByHandle(UIWindowHandle handle, out UIWindowEntry entry)
        {
            var index = FindIndex(handle);
            if (index >= 0)
            {
                entry = _stack[index];
                return true;
            }

            entry = null;
            return false;
        }

        /// <summary>
        /// 按句柄取栈内窗口。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="window">命中的窗口；未命中为 <c>null</c>。</param>
        /// <returns>命中时为真。</returns>
        public bool TryGetByHandle(UIWindowHandle handle, out UIWindow window)
        {
            var index = FindIndex(handle);
            if (index >= 0)
            {
                window = _stack[index].Window;
                return true;
            }

            window = null;
            return false;
        }

        /// <summary>
        /// 获取栈内与停放中的全部窗口快照，供关停清理使用。
        /// </summary>
        public List<UIWindow> GetAllWindows()
        {
            var result = new List<UIWindow>(_stack.Count + _parked.Count);
            for (var i = 0; i < _stack.Count; i++)
            {
                result.Add(_stack[i].Window);
            }

            foreach (var window in _parked.Values)
            {
                result.Add(window);
            }

            return result;
        }

        /// <summary>
        /// 获取停放中的窗口快照（TrimCache/诊断用）。
        /// </summary>
        /// <returns>停放窗口列表（新分配，仅低频路径调用）。</returns>
        internal List<UIWindow> GetParkedWindows()
        {
            var result = new List<UIWindow>(_parked.Count);
            foreach (var pair in _parked)
            {
                result.Add(pair.Value);
            }

            return result;
        }

        /// <summary>
        /// 取停放窗口的缓存档与已停放秒数（仅诊断使用）。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="ttl">停放档（秒）；负值表示永久停放。</param>
        /// <param name="age">已停放秒数。</param>
        /// <returns>该窗口正在停放为真。</returns>
        internal bool TryGetParkedCache(string windowId, out float ttl, out float age)
        {
            if (!string.IsNullOrEmpty(windowId) && _parked.ContainsKey(windowId))
            {
                ttl = _parkedTtls.TryGetValue(windowId, out var cachedTtl) ? cachedTtl : 0f;
                age = _parkedAges.TryGetValue(windowId, out var cachedAge) ? cachedAge : 0f;
                return true;
            }

            ttl = 0f;
            age = 0f;
            return false;
        }

        /// <summary>
        /// 推进停放计时并收集到期窗口（CacheTimeToDestroy 大于 0 的档；负值为永久停放不计时）。
        /// </summary>
        /// <param name="realElapseSeconds">本帧真实秒增量。</param>
        /// <param name="expired">到期窗口缓冲（调用方持有并跨帧复用，稳态零分配）。</param>
        internal void AccumulateParkedAges(float realElapseSeconds, List<UIWindow> expired)
        {
            if (_parked.Count == 0)
            {
                return;
            }

            foreach (var pair in _parked)
            {
                if (!_parkedTtls.TryGetValue(pair.Key, out var ttl) || ttl < 0f)
                {
                    continue;
                }

                var age = (_parkedAges.TryGetValue(pair.Key, out var current) ? current : 0f)
                    + realElapseSeconds;
                _parkedAges[pair.Key] = age;
                if (age >= ttl)
                {
                    expired.Add(pair.Value);
                }
            }
        }

        /// <summary>
        /// 获取栈顶窗口；空栈为 <c>null</c>。
        /// </summary>
        /// <returns>栈顶窗口。</returns>
        public UIWindow GetTopWindow()
        {
            return _stack.Count > 0 ? _stack[_stack.Count - 1].Window : null;
        }

        /// <summary>
        /// 按句柄查栈内索引。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <returns>命中索引；未命中为 -1。</returns>
        private int FindIndex(UIWindowHandle handle)
        {
            for (var i = 0; i < _stack.Count; i++)
            {
                if (_stack[i].Window.Handle.Equals(handle))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// 自顶向下重算交互与逻辑深度：上方存在模态即压制；深度按 <see cref="UIDepth"/> 合成口径分层分配
        /// （同层按栈序递增一档，层间恒为 2000），并同步模态租约持有者。
        /// </summary>
        private void RecalculateInteractable()
        {
            var modalAbove = false;
            // 每层已分配的窗口数（层内序）：栈按层级升序，所以同层计数通增即可。
            var orderInLayer = 0;
            var currentLayer = int.MinValue;
            for (var i = 0; i < _stack.Count; i++)
            {
                var entry = _stack[i];
                if (entry.Window.WindowLayer != currentLayer)
                {
                    currentLayer = entry.Window.WindowLayer;
                    orderInLayer = 0;
                }

                entry.Window.Runtime.Depth = UIDepth.Compose(currentLayer, orderInLayer);
                orderInLayer++;
            }

            for (var i = _stack.Count - 1; i >= 0; i--)
            {
                var entry = _stack[i];
                var interactable = !modalAbove;
                entry.Window.Runtime.Interactable = interactable;
                entry.Window.View?.SetDepth(entry.Window.Runtime.Depth);
                entry.Window.View?.SetInteractable(interactable);
                if (entry.IsModal)
                {
                    modalAbove = true;
                }
            }

            RefreshInteractionLease();
        }

        /// <summary>
        /// 把租约持有者同步到当前最上层模态窗口；无模态时清空。
        /// </summary>
        private void RefreshInteractionLease()
        {
            var topModal = CurrentModal;
            if (topModal != null)
            {
                if (!_lease.IsHeldBy(topModal.Handle))
                {
                    _lease.Acquire(topModal.Handle, true);
                }
            }
            else if (_lease.HasModalHolder)
            {
                _lease.Release(_lease.CurrentHolder);
            }
        }
    }
}
