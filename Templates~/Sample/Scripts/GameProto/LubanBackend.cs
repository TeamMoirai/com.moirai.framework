using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using Moirai.Atropos.ConfigTable;
using Moirai.GameProto.Config.L10n;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using UnityEngine.U2D;

namespace Moirai.GameProto.Config
{
    /// <summary>
    /// 游戏配置表后端：桥接 Luban 生成代码与框架资源系统，实现配置表服务与多语言、窗口地址、图标三个能力。
    /// </summary>
    /// <remarks>
    /// 由 <see cref="ConfigTableServiceSettings"/> 以 <c>[SerializeReference]</c> 持有；编辑器脚本重载时经 <c>[DidReloadScripts]</c> 自动注入。 <br />
    /// <see cref="Tables"/> 懒加载：首次访问才经 <see cref="GameApp.Asset"/> 读取表数据，读不到抛带完整路径的 <see cref="GameException"/>。
    /// </remarks>
    [Serializable]
    [MovedFrom(true, "Moirai.GameProto.Config", "Moirai.GameProto", "LubanHandler")]
    public sealed class LubanBackend : ServiceBase, IConfigTableService,
        IConfigTableLocalizationCapability, IConfigTableUIWindowCapability, IConfigTableSpriteCapability
    {
        private const string CONFIG_PATH = "Assets/AssetRaw/Default/Config/Table/";

        private static Tables s_Tables;

        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        /// <summary>
        /// 所有配置表。
        /// </summary>
        public static Tables Tables
        {
            get
            {
                s_Tables ??= global::Moirai.GameProto.Config.Tables.FromByteSource(LoadConfigBytes);
                return s_Tables;
            }
        }

        /// <inheritdoc />
        protected override void OnInit()
        {
        }

        /// <inheritdoc />
        protected override void OnShutdown()
        {
            s_Tables = null;
        }

        #region 初始化 [INITIALIZE]

#if UNITY_EDITOR
        [UnityEditor.Callbacks.DidReloadScripts]
        private static void OnDidReloadScripts()
        {
            ConfigTableServiceSettings.InjectConfigTableBackend<LubanBackend>();
        }
#endif

        /// <summary>
        /// 按数据文件名读取配置字节。
        /// </summary>
        /// <remarks>
        /// 路线（bin / json）与扩展名封在生成的装载入口 <c>FromByteSource</c> 里：它补好扩展名才调到这里， <br />
        /// 所以本方法收到的文件名<c>带扩展名</c>（多语言为 <c>语言码/表名.扩展名</c>），直接拼在 CONFIG_PATH 后面。 <br />
        /// 读不到就带着完整路径抛出：懒加载的表会撤掉未完成装载的缓存，下次访问照常重来。
        /// </remarks>
        /// <param name="file">相对 CONFIG_PATH 的数据文件名，<c>带扩展名</c>（多语言为 <c>语言码/表名.扩展名</c>）。</param>
        private static byte[] LoadConfigBytes(string file)
        {
            string location = CONFIG_PATH + file;
            if (!GameApp.Asset.TryLoadAsset<TextAsset>(location, out TextAsset asset) || asset == null)
            {
                throw new GameException(StringUtility.Format(
                    "Config asset is missing or not loadable yet: '{0}'. Generate config first, or make sure the resource service is ready.",
                    location));
            }

            return asset.bytes;
        }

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

            return await GameApp.Asset.TryLoadAssetByNameAsync<Sprite>(
                atlasConfig.Location, spriteConfig.SpriteName, cancellationToken, atlasConfig.PackageName);
        }

        #endregion
    }
}
