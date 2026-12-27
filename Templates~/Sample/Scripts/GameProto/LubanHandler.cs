using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.ConfigTable;
using Moirai.GameProto.Config.L10n;
using UnityEngine;
using UnityEngine.U2D;
using Moirai.Atropos.Asset;

namespace Moirai.GameProto.Config
{
    /// <summary>
    /// 游戏配置表助手。
    /// </summary>
    [Serializable]
    public sealed partial class LubanHandler : ServiceBase, IConfigTableService,
        IConfigTableLocalizationCapability, IConfigTableUIWindowCapability, IConfigTableSpriteCapability
    {
        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        /// <inheritdoc />
        protected override void OnInit()
        {
        }

        /// <inheritdoc />
        protected override void OnShutdown()
        {
            // 槽位失效只在真实容器拆除时发生（State 门）
            if (State >= EServiceState.ShuttingDown)
            {
                ConfigTableService.InvalidateHandler(this);
            }

            s_Tables = null;
        }
        #region 初始化 [INITIALIZE]

#if UNITY_EDITOR
        [UnityEditor.Callbacks.DidReloadScripts]
        private static void OnDidReloadScripts()
        {
            ConfigTableServiceSettings.InjectConfigTableHandler<LubanHandler>();
        }
#endif

        #endregion

        #region 多语言 [LOCALIZATION]

        /// <summary>
        /// 自报本表提供的语言：顺序即框架内的语言列序。
        /// </summary>
        /// <remarks>
        /// 语言取自转表期生成的 <see cref="L10nLanguages.Codes"/>，不从 bean 字段名反推：多语言改走字段变体后 bean 只剩一个 Text 字段，字段名与语言无关。
        /// </remarks>
        public IReadOnlyList<string> GetLocalizationLanguageCodes() => L10nLanguages.Codes;

        /// <summary>
        /// 取一种语言的词条列：读该语言子目录下的那份数据。
        /// </summary>
        /// <param name="languageCode"><see cref="GetLocalizationLanguageCodes"/> 自报过的语言码。未登记的返回 <c>null</c>，框架按「数据未就绪」保持重试。</param>
        public Dictionary<string, string> GetLocalizedStringsByLanguage(string languageCode)
        {
            if (string.IsNullOrEmpty(languageCode)) return null;
            if (Array.IndexOf(L10nLanguages.Codes, languageCode) < 0) return null;

            return ReadLanguageColumn(languageCode);
        }

        /// <summary>
        /// 按语言子目录装载一份多语言表，压平成 key → 译文。
        /// </summary>
        private static Dictionary<string, string> ReadLanguageColumn(string languageCode)
        {
            // 多语言表不在 Tables 里：按语言各建一份 L10nTables，懒加载保证只装用到的那一张，不占启动期的整表展开
            var tables = L10nTables.FromByteSource(file => LoadConfigBytes(languageCode + "/" + file));
            var list = tables.TbLocalizedStrings.DataList;

            var column = new Dictionary<string, string>(list.Count);
            foreach (var data in list)
            {
                column[data.Key] = data.FormattedStrings.Text;
            }

            LogUtility.Info("<color=yellow>[Localization] Loaded {0} entries for column [{1}]</color>", column.Count, languageCode);

            return column;
        }

        #endregion

        #region 界面 [UI]

        /// <inheritdoc />
        public bool TryGetUIWindowLocation(string id, out string location)
        {
            location = null;
            if (string.IsNullOrEmpty(id)) return false;

            if (!Tables.TbUIWindow.DataMap.TryGetValue(id, out var uiWindowConfig))
            {
                LogUtility.Warning("UI ID[{0}] is invalid.", id);
                return false;
            }

            // todo 获取当前主题的配置？
            // UI 当前主题配置在 UIConfigManager
            location = uiWindowConfig.DefaultRes;
            return true;
        }

        /// <summary>
        /// 根据图集名（配置表 id 必须为图集名）获取实际 SpriteAtlas
        /// </summary>
        /// <param name="id">UISprite - SpriteAtlas 配置表的 id</param>
        /// <param name="cancellationToken"></param>
#pragma warning disable CS1998 // 异步方法缺少 "await" 运算符，将以同步方式运行
        public async UniTask<Sprite> LoadSpriteByID(string id, CancellationToken cancellationToken)
#pragma warning restore CS1998 // 异步方法缺少 "await" 运算符，将以同步方式运行
        {
            if (string.IsNullOrEmpty(id)) return null;

            if (!Tables.TbSprite.DataMap.TryGetValue(id, out var spriteConfig))
            {
                LogUtility.Warning("Sprite ID[{0}] is invalid.", id);
                return null;
            }

            if (!Tables.TbSpriteAtlas.DataMap.TryGetValue(spriteConfig.SpriteAtlasId, out var atlasConfig))
            {
                LogUtility.Warning("SpriteAtlasId ID[{0}] is invalid.", id);
                return null;
            }

            // LogUtility.Info("LoadSpriteByID {0} from {1}", id, atlasConfig.Location);

            using var lease =
#if UNITY_WEBGL
                await AssetService.LoadLeaseAsync<SpriteAtlas>(atlasConfig.Location, packageName: atlasConfig.PackageName);
#else
                AssetService.LoadLease<SpriteAtlas>(atlasConfig.Location, packageName:atlasConfig.PackageName);
#endif
            return lease.Asset?.GetSprite(spriteConfig.SpriteName);
        }

        #endregion
    }
}
