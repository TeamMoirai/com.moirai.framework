#if ENABLE_INPUT_SYSTEM
using System.Runtime.CompilerServices;
using UnityEngine.InputSystem;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 重绑 / 覆写的落点选择：复合部件名 &gt; 设备类别 &gt; 首条普通绑定。
    /// </summary>
    /// <remarks>
    /// 设备类别匹配让手柄上的重绑只落在手柄绑定、不改掉键盘绑定；同一设备类别内精确布局名的绑定优先于经继承关系命中的绑定。 <br />
    /// 交互重绑的候选路径由引擎归一为引入该控件的通用布局（手柄按键即 <c>&lt;Gamepad&gt;/...</c>），派生布局书写的绑定经布局继承同样命中。仅主线程。
    /// </remarks>
    internal static class BindingSelector
    {
        /// <summary>
        /// 按部件名定位复合部件；给出设备类别时只在属于该设备的部件中找（精确布局优先，其次布局继承关系）。
        /// </summary>
        /// <returns>部件绑定索引；找不到为 -1。</returns>
        internal static int FindPart(InputAction action, string partName, string deviceLayout)
        {
            var bindings = action.bindings;
            string device = NormalizeDeviceLayout(deviceLayout);
            if (device == null)
            {
                for (int i = 0; i < bindings.Count; i++)
                {
                    if (IsPart(bindings[i], partName)) return i;
                }
                return -1;
            }

            for (int i = 0; i < bindings.Count; i++)
            {
                if (IsPart(bindings[i], partName) && MatchesExactly(bindings[i], device)) return i;
            }
            for (int i = 0; i < bindings.Count; i++)
            {
                if (IsPart(bindings[i], partName) && BelongsToDevice(bindings[i], device)) return i;
            }
            return -1;
        }

        /// <summary>
        /// 交互重绑的落点：部件名 &gt; 显式设备类别 &gt; 跟随候选控件所属设备；都定不了时不回落（该设备在此动作上没有可改的绑定）。
        /// </summary>
        /// <param name="action">目标动作。</param>
        /// <param name="partName">复合部件名（空 = 非复合绑定）。</param>
        /// <param name="explicitDeviceLayout">显式限定的设备布局名；空 = 不限定。</param>
        /// <param name="candidatePath">候选控件路径（引擎归一后的写法）。</param>
        /// <returns>落点绑定索引；无可用落点为 -1。</returns>
        internal static int ResolveForRebind(InputAction action, string partName, string explicitDeviceLayout, string candidatePath)
        {
            string explicitDevice = NormalizeDeviceLayout(explicitDeviceLayout);
            string deviceLayout = explicitDevice ?? BindingPathOverlap.GetDeviceLayout(candidatePath);
            if (!string.IsNullOrEmpty(partName))
                return FindPart(action, partName, deviceLayout);

            // 候选路径无法按布局解析（按用途书写等）：回落首条普通绑定
            if (string.IsNullOrEmpty(deviceLayout)) return FindFirstPlain(action);
            return FindPlainByDevice(action, deviceLayout);
        }

        /// <summary>
        /// 显式覆写的落点：部件名 &gt; 路径所属设备类别 &gt; 首条普通绑定（显式调用保持宽松口径）。
        /// </summary>
        /// <param name="action">目标动作。</param>
        /// <param name="path">覆写控件路径。</param>
        /// <param name="partName">复合部件名（空 = 非复合绑定）。</param>
        /// <returns>落点绑定索引；无可用落点为 -1。</returns>
        internal static int ResolveForPath(InputAction action, string path, string partName)
        {
            string deviceLayout = BindingPathOverlap.GetDeviceLayout(path);
            if (!string.IsNullOrEmpty(partName))
            {
                int part = FindPart(action, partName, deviceLayout);
                return part >= 0 ? part : FindPart(action, partName, null);
            }

            if (string.IsNullOrEmpty(deviceLayout)) return FindFirstPlain(action);
            int byDevice = FindPlainByDevice(action, deviceLayout);
            return byDevice >= 0 ? byDevice : FindFirstPlain(action);
        }

        /// <summary>首条普通（非复合、非部件）绑定；没有为 -1。</summary>
        internal static int FindFirstPlain(InputAction action)
        {
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                if (IsPlain(bindings[i])) return i;
            }
            return -1;
        }

        /// <summary>属于指定设备类别的首条普通绑定：精确布局优先，其次生效路径、默认路径、控制方案分组；没有为 -1。</summary>
        internal static int FindPlainByDevice(InputAction action, string deviceLayout)
        {
            string device = NormalizeDeviceLayout(deviceLayout);
            if (device == null) return -1;

            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var binding = bindings[i];
                if (IsPlain(binding) && MatchesExactly(binding, device)) return i;
            }
            for (int i = 0; i < bindings.Count; i++)
            {
                var binding = bindings[i];
                if (IsPlain(binding) && BelongsToDevice(binding, device)) return i;
            }

            // 绑定自身不写设备布局（仅靠控制方案分组限定设备）时按方案设备表判定
            var scheme = FindControlScheme(action, device);
            if (scheme != null)
            {
                for (int i = 0; i < bindings.Count; i++)
                {
                    var binding = bindings[i];
                    if (IsPlain(binding) && BelongsToGroup(binding, scheme.Value.bindingGroup)) return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// 归一化显式设备布局名：去掉首尾空白，空串或纯空白视为未限定（返回 null）。
        /// </summary>
        /// <param name="deviceLayout">原始设备布局名。</param>
        /// <returns>去空白后的布局名；未限定为 null。</returns>
        internal static string NormalizeDeviceLayout(string deviceLayout)
        {
            if (string.IsNullOrEmpty(deviceLayout)) return null;
            string trimmed = deviceLayout.Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }

        private static bool IsPart(InputBinding binding, string partName)
        {
            return binding.isPartOfComposite && string.Equals(binding.name, partName, System.StringComparison.Ordinal);
        }

        private static bool IsPlain(InputBinding binding) => !binding.isComposite && !binding.isPartOfComposite;

        /// <summary>绑定书写或生效路径的设备布局与限定布局精确同名（忽略大小写）。</summary>
        private static bool MatchesExactly(InputBinding binding, string deviceLayout)
        {
            return string.Equals(BindingPathOverlap.GetDeviceLayout(binding.effectivePath), deviceLayout, System.StringComparison.OrdinalIgnoreCase)
                   || string.Equals(BindingPathOverlap.GetDeviceLayout(binding.path), deviceLayout, System.StringComparison.OrdinalIgnoreCase);
        }

        private static bool BelongsToDevice(InputBinding binding, string deviceLayout)
        {
            if (string.IsNullOrEmpty(deviceLayout)) return true;
            return BindingPathOverlap.MatchesDevice(binding.effectivePath, deviceLayout)
                   || BindingPathOverlap.MatchesDevice(binding.path, deviceLayout);
        }

        private static bool BelongsToGroup(InputBinding binding, string bindingGroup)
        {
            if (string.IsNullOrEmpty(binding.groups) || string.IsNullOrEmpty(bindingGroup)) return false;
            foreach (string group in binding.groups.Split(',', ' '))
            {
                if (string.Equals(group, bindingGroup, System.StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>设备表包含该设备类别的首个控制方案；资产未声明控制方案或无匹配为 null。</summary>
        private static InputControlScheme? FindControlScheme(InputAction action, string deviceLayout)
        {
            var asset = action.actionMap.asset;
            if (asset == null) return null;

            var schemes = asset.controlSchemes;
            for (int i = 0; i < schemes.Count; i++)
            {
                var requirements = schemes[i].deviceRequirements;
                for (int j = 0; j < requirements.Count; j++)
                {
                    if (BindingPathOverlap.MatchesDevice(requirements[j].controlPath, deviceLayout))
                        return schemes[i];
                }
            }
            return null;
        }
    }
}
#endif
