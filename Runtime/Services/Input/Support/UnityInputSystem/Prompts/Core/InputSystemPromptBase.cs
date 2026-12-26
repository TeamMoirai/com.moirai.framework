#if ENABLE_INPUT_SYSTEM
using UnityEngine;
using UnityEngine.InputSystem;

namespace Moirai.Atropos.Input.Prompts
{
    /// <summary>
    /// InputSystem 提示组件抽象基类：负责设备切换与绑定变化的事件订阅及提示刷新时机。
    /// </summary>
    public abstract class InputSystemPromptBase : MonoBehaviour
    {
        /// <summary>是否有效，用于检验必须的组件。</summary>
        protected abstract bool IsValid { get; }

        private void OnEnable()
        {
            // 先摘保证重复 OnEnable 不叠加订阅；退订判断不依赖 IsValid，避免内部引用失效后无法退订
            Unsubscribe();
            if (!IsValid) return;

            RefreshPrompt();
            InputDevicePromptSystem.OnActiveDeviceChanged += DeviceChanged;
            InputDevicePromptSystem.OnBindingsChanged += BindingsChanged;
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        /// <summary>
        /// 刷新提示。
        /// </summary>
        protected abstract void RefreshPrompt();

        private void Unsubscribe()
        {
            InputDevicePromptSystem.OnActiveDeviceChanged -= DeviceChanged;
            InputDevicePromptSystem.OnBindingsChanged -= BindingsChanged;
        }

        private void DeviceChanged(InputDevice device)
        {
            if (!IsValid) return;
            RefreshPrompt();
        }

        private void BindingsChanged()
        {
            if (!IsValid) return;
            RefreshPrompt();
        }
    }
}
#endif
