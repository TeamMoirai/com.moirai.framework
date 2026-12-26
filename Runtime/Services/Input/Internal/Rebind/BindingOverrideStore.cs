#if ENABLE_INPUT_SYSTEM
using System;
using UnityEngine.InputSystem;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 绑定覆写的持久化：整个动作资产的覆写以原生 JSON 存入单个设置键，读档时按绑定 id 还原。
    /// </summary>
    /// <remarks>
    /// 原生格式按绑定 id 寻址：资产里插入 / 调整绑定不会错位，复合部件的多个覆写与冲突处置（含显式解绑，即空串覆写）一并入档。 <br />
    /// 读档按绑定逐条覆盖：同一绑定上内存里的覆写让位给存档值，存档未涉及的其他覆写保持不动。 <br />
    /// 损坏的存档值告警并清键，不让一次坏档卡死输入初始化。仅主线程。
    /// </remarks>
    internal static class BindingOverrideStore
    {
        private const string OVERRIDES_KEY = GameConstant.Setting.INPUT_REBIND_OVERRIDES;

        /// <summary>
        /// 把资产当前全部覆写落盘；已无覆写时移除设置键。
        /// </summary>
        /// <param name="asset">动作资产。</param>
        internal static void Save(InputActionAsset asset)
        {
            if (asset == null) return;

            string json = asset.SaveBindingOverridesAsJson();
            if (string.IsNullOrEmpty(json)) GameSettings.RemoveSetting(OVERRIDES_KEY);
            else GameSettings.SetString(OVERRIDES_KEY, json);
        }

        /// <summary>
        /// 把设置键中的覆写按绑定 id 还原到资产。
        /// </summary>
        /// <param name="asset">动作资产。</param>
        /// <returns>有有效存档并被应用为 true；无存档或存档损坏为 false。</returns>
        internal static bool Load(InputActionAsset asset)
        {
            if (asset == null) return false;

            string json = GameSettings.GetString(OVERRIDES_KEY, null);
            if (string.IsNullOrEmpty(json)) return false;

            try
            {
                asset.LoadBindingOverridesFromJson(json, removeExisting: false);
                return true;
            }
            catch (Exception exception)
            {
                LogUtility.Warning(StringUtility.Format(
                    "[Input] Binding overrides ignored: the stored value is corrupted and has been cleared. ({0}: {1})",
                    exception.GetType().Name, exception.Message));
                GameSettings.RemoveSetting(OVERRIDES_KEY);
                return false;
            }
        }
    }
}
#endif
