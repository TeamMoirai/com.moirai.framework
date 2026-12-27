using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.ConfigTable;
using UnityEngine;

namespace Service.ConfigTable
{
    /// <summary>
    /// 带全部能力的配置表后端替身：验证消费方（外观、UI、本地化）按能力接口协商转发。
    /// </summary>
    /// <remarks>
    /// 继承 <see cref="ServiceBase"/> 才能经门面测试接缝进容器；不标 <c>[Serializable]</c>， <br />
    /// 且测试程序集被 Provider 目录排除，不会进设置资产的下拉框。
    /// </remarks>
    internal sealed class ConfigTableCapabilityStub : ServiceBase, IConfigTableService,
        IConfigTableLocalizationCapability, IConfigTableUIWindowCapability, IConfigTableSpriteCapability
    {
        /// <summary>语言自报序列（顺序即列序）。</summary>
        internal List<string> Codes = new List<string>();

        /// <summary>语言码 → 词条列（key → 译文）。</summary>
        internal Dictionary<string, Dictionary<string, string>> Columns = new Dictionary<string, Dictionary<string, string>>();

        /// <summary>窗口 ID → 资产地址。</summary>
        internal Dictionary<string, string> Windows = new Dictionary<string, string>();

        /// <summary>图标能力返回的精灵。</summary>
        internal Sprite Sprite;

        /// <summary>语言自报被读取的次数。</summary>
        internal int CodeReadCount;

        /// <summary>图标被加载的次数。</summary>
        internal int SpriteLoadCount;

        /// <summary>窗口地址被解析的次数。</summary>
        internal int WindowResolveCount;

        /// <inheritdoc />
        public IReadOnlyList<string> GetLocalizationLanguageCodes()
        {
            CodeReadCount++;
            return Codes;
        }

        /// <inheritdoc />
        public Dictionary<string, string> GetLocalizedStringsByLanguage(string languageCode)
        {
            return Columns.TryGetValue(languageCode, out var column) ? column : null;
        }

        /// <inheritdoc />
        public bool TryGetUIWindowLocation(string id, out string location)
        {
            WindowResolveCount++;
            return Windows.TryGetValue(id, out location);
        }

        /// <inheritdoc />
        public UniTask<Sprite> LoadSpriteByID(string id, CancellationToken cancellationToken)
        {
            SpriteLoadCount++;
            return UniTask.FromResult(Sprite);
        }

        /// <summary>
        /// 造一份英/中两列、一个窗口的替身。
        /// </summary>
        internal static ConfigTableCapabilityStub CreateBilingual()
        {
            return new ConfigTableCapabilityStub
            {
                Codes = new List<string> { "en", "zh-Hans" },
                Columns = new Dictionary<string, Dictionary<string, string>>
                {
                    ["en"] = new Dictionary<string, string> { ["ui.title"] = "Title" },
                    ["zh-Hans"] = new Dictionary<string, string> { ["ui.title"] = "标题" },
                },
                Windows = new Dictionary<string, string> { ["MainWindow"] = "Assets/UI/MainWindow.prefab" },
            };
        }
    }
}
