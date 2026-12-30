using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Moirai.Atropos.ConfigTable
{
    /// <summary>
    /// <see cref="IConfigTableService"/> 的图标加载便捷扩展。
    /// </summary>
    public static class ConfigTableServiceExtensions
    {
        /// <summary>
        /// 按配置 ID 加载图标（经 <see cref="IConfigTableSpriteCapability"/> 能力协商；编辑器非播放态走预览直读）。
        /// </summary>
        public static UniTask<Sprite> LoadSpriteByID(this IConfigTableService configTable, string id, CancellationToken cancellationToken = default)
            => ConfigTableService.LoadSpriteByID(id, cancellationToken);

        /// <summary>按配置 ID 取 UI 窗口地址（经 <see cref="IConfigTableUIWindowCapability"/> 能力协商）。</summary>
        public static string GetUIWindowLocation(this IConfigTableService configTable, string id)
            => ConfigTableService.GetUIWindowLocation(id);

#if UNITY_EDITOR
        /// <summary>编辑器用：取指定语言的词条表。</summary>
        public static Dictionary<string, string> GetLocalizedStringsByLanguageForEditor(this IConfigTableService configTable, string languageCode)
            => ConfigTableService.GetLocalizedStringsByLanguageForEditor(languageCode);
#endif
    }
}
