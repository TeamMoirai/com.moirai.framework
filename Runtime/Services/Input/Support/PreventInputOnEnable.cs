using System;
using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 组件启用期间阻止用户输入的守卫组件。
    /// </summary>
    /// <remarks>
    /// 经输入计数锁持有压制：只撤掉本组件这一层，未勾选的选项不触碰全局状态；多个本组件可叠加，全部禁用后才解锁。 <br />
    /// 计数锁不保存/恢复布尔读数，模态打开或输入被禁用期间启用，也不会在禁用时把派生值写回造成锁死。 <br />
    /// 首场景组件的 OnEnable 早于组合根装配（AfterSceneLoad）时处理器尚未就绪，于 Start 补取一层锁。
    /// </remarks>
    public sealed class PreventInputOnEnable : MonoBehaviour
    {
        [Tooltip("禁止角色控制器移动")]
        [SerializeField] internal bool m_LockPlayerController = false;

        [Tooltip("禁止交互UI")]
        [SerializeField] internal bool m_PreventInteractionUI = false;

        private IDisposable _playerLockScope;
        private IDisposable _uiLockScope;

        private void OnEnable()
        {
            AcquireLocks();
        }

        private void Start()
        {
            // 首场景组件 OnEnable 早于组合根 AfterSceneLoad 装配时门面未就绪，首帧补取一次
            AcquireLocks();
        }

        private void OnDisable()
        {
            Release(ref _playerLockScope);
            Release(ref _uiLockScope);
        }

        private void AcquireLocks()
        {
            // 重复 OnEnable（未经配对 OnDisable）不重复持有；处理器未就绪时留空，由 Start 补取
            if (m_LockPlayerController && _playerLockScope == null && GameApp.IsAvailable<IInputService>())
            {
                _playerLockScope = GameApp.Input.AcquirePlayerLock();
            }

            if (m_PreventInteractionUI && _uiLockScope == null && GameApp.IsAvailable<IInputService>())
            {
                _uiLockScope = GameApp.Input.AcquireUILock();
            }
        }

        private static void Release(ref IDisposable scope)
        {
            scope?.Dispose();
            scope = null;
        }
    }
}
