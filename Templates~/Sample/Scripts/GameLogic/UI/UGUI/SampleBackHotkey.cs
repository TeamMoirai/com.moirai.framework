using Moirai.Atropos;
using Moirai.Atropos.UI;
using Moirai.Atropos;
using Moirai.Atropos.UI.Core;
using UnityEngine;

namespace Moirai.GameLogic.UI
{
    /// <summary>
    /// 示例入口的返回热键：Esc 关闭当前示例窗口，入口界面保持常驻。
    /// </summary>
    public sealed class SampleBackHotkey : MonoBehaviour
    {
        /// <summary>
        /// 顶层不是入口界面时，把系统返回投递给 UI 服务。
        /// </summary>
        private void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape))
            {
                return;
            }

            var top = UIService.GetTopWindow();
            if (top != null && top.WindowId != "start")
            {
                UIService.HandleSystemBack();
            }
        }
    }
}
