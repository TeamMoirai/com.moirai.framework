using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 组件启用时阻止用户输入的守卫组件。
    /// </summary>
    /// <remarks>
    /// OnDisable 仅恢复本组件实际修改过的标志，未勾选的选项不触碰全局状态。 <br />
    /// 全局布尔无引用计数，多个本组件同时启用会互相覆盖，嵌套场景请避免叠加使用。 <br />
    /// 保存值取属性当前读数（含未启用/模态派生的有效锁定语义），恢复原值时按该读数写回。
    /// </remarks>
    public sealed class PreventInputOnEnable : MonoBehaviour
    {
        [Tooltip("禁止角色控制器移动")]
        [SerializeField] internal bool m_LockPlayerController = false;

        [Tooltip("禁止交互UI")]
        [SerializeField] internal bool m_PreventInteractionUI = false;

        private bool _ownedLockPlayerController;
        private bool _ownedPreventInteractionUI;
        private bool _savedLockPlayerController;
        private bool _savedPreventInteractionUI;

        private void OnEnable()
        {
            // 重复 OnEnable（未经配对 OnDisable）不覆盖已保存的原值，避免恢复成自己写入的 true
            if (m_LockPlayerController && !_ownedLockPlayerController)
            {
                _savedLockPlayerController = InputService.LockPlayerController;
                InputService.LockPlayerController = true;
                _ownedLockPlayerController = true;
            }

            if (m_PreventInteractionUI && !_ownedPreventInteractionUI)
            {
                _savedPreventInteractionUI = InputService.PreventInteractionUI;
                InputService.PreventInteractionUI = true;
                _ownedPreventInteractionUI = true;
            }
        }

        private void OnDisable()
        {
            if (_ownedLockPlayerController)
            {
                InputService.LockPlayerController = _savedLockPlayerController;
                _ownedLockPlayerController = false;
            }

            if (_ownedPreventInteractionUI)
            {
                InputService.PreventInteractionUI = _savedPreventInteractionUI;
                _ownedPreventInteractionUI = false;
            }
        }
    }
}
