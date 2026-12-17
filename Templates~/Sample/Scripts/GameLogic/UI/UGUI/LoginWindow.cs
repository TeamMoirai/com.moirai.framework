using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.UGUI;

namespace Moirai.GameLogic.UI
{
    /// <summary>
    /// UGUI · MVP 示例：登录窗。
    /// </summary>
    /// <remarks>
    /// MVP 的最佳场景是"表现逻辑复杂、需要单元测试"的表单型界面：
    /// 视图（本类 + Binder）只负责展示与转发，校验/认证/防重入全部在 <see cref="LoginPresenter"/>；
    /// Model 与 Presenter 均为纯 C#，可脱离 Unity 单测。
    /// </remarks>
    [Window(EUILayer.UI, fullScreen: true, cacheTimeToDestroy: -1f)]
    public sealed class LoginWindow : UIWindow
    {
        /// <summary>视图 Binder；视图就绪后经预制体根节点取回。</summary>
        private LoginWindowBinder _binder;

        /// <summary>表现逻辑宿主；窗口停放与销毁时释放。</summary>
        private LoginPresenter _presenter;

        /// <inheritdoc />
        protected override void OnViewReady(IUIView view)
        {
            var root = (view as UGUIView)?.Root;
            _binder = root != null ? root.GetComponent<LoginWindowBinder>() : null;
            if (_binder == null)
            {
                // Binder 缺失属装载失败：抛结构化异常，让开窗协调器回滚并返回 UIOpenResult(LoadFailed)。
                throw new UIException(EUIErrorCode.LoadFailed,
                    $"UIOPEN: 根物体 {(root != null ? root.name : "null")} 缺少组件 LoginWindowBinder。");
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// MVP 示例的静态接线：开窗与停放复用都会进入本钩子，早于开窗过渡，
        /// Presenter 随每次开启重建（停放时已 Dispose 解订）。无需响应式绑定，故用 OnDataFill。
        /// </remarks>
        protected override void OnDataFill()
        {
            if (_binder == null)
            {
                return;
            }

            _presenter = new LoginPresenter(new LoginModel(),
                _binder.InputAccountInput, _binder.InputPasswordInput, _binder.BtnSubmitButton,
                _binder.TextMessageLabel, CloseSelf);
        }

        /// <inheritdoc />
        protected override void OnParked()
        {
            ReleasePresenter();
        }

        /// <inheritdoc />
        protected override void OnDestroyed()
        {
            ReleasePresenter();
            _binder = null;
        }

        /// <inheritdoc />
        protected override void OnOpenFailed()
        {
            ReleasePresenter();
            _binder = null;
        }

        /// <summary>
        /// 释放 Presenter 并置空。
        /// </summary>
        private void ReleasePresenter()
        {
            _presenter?.Dispose();
            _presenter = null;
        }

        /// <summary>
        /// 登录成功后的收尾：按句柄异步关窗。
        /// </summary>
        private void CloseSelf()
        {
            this.CloseSelfAsync().Forget();
        }
    }
}
