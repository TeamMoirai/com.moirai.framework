using Moirai.Atropos;
using UnityEngine;
using Moirai.Atropos.Asset;

namespace Moirai.GameProto.Config
{
	/// <summary>
	/// 配置加载器。桥接 Luban 生成代码与资源系统。
	/// </summary>
	partial class LubanHandler
	{
		private const string CONFIG_PATH = "Assets/AssetRaw/Default/Config/Table/";

		private static Tables s_Tables;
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

		/// <summary>
		/// 按数据文件名（不含扩展名）读取配置字节。
		/// </summary>
		/// <remarks>
		/// 路线（bin / json）与扩展名封在生成的装载入口 <c>FromByteSource</c> 里，这里只负责取字节； <br />
		/// 读不到就带着路径抛出，不留下半初始化状态，下次访问照常重来。
		/// </remarks>
		/// <param name="file">相对 CONFIG_PATH 的数据文件名，不含扩展名（多语言为 <c>语言码/表名</c>）。</param>
		private static byte[] LoadConfigBytes(string file)
		{
			string location = CONFIG_PATH + file;
			if (!AssetService.TryLoadAsset<TextAsset>(location, out TextAsset asset) || asset == null)
			{
				throw new GameException(StringUtility.Format(
					"Config asset is missing or not loadable yet: '{0}'. Generate config first, or make sure the resource service is ready.",
					location));
			}

			return asset.bytes;
		}
	}
}
