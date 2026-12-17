using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.UI;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UGUI;

namespace Moirai.GameLogic.UI
{
    /// <summary>
    /// 启动界面：承载各 UI 模式示例的入口按钮。
    /// </summary>
    [Window(EUILayer.UI, fullScreen: false)]
    public partial class StartScreen : UIWindow, IUIWindow<string>
    {
        /// <summary>开窗载荷：显示在信息文本上的文案。</summary>
        private string _args;

        /// <summary>视图 Binder；视图就绪后经预制体根节点取回。</summary>
        private StartScreenBinder _binder;

        /// <inheritdoc />
        public void SetArgs(string args) => _args = args;

        /// <inheritdoc />
        protected override void OnViewReady(IUIView view)
        {
            var root = (view as UGUIView)?.Root;
            _binder = root != null ? root.GetComponent<StartScreenBinder>() : null;
            if (_binder == null)
            {
                throw new UIException(EUIErrorCode.LoadFailed,
                    $"UIOPEN: root '{(root != null ? root.name : "null")}' is missing StartScreenBinder.");
            }

            if (_binder.BtnSampleLogin == null || _binder.BtnSampleShop == null
                || _binder.BtnSamplePlayerStatus == null || _binder.BtnSampleSettings == null)
            {
                throw new UIException(EUIErrorCode.LoadFailed,
                    "UIOPEN: StartScreen sample buttons are not wired.");
            }

            _binder.BtnSampleLogin.onClick.AddListener(OpenLoginSample);
            _binder.BtnSampleShop.onClick.AddListener(OpenShopSample);
            _binder.BtnSamplePlayerStatus.onClick.AddListener(OpenPlayerStatusSample);
            _binder.BtnSampleSettings.onClick.AddListener(OpenSettingsSample);
        }

        /// <inheritdoc />
        /// <remarks>轻量中介示例：把载荷文案填到文本是静态数据填充，走 OnDataFill（首装与复用均触发、早于开窗过渡）。</remarks>
        protected override void OnDataFill()
        {
            if (_binder != null)
            {
                _binder.TmpInfo.text = _args;
            }
        }

        /// <inheritdoc />
        protected override void OnDestroyed()
        {
            UnwireButtons();
            _binder = null;
        }

        /// <inheritdoc />
        protected override void OnOpenFailed()
        {
            UnwireButtons();
            _binder = null;
        }

        /// <summary>
        /// 打开 UGUI MVP 登录示例。
        /// </summary>
        private void OpenLoginSample() => OpenSampleAsync<LoginWindow>("login", default).Forget();

        /// <summary>
        /// 打开 UGUI MVC 商店示例。
        /// </summary>
        private void OpenShopSample() => OpenSampleAsync<ShopWindow>("shop", default).Forget();

        /// <summary>
        /// 打开 UGUI MVVM 角色状态示例。
        /// </summary>
        private void OpenPlayerStatusSample() =>
            OpenSampleAsync<PlayerStatusWindow>("player_status", default).Forget();

        /// <summary>
        /// 打开 UITK MVVM 设置示例。
        /// </summary>
        private void OpenSettingsSample() =>
            OpenSampleAsync<SettingsWindow>("settings", new UIOpenOptions("uitk")).Forget();

        /// <summary>
        /// 按配置表 id 开窗；失败只记日志，不打断入口界面。
        /// </summary>
        /// <typeparam name="TWindow">示例窗口类型。</typeparam>
        /// <param name="windowId">配置表 id。</param>
        /// <param name="options">开窗选项。</param>
        private async UniTaskVoid OpenSampleAsync<TWindow>(string windowId, UIOpenOptions options)
            where TWindow : UIWindow, new()
        {
            var result = await Context.UI.OpenAsync<TWindow, UIEmptyArgs>(windowId, default, options,
                CancellationToken.None);
            if (!result.IsSuccess)
            {
                LogUtility.Warning("UIOPEN: sample window '{0}' failed: {1}", windowId, result.ErrorCode);
            }
        }

        /// <summary>
        /// 解除入口按钮订阅。
        /// </summary>
        private void UnwireButtons()
        {
            if (_binder == null)
            {
                return;
            }

            _binder.BtnSampleLogin?.onClick.RemoveListener(OpenLoginSample);
            _binder.BtnSampleShop?.onClick.RemoveListener(OpenShopSample);
            _binder.BtnSamplePlayerStatus?.onClick.RemoveListener(OpenPlayerStatusSample);
            _binder.BtnSampleSettings?.onClick.RemoveListener(OpenSettingsSample);
        }
    }
}
