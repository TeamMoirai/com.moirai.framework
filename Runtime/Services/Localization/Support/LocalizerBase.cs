using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Asset;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.Localization
{
	public abstract class LocalizerBase : MonoBehaviour
	{
		protected ILocalizationInjector _injector;

		// 服务就绪前注册的本地化器挂起队列（原门面静态债务迁入本基类域——注册暂存本属 localizer 域）：
		// 场景物体的 Awake 可能早于世界初始化，先挂起，Handler OnInit 回灌；回灌即弃，稳态（服务就绪后）不留存、零开销
		private static readonly List<LocalizerBase> s_PendingLocalizers = new List<LocalizerBase>(4);

		/// <summary>
		/// 服务未就绪时挂起注册（去重）；Handler 就绪后由门面经 <see cref="DrainPendingLocalizers"/> 回灌。
		/// </summary>
		internal static void RegisterPendingLocalizer(LocalizerBase localizer)
		{
			if (!s_PendingLocalizers.Contains(localizer)) s_PendingLocalizers.Add(localizer);
		}

		/// <summary>
		/// 取消尚未回灌的挂起注册；命中返回 <c>true</c>。
		/// </summary>
		internal static bool UnregisterPendingLocalizer(LocalizerBase localizer)
			=> s_PendingLocalizers.Remove(localizer);

		/// <summary>
		/// 回灌挂起队列到处理器（处理器未就绪时保留队列不丢注册）。
		/// </summary>
		internal static void DrainPendingLocalizers(ILocalizationService handler)
		{
			if (handler == null || s_PendingLocalizers.Count == 0) return;

			LocalizerBase[] pending = s_PendingLocalizers.ToArray();
			s_PendingLocalizers.Clear();
			for (var i = 0; i < pending.Length; i++)
			{
				if (pending[i] != null) handler.AddLocalizer(pending[i]);
			}
		}

		/// <summary>
		/// 清空挂起队列（Handler 收尾编排：悬挂注册随会话终止）。
		/// </summary>
		internal static void ClearPendingLocalizers() => s_PendingLocalizers.Clear();

		protected virtual void Awake()
		{
			LocalizationService.AddLocalizer(this);
			// 编辑态预览可能已补建过注入器；进 Play 走运行期路径，旧实例先释放再重建
			(_injector as IDisposable)?.Dispose();
			_injector = null;
			Prepare();
		}

		protected virtual void Start()
		{
			Localize();
		}

		protected virtual void OnDestroy()
		{
			LocalizationService.RemoveLocalizer(this);
			// 释放注入器持有的资源租约（如图片/音频注入器）
			(_injector as IDisposable)?.Dispose();
		}

		/// <summary>
		/// 准备对目标组件的引用。
		/// </summary>
		protected abstract void Prepare();

		/// <summary>
		/// 本地化目标组件：由派生类实现语言切换时的文本/资源注入。
		/// </summary>
		/// <remarks>公开为 <c>protected</c> 扩展点，附属包可直接派生 <see cref="LocalizerBase"/> 而无需友元程序集。</remarks>
		protected abstract void Localize();

		/// <summary>引擎重注入入口：由 <c>LocalizationEngine</c> 统一调度，不对外暴露。</summary>
		internal void InvokeLocalize() => Localize();

		/// <summary>本地化数据是否就绪。</summary>
		/// <remarks>未就绪时注入应静默推迟：首次加载成功触发的语言切换会重注入全部已注册本地化器。
		/// 「未就绪」与「词条真缺失」必须分开——前者不该按缺译刷错误日志。</remarks>
		protected static bool IsLocalizationDataReady => GameApp.TryGet<ILocalizationService>(out ILocalizationService service) && service.IsDataLoaded;

		/// <summary>
		/// 按语言索引软引用的异步取值：GUID → location → <see cref="GameApp.Asset.TryLoadAssetAsync{T}"/>（保活窗口口径）。
		/// </summary>
		/// <remarks>空引用/空 GUID 返 <c>null</c>，空元素语义由调用方定义；服务未就绪回退资产库直读。</remarks>
		protected static async UniTask<T> LoadIndexedAsync<T>(AssetReference<T> reference, CancellationToken cancellationToken = default)
			where T : UObject
		{
			if (reference == null || string.IsNullOrEmpty(reference.GUID)) return null;

#if UNITY_EDITOR
			if (AssetService.IsEditorDirectReadAvailable)
			{
				if (AssetService.TryLoadAssetByGuid<T>(reference.GUID, out T editorAsset, reference.PackageName))
				{
					return editorAsset;
				}

				LogUtility.Warning("Localized asset load failed: GUID not resolved in editor preview: {0}", reference.GUID);
				return null;
			}
#endif

			if (!reference.TryGetLocation(out string location))
			{
				LogUtility.Warning("Localized asset load failed: GUID not resolved: {0}", reference.GUID);
				return null;
			}

			if (!GameApp.TryGet<IAssetService>(out IAssetService assetService)) return null;
			return await assetService.TryLoadAssetAsync<T>(location, cancellationToken, reference.PackageName);
		}

#if UNITY_EDITOR
		/// <summary>
		/// 手动触发一次 <see cref="Prepare"/> 的接缝：EditMode 不跑 <c>Awake</c>，测试与编辑器面只能显式补这一步。
		/// </summary>
		internal void Internal_Prepare() => Prepare();

		/// <summary>
		/// 当前注入器的只读视图：非播放态 <c>Localize</c> 不注入，<see cref="Prepare"/> 的产物只能从这里读。
		/// </summary>
		internal ILocalizationInjector Injector => _injector;

		/// <summary>
		/// Inspector 预览用的可读文本（当前 ID 解析出的译文 / 资源名）。
		/// </summary>
		/// <remarks>只在编辑器里跑，取不到数据时返回 <c>null</c> 由绘制侧退化为显示 ID。
		/// 刻意<strong>不</strong>把预览写回目标组件：那会把场景标脏并留下"忘了还原"的错文案。</remarks>
		internal virtual string GetPreviewDescriptor() => null;

		/// <summary>
		/// 编辑态为预览补一次 <see cref="Prepare"/>：只建注入器，不碰目标组件。
		/// </summary>
		/// <remarks>非播放态没有 <c>Awake</c>，注入器因此是空的；而预览要的「这个地址能不能用」
		/// 恰恰是注入器的判据，自己再写一份类型对照表迟早与注入器漂移。 <br />
		/// 找不到目标组件时不记成功，允许组件后补上之后重试（几次 <c>TryGetComponent</c>，远比类型表分叉便宜）。</remarks>
		protected void EnsurePreparedForPreview()
		{
			if (_injector != null) return;
			Prepare();
		}

		/// <summary>
		/// 预览用的语言标签（未解析出语言时为空串）。
		/// </summary>
		protected static string LanguageTag(Language language) => language != null ? $"[{language.Code}] " : "";

		/// <summary>
		/// 预览用的语言：播放态是服务当前语言，编辑态是 Inspector 选的编辑器语言。
		/// </summary>
		protected static Language PreviewLanguage() => Application.isPlaying
			? (GameApp.TryGet<ILocalizationService>(out ILocalizationService service) ? service.CurrentLanguage : Language.Unspecified)
			: LocalizationService.EditorPreviewLanguage;

		/// <summary>
		/// 预览用的语言列下标（两侧都不可用时为 -1）。
		/// </summary>
		protected static int PreviewLanguageIndex() => Application.isPlaying
			? (GameApp.TryGet<ILocalizationService>(out ILocalizationService service) ? service.CurrentLanguageIndex : -1)
			: LocalizationService.EditorPreviewLanguageIndex;

		/// <summary>
		/// 预览取不到译文时的说明（分得开「表内无此 ID」与「该语言留空」）。
		/// </summary>
		internal static string DescribeUnresolvedPreview(string id, EPreviewResolveStatus status) => status switch
		{
			EPreviewResolveStatus.BlankCell => $"<{id}> 该语言留空",
			EPreviewResolveStatus.Unavailable => $"<{id}> 预览数据未就绪",
			_ => $"<{id}> 表内无此 ID",
		};

		/// <summary>
		/// 资源 ID 注入型本地化器的预览：ID → 表内译文（即资源 location）→ 该 location 指向的资产。
		/// </summary>
		/// <remarks>
		/// 编辑态直读资产库是为了让「location 写错 / 资产没入库 / 类型不对」在 Inspector 里就看见——
		/// 这三条在运行期只表现为「图没出来」，得逐个点开日志才归因。 <br />
		/// 播放态不读资产库：那时注入器已按后端取过一份，再从库里另取一份等于替预览编一条运行期不走的路径。
		/// </remarks>
		/// <param name="id">词条 ID（其译文即资源定位地址 location）。</param>
		/// <param name="policy">注入器给出的类型判据；为 <c>null</c> 时不查资产，只报 location。</param>
		internal static string DescribeAssetIdPreview(string id, IInjectorAssetPreview policy = null)
		{
			if (string.IsNullOrEmpty(id)) return null;

			var status = LocalizationService.ResolvePreviewText(id, out var location, out var language);
			if (status != EPreviewResolveStatus.Resolved)
				return LanguageTag(language) + DescribeUnresolvedPreview(id, status);

			var tag = $"{LanguageTag(language)}{id} → {location}";
			if (policy == null) return tag + "（资源模式：注入器按该 location 取资源）";
			if (Application.isPlaying) return tag + "（运行期按租约加载）";

			AssetService.TryLoadAsset(location, out UObject asset);
			if (asset == null) return tag + " ✗ location 指向的资产取不到";

			var described = $"{tag} → {asset.GetType().Name} '{asset.name}'";
			if (policy.Accepts(asset)) return described;
			if (policy.Converts(asset)) return described + "（走自动转换路径，运行期会告警一次）";
			return described + $"（类型不符，注入器会拒绝：期望 {policy.ExpectedTypeName}）";
		}

		/// <summary>
		/// 资源模式预览的完整一趟：编辑态补建注入器，再按它给的类型判据把地址报到资产一层。
		/// </summary>
		/// <remarks>判据从注入器取而不是本地器自己判类型：<see cref="Prepare"/> 依据目标组件挑注入器，
		/// 同一份本地化器换组件就换类型，本地器侧写不出不漂移的第二份对照表。</remarks>
		protected string DescribeAssetPreview(string id)
		{
			EnsurePreparedForPreview();
			return DescribeAssetIdPreview(id, _injector as IInjectorAssetPreview);
		}

		/// <summary>
		/// 按语言索引注入的预览行头：点名这一行用的是哪门语言、落到哪个下标。
		/// </summary>
		protected static string IndexedPreviewHeader(int index) => $"[{PreviewLanguage().Code}] 索引 {index} → ";

		/// <summary>
		/// 按语言索引注入的数组在该下标上的元素概况——"新增语言后数组没补齐"这类错位只能在编辑器里先看见。
		/// </summary>
		/// <remarks>按编辑态 GUID 解析资产名，GUID 悬空单独点名。</remarks>
		internal static string DescribeIndexedElement<T>(AssetReference<T>[] references, int index) where T : UObject
		{
			if (references == null || (uint)index >= (uint)references.Length) return "缺项";
			var reference = references[index];
			if (reference == null || string.IsNullOrEmpty(reference.GUID)) return "空引用";

#if UNITY_EDITOR
			var editorAsset = reference.EditorAsset;
			if (editorAsset == null) return "GUID 悬空";
			return editorAsset.name;
#else
			return reference.GUID;
#endif
		}

		/// <summary>
		/// 按语言索引注入的 <see cref="SpriteReference"/> 数组在该下标上的元素概况。
		/// </summary>
		/// <remarks>Common 报精灵名（含子图名），Config 报配置表 ID。</remarks>
		internal static string DescribeIndexedElement(SpriteReference[] references, int index)
		{
			if (references == null || (uint)index >= (uint)references.Length) return "缺项";
			var reference = references[index];
			if (reference == null) return "空引用";

#if UNITY_EDITOR
			if (reference.PackageType == SpriteReference.ESpritePackageType.Config)
			{
				return string.IsNullOrEmpty(reference.ConfigId) ? "空引用" : $"Config {reference.ConfigId}";
			}

			string guid = reference.SpriteRef?.GUID;
			if (string.IsNullOrEmpty(guid)) return "空引用";

			if (!AssetService.TryGetAssetPathFromGuid(guid, out _)) return "GUID 悬空";

			if (!string.IsNullOrEmpty(reference.SpriteName)) return $"{reference.SpriteName} (子图)";

			return AssetService.TryLoadAssetByGuid<Sprite>(guid, out Sprite sprite, reference.SpriteRef.PackageName)
				? sprite.name
				: "GUID 悬空";
#else
			return guid;
#endif
		}
#endif
	}
}
