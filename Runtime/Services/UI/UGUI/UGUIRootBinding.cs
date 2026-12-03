using UnityEngine;

namespace Moirai.Atropos.UI.UGUI
{
    /// <summary>
    /// UI 根绑定：挂在充当 UI 根的场景物体上，标记 UI 后端宿主位置并提供共享画布。
    /// </summary>
    /// <remarks>
    /// 单例语义：先到先得，后到的整物体销毁；<see cref="SingletonMono{T}.TryGetInstance"/> 只取值，不自动创建。<br />
    /// 时序：基类 <c>Awake</c> 完成登记；UI 后端在首个 tick 取用，取不到则挂起续等。
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class UGUIRootBinding : SingletonMono<UGUIRootBinding>
    {
        /// <summary>UI 根使用的画布（如 UIRoot 下的 UICanvas）；供 UI 宿主认领，继承其统一预设置。</summary>
        [SerializeField] private Canvas m_Canvas;

        /// <summary>UI 根使用的画布；未指定时为 <c>null</c>（消费方按需兜底）。</summary>
        public Canvas Canvas => m_Canvas;

        /// <summary>
        /// 登记为当前 UI 根（供测试与代码装配使用：EditMode 下 AddComponent 不触发 Awake）。
        /// </summary>
        internal void Internal_Bind()
        {
            CheckMultipleInstance();
        }

        /// <summary>
        /// 登记为当前 UI 根并指定共享画布（供测试与代码装配使用）。
        /// </summary>
        /// <param name="canvas">共享画布。</param>
        internal void Internal_Bind(Canvas canvas)
        {
            m_Canvas = canvas;
            CheckMultipleInstance();
        }
    }
}
