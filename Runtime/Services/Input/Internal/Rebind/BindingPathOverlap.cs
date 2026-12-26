#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 两条绑定路径的指向关系。
    /// </summary>
    internal enum EBindingPathOverlap : byte
    {
        /// <summary>互不相干（空路径表示未绑定，不与任何路径重叠）。</summary>
        None = 0,

        /// <summary>指向同一控件。</summary>
        Same,

        /// <summary>一条是另一条的父控件（如 dpad 与 dpad/up）。</summary>
        Nested,
    }

    /// <summary>
    /// 不依赖已连接设备，判断两条绑定路径是否作用在同一控件上：供撞键检查与落点选择使用。
    /// </summary>
    /// <remarks>
    /// 只理解 <c>&lt;布局&gt;/控件/子控件</c> 写法：设备布局有继承关系即视为同一设备（<c>&lt;DualShockGamepad&gt;</c> 属于 <c>&lt;Gamepad&gt;</c>）， <br />
    /// 首段控件名按布局别名归一（cross → buttonSouth），父子控件视为部分重叠。 <br />
    /// 带用途、显示名、通配符或按设备名书写的路径无法这样比较，退回为忽略大小写的字符串比较。 <br />
    /// 解析结果按路径缓存，布局注册变化时清空；缓存命中后不分配。仅主线程。
    /// </remarks>
    internal static class BindingPathOverlap
    {
        private const int PATH_CACHE_CAPACITY = 64;
        private const int LAYOUT_PAIR_CAPACITY = 16;

        /// <summary>路径的结构化解析：设备布局 + 已归一的控件名序列；<see cref="Device"/> 为 null 表示无法按布局比较。</summary>
        private readonly struct ParsedPath
        {
            public static readonly ParsedPath Unparsed = new ParsedPath(null, Array.Empty<string>());

            /// <summary>小写设备布局名。</summary>
            public readonly string Device;

            /// <summary>小写控件名，首段已按布局别名归一。</summary>
            public readonly string[] Controls;

            public ParsedPath(string device, string[] controls)
            {
                Device = device;
                Controls = controls;
            }
        }

        private static readonly Dictionary<string, ParsedPath> s_ParsedPaths =
            new Dictionary<string, ParsedPath>(PATH_CACHE_CAPACITY, StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<(string, string), bool> s_RelatedLayouts =
            new Dictionary<(string, string), bool>(LAYOUT_PAIR_CAPACITY);

        private static bool s_ListeningForLayoutChange;

        /// <summary>
        /// 两条路径的指向关系。
        /// </summary>
        /// <param name="a">第一条绑定路径。</param>
        /// <param name="b">第二条绑定路径。</param>
        internal static EBindingPathOverlap Compare(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return EBindingPathOverlap.None;
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return EBindingPathOverlap.Same;

            ParsedPath left = Get(a);
            ParsedPath right = Get(b);
            if (left.Device == null || right.Device == null || !AreRelatedLayouts(left.Device, right.Device))
                return EBindingPathOverlap.None;

            int shared = Math.Min(left.Controls.Length, right.Controls.Length);
            for (int i = 0; i < shared; i++)
            {
                if (!string.Equals(left.Controls[i], right.Controls[i], StringComparison.Ordinal))
                    return EBindingPathOverlap.None;
            }

            return left.Controls.Length == right.Controls.Length
                ? EBindingPathOverlap.Same
                : EBindingPathOverlap.Nested;
        }

        /// <summary>两条路径是否命中同一控件或互为父子控件。</summary>
        internal static bool Overlaps(string a, string b) => Compare(a, b) != EBindingPathOverlap.None;

        /// <summary>
        /// 按冲突口径判断指向关系是否构成冲突：同一控件恒算冲突，父子重叠仅在 <paramref name="conflictOnNested"/> 为真时算冲突。
        /// </summary>
        /// <param name="overlap">两条路径的指向关系。</param>
        /// <param name="conflictOnNested">是否把父子控件算作冲突。</param>
        /// <returns>构成冲突时为 true。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool IsConflict(EBindingPathOverlap overlap, bool conflictOnNested)
        {
            return overlap == EBindingPathOverlap.Same || (conflictOnNested && overlap == EBindingPathOverlap.Nested);
        }

        /// <summary>
        /// 取路径的设备布局名（小写）；无法按布局解析（用途、显示名、通配符或按设备名书写）时为 null。
        /// </summary>
        internal static string GetDeviceLayout(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            return Get(path).Device;
        }

        /// <summary>
        /// 路径是否落在指定设备布局的设备之下（布局任一方向有继承关系都算：手柄按键的候选路径是 <c>&lt;Gamepad&gt;/...</c>，绑定可能按派生布局书写）。
        /// </summary>
        internal static bool MatchesDevice(string path, string deviceLayout)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(deviceLayout)) return false;

            string pathDevice = Get(path).Device;
            if (pathDevice == null) return false;
            return AreRelatedLayouts(pathDevice, deviceLayout.ToLowerInvariant());
        }

        /// <summary>
        /// 在资产全部动作中查找与候选路径冲突的绑定（目标动作自身除外，复合根绑定不参与，部件按生效路径参与）。
        /// </summary>
        /// <param name="asset">动作资产。</param>
        /// <param name="target">目标动作（自身不参与冲突判定）。</param>
        /// <param name="candidatePath">候选生效路径。</param>
        /// <param name="conflictOnNested">是否把父子控件（如 dpad 与 dpad/up）算作冲突。</param>
        /// <param name="conflictAction">冲突所在动作（无冲突时为 null）。</param>
        /// <returns>冲突绑定在其动作内的索引；无冲突为 -1。</returns>
        internal static int FindConflict(InputActionAsset asset, InputAction target, string candidatePath,
            bool conflictOnNested, out InputAction conflictAction)
        {
            conflictAction = null;
            if (asset == null || target == null || string.IsNullOrEmpty(candidatePath)) return -1;

            var maps = asset.actionMaps;
            for (int i = 0; i < maps.Count; i++)
            {
                var actions = maps[i].actions;
                for (int j = 0; j < actions.Count; j++)
                {
                    var other = actions[j];
                    if (ReferenceEquals(other, target)) continue;

                    var bindings = other.bindings;
                    for (int k = 0; k < bindings.Count; k++)
                    {
                        var binding = bindings[k];
                        if (binding.isComposite) continue;

                        if (IsConflict(Compare(binding.effectivePath, candidatePath), conflictOnNested))
                        {
                            conflictAction = other;
                            return k;
                        }
                    }
                }
            }
            return -1;
        }

        private static ParsedPath Get(string path)
        {
            if (s_ParsedPaths.TryGetValue(path, out ParsedPath parsed)) return parsed;

            if (!s_ListeningForLayoutChange)
            {
                // 布局注册变化后别名与继承关系都可能变，整表失效
                InputSystem.onLayoutChange += HandleLayoutChange;
                s_ListeningForLayoutChange = true;
            }

            parsed = Parse(path);
            s_ParsedPaths.Add(path, parsed);
            return parsed;
        }

        private static void HandleLayoutChange(string layoutName, InputControlLayoutChange change) => ClearCache();

        private static ParsedPath Parse(string path)
        {
            try
            {
                string device = null;
                string[] controls = Array.Empty<string>();
                var parts = new List<string>(2);
                foreach (InputControlPath.ParsedPathComponent component in InputControlPath.Parse(path))
                {
                    if (!string.IsNullOrEmpty(component.displayName)) return ParsedPath.Unparsed;
                    foreach (string _ in component.usages) return ParsedPath.Unparsed;

                    string layout = component.layout;
                    string name = component.name;
                    if (device == null)
                    {
                        // 设备段必须是 <布局>；按设备名（/MyGamepad）书写的路径无法与布局比较
                        if (string.IsNullOrEmpty(layout) || !string.IsNullOrEmpty(name)) return ParsedPath.Unparsed;
                        device = layout.ToLowerInvariant();
                        continue;
                    }

                    if (!string.IsNullOrEmpty(layout) || string.IsNullOrEmpty(name) || name.IndexOf('*') >= 0)
                        return ParsedPath.Unparsed;
                    parts.Add(name.ToLowerInvariant());
                }

                if (device == null) return ParsedPath.Unparsed;
                if (parts.Count > 0) parts[0] = ResolveAlias(device, parts[0]);
                controls = parts.ToArray();
                return new ParsedPath(device, controls);
            }
            catch (Exception)
            {
                // 无法解析的路径只能按字符串比较，不能让撞键检查因一条奇怪的绑定而失败
                return ParsedPath.Unparsed;
            }
        }

        /// <summary>
        /// 把设备上的控件名归一到布局里的规范名（cross → buttonSouth）。
        /// </summary>
        private static string ResolveAlias(string deviceLayout, string name)
        {
            InputControlLayout layout = InputSystem.LoadLayout(deviceLayout);
            if (layout == null) return name;

            var items = layout.controls;
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].name.ToString(), name, StringComparison.OrdinalIgnoreCase)) return name;
            }

            for (int i = 0; i < items.Count; i++)
            {
                var aliases = items[i].aliases;
                for (int j = 0; j < aliases.Count; j++)
                {
                    if (string.Equals(aliases[j].ToString(), name, StringComparison.OrdinalIgnoreCase))
                        return items[i].name.ToString().ToLowerInvariant();
                }
            }

            return name;
        }

        private static bool AreRelatedLayouts(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.Ordinal)) return true;

            (string, string) pair = string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
            if (s_RelatedLayouts.TryGetValue(pair, out bool related)) return related;

            try
            {
                related = InputSystem.IsFirstLayoutBasedOnSecond(a, b) || InputSystem.IsFirstLayoutBasedOnSecond(b, a);
            }
            catch (Exception)
            {
                related = false;
            }

            s_RelatedLayouts.Add(pair, related);
            return related;
        }

        private static void ClearCache()
        {
            s_ParsedPaths.Clear();
            s_RelatedLayouts.Clear();
        }
    }
}
#endif
