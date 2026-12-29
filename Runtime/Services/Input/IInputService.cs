using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入服务契约（策略模式契约接口，纯契约，不含状态字段）：输入后端的唯一实现契约，也是服务互调与单测的注入契约。
    /// </summary>
    /// <remarks>
    /// 状态组合语义（Enabled/应用焦点/LockPlayerController/PreventInteractionUI/UIModal）由实现类经 <see cref="InputGate"/> 组合持有：
    /// <see cref="LockPlayerController"/> / <see cref="PreventInteractionUI"/> 读有效值、写裸标志。 <br />
    /// 门控契约：<c>Enabled=false</c> 或应用失焦为全局硬门控，所有后端必须在动作类查询入口检查并降级。 <br />
    /// 玩家/UI 上下文压制的强制方式由后端能力决定（Input System 经 Action Map 切换中心强制，无 Map 概念的后端仅供消费者协作自查）。 <br />
    /// 鼠标查询不参与门控。实现约束：实现类须继承 <see cref="InputBackend"/>（公开契约基座，绑定即注册进容器，生命周期由容器拓扑驱动）。
    /// </remarks>
    public interface IInputService
    {
        #region 状态契约 [STATE CONTRACT]

        /// <summary>获取或设置是否启用输入（显式位；应用焦点联动不改写本位，只并入有效压制）。</summary>
        bool Enabled { get; set; }

        /// <summary>获取或设置是否锁定玩家控制器（读取为有效值：未启用、失焦、被计数锁持有或有 UI 模态时为 true；写入只改这一位）。</summary>
        bool LockPlayerController { get; set; }

        /// <summary>获取或设置是否禁止 UI 交互（读取为有效值：未启用、失焦或被计数锁持有时为 true；写入只改这一位）。</summary>
        bool PreventInteractionUI { get; set; }

        /// <summary>
        /// 设置 UI 模态状态。由 UI 服务后端在模态位翻转时同步（经容器按本契约解析）。
        /// </summary>
        void SetUIModal(bool hasModal);

        #endregion

        #region 按钮 [BUTTON]

        /// <summary>
        /// 按钮是否被按下。
        /// </summary>
        /// <param name="actionName">输入动作名，如果为全称则 actionGroup 置空。</param>
        bool GetButtonDown(string actionName, string actionGroup = "");

        /// <summary>
        /// 按钮是否被松开。
        /// </summary>
        bool GetButtonUp(string actionName, string actionGroup = "");

        #endregion

        #region 动作值 [ACTION VALUE]

        /// <summary>
        /// 获取指定输入动作的 bool。
        /// </summary>
        bool GetBool(string actionName, string actionGroup = "");

        /// <summary>
        /// 获取指定输入动作的 float。
        /// </summary>
        float GetFloat(string actionName, string actionGroup = "");

        /// <summary>
        /// 获取指定输入动作的 Vector2。
        /// </summary>
        Vector2 GetVector2(string actionName, string actionGroup = "");

        #endregion

        #region 鼠标 [MOUSE]

        /// <summary>
        /// 按下鼠标按键。
        /// </summary>
        bool GetMouseButtonDown(EMouseButton button);

        /// <summary>
        /// 抬起鼠标按键。
        /// </summary>
        bool GetMouseButtonUp(EMouseButton button);

        /// <summary>
        /// 按住鼠标按键。
        /// </summary>
        bool GetMouseButtonPressed(EMouseButton button);

        /// <summary>
        /// 返回鼠标的当前位置。
        /// </summary>
        Vector2 GetMousePosition();

        /// <summary>
        /// 获取鼠标滚轮滚动值。
        /// </summary>
        Vector2 GetScrollDelta();

        #endregion

        #region 通用 [COMMON]

        /// <summary>
        /// 清除所有输入状态。
        /// </summary>
        void ResetAllInputStates();

        #endregion

        #region 重绑定能力 [REBINDING CAPABILITY]

        /// <summary>当前后端是否支持运行期重绑定。</summary>
        bool SupportsRebinding => this is IInputRebindable;

        /// <summary>获取当前后端的重绑定能力面；不支持时抛 <see cref="GameException"/>。</summary>
        IInputRebindable Rebinding => this is IInputRebindable rebindable
            ? rebindable
            : throw new GameException($"输入后端 {GetType().Name} 不支持运行期重绑定（IInputRebindable）。");

        /// <summary>交互式重绑的直通入口。</summary>
        UniTask<InputRebindResult> RebindAsync(string actionName, string actionGroup = "",
            InputRebindOptions options = default, CancellationToken cancelToken = default) =>
            Rebinding.RebindAsync(actionName, actionGroup, options, cancelToken);

        #endregion
    }
}
