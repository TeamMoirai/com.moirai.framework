using System.Collections.Generic;
using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 虚拟输入组件注册表：InputButton/InputAxes 在 OnEnable/OnDisable 自注册与注销。
    /// </summary>
    /// <remarks>
    /// 延迟实例化（对象池、动态生成）的虚拟按键与摇杆始终可被 <see cref="UIMobileInputBackend"/> 查询到，销毁后不残留引用。 <br />
    /// 重名动作以后注册者为准（覆盖），并输出告警。 <br />
    /// <see cref="Version"/> 在每次改变注册表内容时自增（注册、覆盖、注销或惰性移除），供解析缓存做整体失效判据。 <br />
    /// 仅主线程。
    /// </remarks>
    public static class UIMobileInputRegistry
    {
        private static readonly Dictionary<string, InputButton> s_Buttons = new Dictionary<string, InputButton>();
        private static readonly Dictionary<string, InputAxes> s_Axes = new Dictionary<string, InputAxes>();
        private static int s_Version;

        /// <summary>当前注册的全部虚拟按钮（只读视图，元素顺序不保证）。</summary>
        public static IReadOnlyCollection<InputButton> Buttons => s_Buttons.Values;

        /// <summary>当前注册的全部虚拟摇杆（只读视图，元素顺序不保证）。</summary>
        public static IReadOnlyCollection<InputAxes> Axes => s_Axes.Values;

        /// <summary>注册表变更版本号：每次改变注册表内容的操作自增。</summary>
        /// <remarks>供解析方做可失效缓存——版本一致时可复用已解析结果，注册表变动后解析缓存整体失效。</remarks>
        public static int Version => s_Version;

        /// <summary>
        /// 按动作名查询虚拟按钮；命中的组件若已被销毁则惰性清除并返回 false。
        /// </summary>
        /// <param name="actionName">虚拟按钮动作名（空或 null 直接返回 false）。</param>
        /// <param name="button">查到的虚拟按钮实例。</param>
        /// <returns>是否查到存活实例。</returns>
        public static bool TryGetButton(string actionName, out InputButton button)
        {
            if (string.IsNullOrEmpty(actionName))
            {
                button = null;
                return false;
            }

            if (!s_Buttons.TryGetValue(actionName, out button)) return false;

            if (button == null)
            {
                s_Buttons.Remove(actionName);
                s_Version++;
                button = null;
                return false;
            }

            return true;
        }

        /// <summary>
        /// 按动作名查询虚拟摇杆；命中的组件若已被销毁则惰性清除并返回 false。
        /// </summary>
        /// <param name="actionName">虚拟摇杆动作名（空或 null 直接返回 false）。</param>
        /// <param name="axes">查到的虚拟摇杆实例。</param>
        /// <returns>是否查到存活实例。</returns>
        public static bool TryGetAxes(string actionName, out InputAxes axes)
        {
            if (string.IsNullOrEmpty(actionName))
            {
                axes = null;
                return false;
            }

            if (!s_Axes.TryGetValue(actionName, out axes)) return false;

            if (axes == null)
            {
                s_Axes.Remove(actionName);
                s_Version++;
                axes = null;
                return false;
            }

            return true;
        }

        internal static void Register(InputButton button)
        {
            if (button == null) return;

            string actionName = button.ActionName;
            if (string.IsNullOrEmpty(actionName))
            {
                LogUtility.Warning($"InputButton '{button.name}' has an empty ActionName — registration skipped.");
                return;
            }

            string previousName = button.RegisteredActionName;
            if (!string.IsNullOrEmpty(previousName) &&
                !string.Equals(previousName, actionName, System.StringComparison.Ordinal) &&
                s_Buttons.TryGetValue(previousName, out InputButton previousMapped) &&
                ReferenceEquals(previousMapped, button))
            {
                // 组件改名后重新注册时移除旧键上的自身映射，避免旧名残留指向同一组件
                s_Buttons.Remove(previousName);
            }

            if (s_Buttons.TryGetValue(actionName, out InputButton existing) && existing != null &&
                !ReferenceEquals(existing, button))
            {
                LogUtility.Warning($"Duplicate InputButton action name '{actionName}' — overriding previous registration.");
            }

            s_Buttons[actionName] = button;
            button.RegisteredActionName = actionName;
            s_Version++;
        }

        internal static void Unregister(InputButton button)
        {
            if (button == null) return;

            string registeredName = button.RegisteredActionName;
            string key = string.IsNullOrEmpty(registeredName) ? button.ActionName : registeredName;
            bool removed = false;
            if (!string.IsNullOrEmpty(key) &&
                s_Buttons.TryGetValue(key, out InputButton existing) &&
                ReferenceEquals(existing, button))
            {
                s_Buttons.Remove(key);
                removed = true;
            }

            button.RegisteredActionName = null;
            if (removed) s_Version++;
        }

        internal static void Register(InputAxes axes)
        {
            if (axes == null) return;

            string actionName = axes.ActionName;
            if (string.IsNullOrEmpty(actionName))
            {
                LogUtility.Warning($"InputAxes '{axes.name}' has an empty ActionName — registration skipped.");
                return;
            }

            string previousName = axes.RegisteredActionName;
            if (!string.IsNullOrEmpty(previousName) &&
                !string.Equals(previousName, actionName, System.StringComparison.Ordinal) &&
                s_Axes.TryGetValue(previousName, out InputAxes previousMapped) &&
                ReferenceEquals(previousMapped, axes))
            {
                s_Axes.Remove(previousName);
            }

            if (s_Axes.TryGetValue(actionName, out InputAxes existing) && existing != null &&
                !ReferenceEquals(existing, axes))
            {
                LogUtility.Warning($"Duplicate InputAxes action name '{actionName}' — overriding previous registration.");
            }

            s_Axes[actionName] = axes;
            axes.RegisteredActionName = actionName;
            s_Version++;
        }

        internal static void Unregister(InputAxes axes)
        {
            if (axes == null) return;

            string registeredName = axes.RegisteredActionName;
            string key = string.IsNullOrEmpty(registeredName) ? axes.ActionName : registeredName;
            bool removed = false;
            if (!string.IsNullOrEmpty(key) &&
                s_Axes.TryGetValue(key, out InputAxes existing) &&
                ReferenceEquals(existing, axes))
            {
                s_Axes.Remove(key);
                removed = true;
            }

            axes.RegisteredActionName = null;
            if (removed) s_Version++;
        }

        /// <summary>
        /// 重置当前注册的全部虚拟组件状态（遍历具体字典值集合的结构枚举器，零装箱分配）。
        /// </summary>
        internal static void ResetAllStates()
        {
            foreach (var inputButton in s_Buttons.Values)
            {
                if (inputButton != null) inputButton.ResetState();
            }

            foreach (var inputAxes in s_Axes.Values)
            {
                if (inputAxes != null) inputAxes.ResetState();
            }
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStaticsForDomainReloadDisabled()
        {
            foreach (var button in s_Buttons.Values)
            {
                if (button != null) button.RegisteredActionName = null;
            }

            foreach (var axes in s_Axes.Values)
            {
                if (axes != null) axes.RegisteredActionName = null;
            }

            s_Buttons.Clear();
            s_Axes.Clear();
            s_Version = 0;
        }
#endif
    }
}
