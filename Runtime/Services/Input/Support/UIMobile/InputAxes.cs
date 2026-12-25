using UnityEngine;
using UnityEngine.EventSystems;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 这个类读取 2D 用户界面（UI）操纵杆的动作，然后将这些值发送到移动端输入组件。
    /// </summary>
    [AddComponentMenu("Tools/Input/UI/Input Axes")]
    public class InputAxes : MonoBehaviour, IDragHandler, IEndDragHandler, IUIVector2Action
    {
        [Header("目标 [Targets]")]
        [SerializeField] internal string m_ActionName = "";

        [Header("属性处理 [Handles properties]")]
        [SerializeField] private bool m_InvertHorizontal = false;
        [SerializeField] private bool m_InvertVertical = false;

        private enum EDeadZoneMode
        {
            /// <summary>使用圆形区域来确定死区（矢量大小落在死区内时两轴均归零）。</summary>
            Radial,

            /// <summary>使用按轴区域来确定死区（各轴绝对值独立与死区比较）。</summary>
            PerAxis,
        }

        [Tooltip("死区是如何影响输出值的呢？为了更好地可视化死区，可以把 “径向（Radial）” 想象成一个圆形，把 “按轴（PerAxis）” 想象成一个十字形。")]
        [SerializeField] private EDeadZoneMode m_DeadZoneMode = EDeadZoneMode.Radial;

        [Tooltip("产生非零输出所需的最小幅度（考虑轴的缩放）。幅度低于此值将被视为零。")]
        [SerializeField, Range(0f, 1f)] private float m_DeadZoneDistance = 0.2f;

        [SerializeField] private int m_BoundsRadius = 50;

        [Header("视觉对象处理 [Handle visuals]")]
        [SerializeField, Range(2f, 50f)] private float m_ReturnLerpSpeed = 10f;

        private Vector2 _vector2Value;
        private Vector2 _virtualPosition;
        private Vector2 _visiblePosition;
        private RectTransform _rectTransform;
        private Vector2 _origin = Vector2.zero;
        private bool _drag;

        // 注册表同步记录最近一次注册使用的名字，使组件改名后注销仍能精确移除旧键
        internal string RegisteredActionName { get; set; }

        public string ActionName => m_ActionName;

        public Vector2 Vector2Value
        {
            get => _vector2Value;
            set => _vector2Value = value;
        }

        private void Awake()
        {
            _virtualPosition = _origin;
            _rectTransform = GetComponent<RectTransform>();
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        private void OnEnable() => UIMobileInputRegistry.Register(this);

        private void OnDisable()
        {
            UIMobileInputRegistry.Unregister(this);
            ResetState();
        }

        /// <summary>
        /// 拖拽回调：按事件位移推进虚拟摇杆位置。
        /// </summary>
        /// <param name="eventData">UGUI 拖拽事件数据。</param>
        public void OnDrag(PointerEventData eventData)
        {
            if (eventData == null) return;
            _drag = true;
            _virtualPosition += eventData.delta / 2f;
        }

        /// <summary>
        /// 拖拽结束回调：结束拖拽并进入回弹阶段。
        /// </summary>
        /// <param name="eventData">UGUI 拖拽事件数据。</param>
        public void OnEndDrag(PointerEventData eventData)
        {
            _drag = false;
        }

        /// <summary>
        /// 推进一帧摇杆运动、边界约束、死区与反转计算（从 Update 抽出便于确定性单测）。
        /// </summary>
        /// <param name="deltaTime">帧间隔秒数。</param>
        internal void Step(float deltaTime)
        {
            if (_rectTransform == null) _rectTransform = GetComponent<RectTransform>();
            if (_rectTransform == null) return;

            if (!_drag)
            {
                _virtualPosition = _visiblePosition;
                _virtualPosition = Vector2.Lerp(_virtualPosition, _origin, m_ReturnLerpSpeed * deltaTime);
            }

            Vector2 delta = _virtualPosition - _origin;
            _visiblePosition = _origin + Vector2.ClampMagnitude(delta, m_BoundsRadius);
            _rectTransform.anchoredPosition = _visiblePosition;

            Vector2 axesValue = m_BoundsRadius != 0
                ? (_visiblePosition - _origin) / m_BoundsRadius
                : Vector2.zero;

            if (m_DeadZoneMode == EDeadZoneMode.Radial)
            {
                float radius = Vector3.Magnitude(axesValue);
                axesValue.x = radius > m_DeadZoneDistance ? axesValue.x : 0f;
                axesValue.y = radius > m_DeadZoneDistance ? axesValue.y : 0f;
            }
            else
            {
                float absX = Mathf.Abs(axesValue.x);
                float absY = Mathf.Abs(axesValue.y);
                axesValue.x = absX > m_DeadZoneDistance ? axesValue.x : 0f;
                axesValue.y = absY > m_DeadZoneDistance ? axesValue.y : 0f;
            }

            if (m_InvertHorizontal) axesValue.x *= -1f;
            if (m_InvertVertical) axesValue.y *= -1f;

            _vector2Value = axesValue;
        }

        /// <summary>
        /// 清空按住/拖拽与位移状态，使后续回弹帧从零位开始而不是恢复重置前偏移。
        /// </summary>
        internal void ResetState()
        {
            _drag = false;
            _vector2Value = Vector2.zero;
            _virtualPosition = _origin;
            _visiblePosition = _origin;
            if (_rectTransform != null) _rectTransform.anchoredPosition = _origin;
        }
    }
}
