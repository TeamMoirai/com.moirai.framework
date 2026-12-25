using UnityEngine;
using UnityEngine.EventSystems;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 拾取 2D UI 按钮指针事件、把状态标志送往移动端输入处理器的虚拟按键组件。
    /// </summary>
    /// <remarks>边沿在指针事件里按帧闩锁（与查询次数无关），同帧点按不丢边，与 Input System 的 <c>WasPressedThisFrame</c> 语义一致。</remarks>
    [AddComponentMenu("Tools/Input/UI/Input Button")]
    public class InputButton : MonoBehaviour, IPointerUpHandler, IPointerDownHandler, IUIBoolAction
    {
        [SerializeField] internal string m_ActionName = "";

        private bool _boolValue;
        private int _pressedFrame = int.MinValue;
        private int _releasedFrame = int.MinValue;

        #region 布尔动作接口 [IBoolAction]

        public string ActionName => m_ActionName;

        public bool BoolValue
        {
            get => _boolValue;
            set => _boolValue = value;
        }

        #endregion

        // 注册表同步记录最近一次注册使用的名字，使组件改名后注销仍能精确移除旧键
        internal string RegisteredActionName { get; set; }

        /// <summary>本帧是否被按下（指针事件闩锁，同帧多次查询幂等）。</summary>
        public bool WasPressedThisFrame => WasPressedAt(Time.frameCount);

        /// <summary>本帧是否被抬起（指针事件闩锁，同帧多次查询幂等）。</summary>
        public bool WasReleasedThisFrame => WasReleasedAt(Time.frameCount);

        /// <summary>
        /// 指针按下回调：闩锁当前帧按下边沿。
        /// </summary>
        /// <param name="eventData">UGUI 指针事件数据。</param>
        public void OnPointerDown(PointerEventData eventData) => Press(Time.frameCount);

        /// <summary>
        /// 指针抬起回调：闩锁当前帧抬起边沿。
        /// </summary>
        /// <param name="eventData">UGUI 指针事件数据。</param>
        public void OnPointerUp(PointerEventData eventData) => Release(Time.frameCount);

        private void OnEnable() => UIMobileInputRegistry.Register(this);

        private void OnDisable()
        {
            UIMobileInputRegistry.Unregister(this);
            ResetState();
        }

        /// <summary>
        /// 按下列锁按下边沿（测试可注入帧号）。
        /// </summary>
        /// <param name="frame">按下发生帧号。</param>
        internal void Press(int frame)
        {
            _boolValue = true;
            _pressedFrame = frame;
        }

        /// <summary>
        /// 按下列锁抬起边沿（测试可注入帧号）。
        /// </summary>
        /// <param name="frame">抬起发生帧号。</param>
        internal void Release(int frame)
        {
            _boolValue = false;
            _releasedFrame = frame;
        }

        /// <summary>
        /// 清空按住状态与本帧边沿（输入压制/禁用/重置时调用，避免残留边沿泄漏）。
        /// </summary>
        internal void ResetState()
        {
            _boolValue = false;
            _pressedFrame = int.MinValue;
            _releasedFrame = int.MinValue;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool WasPressedAt(int frame) => _pressedFrame == frame;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool WasReleasedAt(int frame) => _releasedFrame == frame;
    }
}
