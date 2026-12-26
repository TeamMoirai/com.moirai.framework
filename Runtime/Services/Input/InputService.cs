using System;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入服务外观（Facade）：统一的静态输入访问入口；输入后端经 <see cref="InputServiceSettings"/> 选择。
    /// </summary>
    /// <remarks>
    /// 懒装配经 <c>GetHandlerFromSettings</c> 从 <see cref="InputServiceSettings"/> 解析， <br />
    /// 未配置则回退 <see cref="CreateDefaultHandler"/>。 <br />
    /// <c>Handler</c> 属性由 <c>ProviderHandlerHostGenerator</c> 源生成器生成。 <br />
    /// 全部 API 经 <c>Internal_PeekHandler()</c> 静默降级：未注册或未初始化时返回安全默认值，不触发懒装配。 <br />
    /// 应用焦点联动与会话复位归属后端基座（<c>InputBackend</c>），门面不持有任何运行期状态。
    /// </remarks>
    [ProviderHandlerHost(typeof(IInputService))]
    public static partial class InputService
    {
        #region 生命周期 [LIFECYCLE]

        /// <summary>
        /// 创建默认输入处理器（settings 未配置时的代码兜底，按编译符号选择输入后端）。
        /// </summary>
        /// <returns>默认输入处理器实例；无可用输入后端时返回 <c>null</c>。</returns>
        internal static IInputService CreateDefaultHandler()
        {
#if ENABLE_INPUT_SYSTEM
            return new UnityInputSystemBackend();
#elif ENABLE_LEGACY_INPUT_MANAGER
            return new UnityInputManagerBackend();
#else
            return null;
#endif
        }

        /// <summary>
        /// 从 <see cref="InputServiceSettings"/> 解析输入处理器。
        /// </summary>
        /// <remarks>生成宿主装配体的工厂入口（<c>WarmHandler</c> / <c>LazyAssemble</c> 共用）。</remarks>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IInputService GetHandlerFromSettings()
        {
            return InputServiceSettings.InputServiceHandler;
        }

        #endregion

        #region 状态管理 [STATE MANAGEMENT]

        /// <summary>获取或设置是否启用输入（未就绪时读取为 false，写入静默忽略）。</summary>
        /// <remarks>
        /// 禁用即全局硬门控：动作类查询一律返回默认值；Input System 后端同时整体禁用受管上下文 Map；鼠标查询不参与门控。 <br />
        /// 应用失焦不改写本位，而是并入 <see cref="LockPlayerController"/> / <see cref="PreventInteractionUI"/> 的有效读取。
        /// </remarks>
        public static bool Enabled
        {
            get => Internal_PeekHandler()?.Enabled ?? false;
            set
            {
                var handler = Internal_PeekHandler();
                if (handler != null) handler.Enabled = value;
            }
        }

        /// <summary>获取或设置是否锁定玩家控制器（未就绪时读取为 false，写入静默忽略）。</summary>
        /// <remarks>
        /// 读取为有效值：未启用、应用失焦、被计数锁持有或有 UI 模态时均为 true；写入只改这一位。 <br />
        /// Input System 后端中心化强制：锁定（含 UI 模态联动）时玩家上下文 Map 整体禁用，UI Map 保持可用。 <br />
        /// 旧版/移动端后端无 Map 概念，该状态供消费者协作自查。需要所有权的调用方改用 <see cref="AcquirePlayerLock"/>。
        /// </remarks>
        public static bool LockPlayerController
        {
            get => Internal_PeekHandler()?.LockPlayerController ?? false;
            set
            {
                var handler = Internal_PeekHandler();
                if (handler != null) handler.LockPlayerController = value;
            }
        }

        /// <summary>获取或设置是否禁止 UI 交互（未就绪时读取为 false，写入静默忽略）。</summary>
        /// <remarks>
        /// 读取为有效值：未启用、应用失焦或被计数锁持有时均为 true；写入只改这一位。 <br />
        /// Input System 后端中心化强制：禁止时 UI 上下文 Map 整体禁用；UI 侧交互亦会自查该状态。需要所有权的调用方改用 <see cref="AcquireUILock"/>。
        /// </remarks>
        public static bool PreventInteractionUI
        {
            get => Internal_PeekHandler()?.PreventInteractionUI ?? false;
            set
            {
                var handler = Internal_PeekHandler();
                if (handler != null) handler.PreventInteractionUI = value;
            }
        }

        /// <summary>获取当前输入处理器。</summary>
        public static IInputService CurrentHandler => Internal_PeekHandler();

        #endregion

        #region 计数锁 [COUNTED LOCKS]

        /// <summary>
        /// 获取玩家输入计数锁的作用域：持有期间玩家上下文保持压制（与置位 <see cref="LockPlayerController"/> 同效），释放时只撤掉本作用域这一层。
        /// </summary>
        /// <remarks>处理器未就绪时返回空操作句柄，且该句柄不会在后端就绪后自动生效——需要跨装配持有锁的组件应在就绪后（如 <c>Start</c>）重试或改用 <see cref="PreventInputOnEnable"/>。</remarks>
        /// <returns>释放即解锁的作用域；处理器未就绪时返回空操作句柄，调用方无需判空。</returns>
        public static IDisposable AcquirePlayerLock()
        {
            var handler = Internal_PeekHandler();
            return handler is IInputLockCapability capability ? capability.AcquirePlayerLock() : InputLockScope.None;
        }

        /// <summary>
        /// 获取 UI 交互计数锁的作用域：持有期间 UI 交互保持压制（与置位 <see cref="PreventInteractionUI"/> 同效），释放时只撤掉本作用域这一层。
        /// </summary>
        /// <remarks>处理器未就绪时返回空操作句柄，且该句柄不会在后端就绪后自动生效——需要跨装配持有锁的组件应在就绪后（如 <c>Start</c>）重试或改用 <see cref="PreventInputOnEnable"/>。</remarks>
        /// <returns>释放即解锁的作用域；处理器未就绪时返回空操作句柄，调用方无需判空。</returns>
        public static IDisposable AcquireUILock()
        {
            var handler = Internal_PeekHandler();
            return handler is IInputLockCapability capability ? capability.AcquireUILock() : InputLockScope.None;
        }

        #endregion

        #region 输入查询 [INPUT QUERIES]

        /// <summary>
        /// 按钮是否被按下。
        /// </summary>
        /// <param name="actionName">输入动作名，如果为全称则 actionGroup 置空。</param>
        /// <param name="actionGroup">输入动作分组。</param>
        /// <returns>是否按下（未就绪时为 false）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool GetButtonDown(string actionName, string actionGroup = "") =>
            Internal_PeekHandler()?.GetButtonDown(actionName, actionGroup) ?? false;

        /// <summary>
        /// 按钮是否被松开。
        /// </summary>
        /// <param name="actionName">输入动作名，如果为全称则 actionGroup 置空。</param>
        /// <param name="actionGroup">输入动作分组。</param>
        /// <returns>是否抬起（未就绪时为 false）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool GetButtonUp(string actionName, string actionGroup = "") =>
            Internal_PeekHandler()?.GetButtonUp(actionName, actionGroup) ?? false;

        /// <summary>
        /// 按钮是否被按住（<see cref="GetBool"/> 的别名，保留以贴近旧版 Input 习惯命名）。
        /// </summary>
        /// <param name="actionName">输入动作名，如果为全称则 actionGroup 置空。</param>
        /// <param name="actionGroup">输入动作分组。</param>
        /// <returns>是否按住（未就绪时为 false）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool GetButtonPressed(string actionName, string actionGroup = "") =>
            GetBool(actionName, actionGroup);

        /// <summary>
        /// 按钮是否被按住（<see cref="GetBool"/> 的别名，保留以贴近旧版 Input 习惯命名）。
        /// </summary>
        /// <param name="actionName">输入动作名，如果为全称则 actionGroup 置空。</param>
        /// <param name="actionGroup">输入动作分组。</param>
        /// <returns>是否按住（未就绪时为 false）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool GetButton(string actionName, string actionGroup = "") =>
            GetBool(actionName, actionGroup);

        /// <summary>
        /// 获取指定输入动作的 bool。
        /// </summary>
        /// <param name="actionName">输入动作名，如果为全称则 actionGroup 置空。</param>
        /// <param name="actionGroup">输入动作分组。</param>
        /// <returns>按钮状态布尔值（未就绪时为 false）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool GetBool(string actionName, string actionGroup = "") =>
            Internal_PeekHandler()?.GetBool(actionName, actionGroup) ?? false;

        /// <summary>
        /// 获取指定输入动作的 float。
        /// </summary>
        /// <param name="actionName">输入动作名，如果为全称则 actionGroup 置空。</param>
        /// <param name="actionGroup">输入动作分组。</param>
        /// <returns>驱动此动作的控件或绑定当前值（未就绪时为 0）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetFloat(string actionName, string actionGroup = "") =>
            Internal_PeekHandler()?.GetFloat(actionName, actionGroup) ?? 0f;

        /// <summary>
        /// 获取指定输入动作的 Vector2。
        /// </summary>
        /// <param name="actionName">输入动作名，如果为全称则 actionGroup 置空。</param>
        /// <param name="actionGroup">输入动作分组。</param>
        /// <returns>驱动此动作的控件或绑定当前值（未就绪时为 zero）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2 GetVector2(string actionName, string actionGroup = "") =>
            Internal_PeekHandler()?.GetVector2(actionName, actionGroup) ?? Vector2.zero;

        /// <summary>
        /// 获取是否按下指定鼠标按键。
        /// </summary>
        /// <param name="button">鼠标按键。</param>
        /// <returns>是否在本帧按下（未就绪时为 false）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool GetMouseButtonDown(EMouseButton button) =>
            Internal_PeekHandler()?.GetMouseButtonDown(button) ?? false;

        /// <summary>
        /// 获取是否抬起指定鼠标按键。
        /// </summary>
        /// <param name="button">鼠标按键。</param>
        /// <returns>是否在本帧抬起（未就绪时为 false）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool GetMouseButtonUp(EMouseButton button) =>
            Internal_PeekHandler()?.GetMouseButtonUp(button) ?? false;

        /// <summary>
        /// 获取是否按住指定鼠标按键。
        /// </summary>
        /// <param name="button">鼠标按键。</param>
        /// <returns>是否正在按住（未就绪时为 false）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool GetMouseButtonPressed(EMouseButton button) =>
            Internal_PeekHandler()?.GetMouseButtonPressed(button) ?? false;

        /// <summary>
        /// 返回鼠标的当前位置。
        /// </summary>
        /// <returns>鼠标屏幕坐标（未就绪时为 zero）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2 GetMousePosition() =>
            Internal_PeekHandler()?.GetMousePosition() ?? Vector2.zero;

        /// <summary>
        /// 获取鼠标滚轮滚动值。
        /// </summary>
        /// <returns>滚轮滚动增量（未就绪时为 zero）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2 GetScrollDelta() =>
            Internal_PeekHandler()?.GetScrollDelta() ?? Vector2.zero;

        #endregion
    }
}
