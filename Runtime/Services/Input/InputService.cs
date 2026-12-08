using Moirai.Atropos;
using Moirai.Atropos.UI.Core;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入服务外观（Facade）：统一的静态输入访问入口；输入后端经 <see cref="InputServiceSettings"/> 选择。
    /// </summary>
    /// <remarks>
    /// 懒装配经 <c>GetHandlerFromSettings</c> 从 <see cref="InputServiceSettings"/> 解析， <br />
    /// 未配置则回退 <see cref="CreateDefaultHandler"/>。
    /// <c>Handler</c> 属性由 <c>ProviderHandlerHostGenerator</c> 源生成器生成（线程安全懒加载）。
    /// 全部 API 经 <c>Internal_PeekHandler()?.</c> 静默降级：未注册或未初始化时返回安全默认值。
    /// </remarks>
    // 依赖说明：经 GameServices 解析 IUIService 实例读取 CurrentModal；模态位由 UI 服务的 SynchronizeModalSuppression 直接同步。
    // 依赖单向声明（Input → UI）：UI 侧对 Input 只有静态门面的运行时软消费（PreventInteractionUI 读写，未就绪静默忽略），
    // 双向硬声明会构成拓扑环，故 UI 侧不反向声明。
    [ProviderHandlerHost(typeof(IInputService))]
    public static partial class InputService
    {
        #region 生命周期 [LIFECYCLE]

        // 保留手写不走声明默认：两支输入后端由引擎宏门控（另一档输入配置下特性里的 typeof 编译不过），
        // InputServiceSettings 的字段初始化器也依赖本工厂播种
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
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IInputService GetHandlerFromSettings()
        {
            return InputServiceSettings.InputServiceHandler;
        }

        /// <summary>
        /// 容器编排（后端 OnInit 经 Manager 钩子调用）：订阅对焦与窗口开合广播。
        /// </summary>
        internal static void OnHandlerInitialized()
        {
            GameApp.onApplicationFocus += ResetInput;
        }

        /// <summary>
        /// 容器收尾（后端 OnShutdown 经 Manager 钩子调用）：摘对焦与窗口开合订阅。
        /// </summary>
        internal static void OnHandlerShuttingDown()
        {
            GameApp.onApplicationFocus -= ResetInput;
        }

        #endregion

        #region 状态管理 [STATE MANAGEMENT]

        /// <summary>获取或设置是否启用输入（未就绪时读取为 false，写入静默忽略）。</summary>
        /// <remarks>
        /// 禁用即全局硬门控：动作类查询（按钮/轴/向量）一律返回默认值，无需消费者自查。 <br />
        /// Input System 后端同时整体禁用全部上下文 Map；鼠标查询不参与门控。
        /// </remarks>
        public static bool Enabled
        {
            get => Internal_PeekHandler()?.Enabled ?? false;
            set
            {
                if (Internal_PeekHandler() == null) return;
                Internal_PeekHandler().Enabled = value;
            }
        }

        /// <summary>获取或设置是否锁定玩家控制器（未就绪时读取为 false，写入静默忽略）。</summary>
        /// <remarks>
        /// Input System 后端中心化强制：锁定（含 UI 模态联动）时玩家上下文 Map 整体禁用，玩家查询返回默认值而 UI Map 保持可用。 <br />
        /// 旧版/移动端后端无 Map 概念，该状态仅供消费者协作自查。
        /// </remarks>
        public static bool LockPlayerController
        {
            get => Internal_PeekHandler()?.LockPlayerController ?? false;
            set
            {
                if (Internal_PeekHandler() == null) return;
                Internal_PeekHandler().LockPlayerController = value;
            }
        }

        /// <summary>获取或设置是否禁止 UI 交互（未就绪时读取为 false，写入静默忽略）。</summary>
        /// <remarks>Input System 后端中心化强制：禁止时 UI 上下文 Map 整体禁用；UI 侧交互（UIServiceHelper/UIHotKey 等）亦会自查该状态。</remarks>
        public static bool PreventInteractionUI
        {
            get => Internal_PeekHandler()?.PreventInteractionUI ?? false;
            set
            {
                if (Internal_PeekHandler() == null) return;
                Internal_PeekHandler().PreventInteractionUI = value;
            }
        }

        /// <summary>获取当前输入处理器。</summary>
        public static IInputService CurrentHandler => Internal_PeekHandler();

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
        /// <returns>返回驱动此动作的控件或绑定的当前值（未就绪时为 0）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetFloat(string actionName, string actionGroup = "") =>
            Internal_PeekHandler()?.GetFloat(actionName, actionGroup) ?? 0f;

        /// <summary>
        /// 获取指定输入动作的 Vector2。
        /// </summary>
        /// <param name="actionName">输入动作名，如果为全称则 actionGroup 置空。</param>
        /// <param name="actionGroup">输入动作分组。</param>
        /// <returns>返回驱动此动作的控件或绑定的当前值（未就绪时为 zero）。</returns>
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

        #region 事件 [EVENTS]

        // 失焦/回焦联动：重复焦点事件去重，避免连续失焦把记录值覆盖为 false 导致回焦后输入永久关闭
        private static readonly FocusInputGuard s_FocusGuard = new FocusInputGuard();

        /// <summary>
        /// 对焦联动：把 <see cref="GameApp.onApplicationFocus"/> 的回执换算成输入总开关的目标值。
        /// </summary>
        /// <param name="hasFocus">本次对焦真值，<c>false</c> 为失焦。</param>
        private static void ResetInput(bool hasFocus)
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            bool? target = s_FocusGuard.Evaluate(hasFocus, handler.Enabled);
            if (target.HasValue) handler.Enabled = target.Value;
        }

        /// <summary>
        /// 供 UI 服务在模态位翻转时同步输入处理器（替代旧 UI 门面静态开合事件）。
        /// </summary>
        /// <param name="hasModal">当前是否存在模态窗。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void RefreshUIModal(bool hasModal)
        {
            Internal_PeekHandler()?.SetUIModal(hasModal);
        }

#if UNITY_EDITOR
        /// <summary>
        /// 编辑器禁用 Domain Reload 的 Enter Play Mode 设置下重置静态字段——失焦记录不得跨 Play 会话残留。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ResetStaticsForDomainReloadDisabled()
        {
            s_FocusGuard.Reset();
        }
#endif

        #endregion
    }
}
