#if (TEXT_MESH_PRO_INSTALLED || UNITY_UGUI2_INSTALLED)
using TMPro;
#endif
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Asset;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.Localization
{
	public class TextLocalizer : LocalizerBase
	{
		[SerializeField] private string m_TextId;
#if (TEXT_MESH_PRO_INSTALLED || UNITY_UGUI2_INSTALLED)
		[Tooltip("按语言索引的 TMP 字体资产软引用：下标 = 当前语言列下标（下标越界或空元素保持原字体）")]
		[SerializeField, LanguageIndexed] private AssetReference<TMP_FontAsset>[] m_TmpFontAssets;
#endif
		[Tooltip("按语言索引的 UGUI 字体软引用：下标 = 当前语言列下标（下标越界或空元素保持原字体）")]
		[SerializeField, LanguageIndexed] private AssetReference<Font>[] m_UguiFonts;

		// 呈现版本号：连切/销毁时丢弃过期的异步字体加载
		private int _presentationVersion;

		protected override void Prepare()
		{
#if (TEXT_MESH_PRO_INSTALLED || UNITY_UGUI2_INSTALLED)
			var component = ComponentFinder.Find<TextMesh, Text, TMP_Text>(this);
#else
			var component = ComponentFinder.Find<TextMesh, Text>(this);
#endif
			if (component == null) return;

			if (component is TextMesh textMesh)
			{
				_injector = new TextMeshInjector(textMesh);
			}
			else if (component is Text text)
			{
				_injector = new UITextInjector(text);
			}
#if (TEXT_MESH_PRO_INSTALLED || UNITY_UGUI2_INSTALLED)
			else if (component is TMP_Text tmp)
			{
				_injector = new TMPInjector(tmp);
			}
#endif
		}

		protected override void OnDestroy()
		{
			// 销毁后在途加载自行丢弃
			_presentationVersion++;
			base.OnDestroy();
		}

		protected override void Localize() => Apply(m_TextId);

#if UNITY_EDITOR
		internal override string GetPreviewDescriptor()
		{
			if (string.IsNullOrEmpty(m_TextId)) return null;

			var status = LocalizationService.ResolvePreviewText(m_TextId, out var text, out var language);
			return status == EPreviewResolveStatus.Resolved
				? text
				: LanguageTag(language) + DescribeUnresolvedPreview(m_TextId, status);
		}
#endif

		public bool ChangeID(string textId)
		{
			if (string.IsNullOrEmpty(textId)) return false;
			// 同 ID 早退：Timeline 每帧调用 ChangeID，避免重复查询与文本重排版
			if (textId == m_TextId) return true;
			return Apply(textId);
		}

		/// <summary>
		/// 应用指定文本 ID 的本地化字符串到目标组件。
		/// </summary>
		private bool Apply(string textId)
		{
			if (string.IsNullOrEmpty(textId)) return false;

#if UNITY_EDITOR
			// 非播放态不把译文写回目标组件（会标脏场景并留下"忘了还原"的错文案）；
			// 编辑器预览改由 Inspector 侧的 LocalizerPreviewEditor 出字，Timeline 预览另议。
			if (!Application.isPlaying)
			{
				return false;
			}
#endif

			// 数据未就绪（表未加载完）：静默推迟——首次加载成功的语言切换会重注入全部本地化器；
			// 「未就绪」不是「缺译」，不该按缺译给每个本地化器刷一条错误日志
			if (!IsLocalizationDataReady) return false;

			// 缺译即露 key：单趟 GetTextFromId——缺失/空白格得到 ID 原文并计缺译（漏翻在界面上可见）。
			// 文本展示不走 TryGet 的「无则报」：那会把空白格打成不可用、拒注并留下旧文案，与产品取向相悖。
			var text = GameApp.Localization.GetTextFromId(textId);

			if (_injector == null)
			{
				if (Application.isPlaying) LogUtility.Error("TextLocalizer {0}: no injectable text component found.", name);
				return false;
			}

			m_TextId = textId;
			_injector.Inject(text, this);
			ApplyLanguagePresentation();
			return true;
		}

		/// <summary>
		/// 应用语言联动的呈现属性：TMP 的 RTL 方向（阿拉伯/希伯来等）与按语言索引的字体软引用。
		/// </summary>
		/// <remarks>越界或空元素保持组件原值；字体经 <see cref="LoadIndexedAsync{T}"/> 异步回填，版本号防连切。</remarks>
		private void ApplyLanguagePresentation()
		{
			var languageIndex = GameApp.Localization.CurrentLanguageIndex;

#if (TEXT_MESH_PRO_INSTALLED || UNITY_UGUI2_INSTALLED)
			if (_injector is TMPInjector tmpInjector)
			{
				var tmp = tmpInjector.Component;
				if (tmp == null) return;

				// RTL 同步生效；字体软引用异步回填
				tmp.isRightToLeftText = GameApp.Localization.IsCurrentLanguageRightToLeft;

				if (m_TmpFontAssets != null && languageIndex >= 0 && languageIndex < m_TmpFontAssets.Length)
				{
					ApplyTmpFontAsync(tmpInjector, m_TmpFontAssets[languageIndex]).Forget();
				}

				return;
			}
#endif

			if (_injector is UITextInjector uiTextInjector)
			{
				var uiText = uiTextInjector.Component;
				if (uiText == null) return;

				// UGUI 无 RTL：只按语言索引换字体
				if (m_UguiFonts != null && languageIndex >= 0 && languageIndex < m_UguiFonts.Length)
				{
					ApplyUguiFontAsync(uiTextInjector, m_UguiFonts[languageIndex]).Forget();
				}
			}
		}

#if (TEXT_MESH_PRO_INSTALLED || UNITY_UGUI2_INSTALLED)
		/// <summary>
		/// 异步取 TMP 字体回填；版本过期或空值不动组件。
		/// </summary>
		private async UniTaskVoid ApplyTmpFontAsync(TMPInjector injector, AssetReference<TMP_FontAsset> reference)
		{
			var version = ++_presentationVersion;
			var fontAsset = await LoadIndexedAsync(reference, this.GetCancellationTokenOnDestroy());
			if (version != _presentationVersion || fontAsset == null) return;

			var tmp = injector.Component;
			if (tmp == null) return;
			tmp.font = fontAsset;
		}
#endif

		/// <summary>
		/// 异步取 UGUI 字体回填；版本过期或空值不动组件。
		/// </summary>
		private async UniTaskVoid ApplyUguiFontAsync(UITextInjector injector, AssetReference<Font> reference)
		{
			var version = ++_presentationVersion;
			var font = await LoadIndexedAsync(reference, this.GetCancellationTokenOnDestroy());
			if (version != _presentationVersion || font == null) return;

			var uiText = injector.Component;
			if (uiText == null) return;
			uiText.font = font;
		}

		public void Clear()
		{
			m_TextId = null;
			_injector?.Clear();
		}
	}
}
