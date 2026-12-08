using System.Threading;
using Cysharp.Threading.Tasks;
using FairyGUI;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Runtime;
using UnityEngine;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// FairyGUI 设计模式示例引导器：自建本地 UI 服务，用屏幕按钮打开示例，不使用热键。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FairyGUISampleBootstrap : MonoBehaviour
    {
        private const string MVP_WINDOW_ID = "fairy_mvp";
        private const string MVC_WINDOW_ID = "fairy_mvc";
        private const string MVVM_WINDOW_ID = "fairy_mvvm";
        private const float PANEL_WIDTH = 640f;
        private const float PANEL_HEIGHT = 420f;
        private const float MENU_WIDTH = 520f;
        private const float MENU_HEIGHT = 260f;

        /// <summary>示例专用 UI 服务；随场景销毁关停。</summary>
        private UIService _service;

        /// <summary>示例入口菜单。</summary>
        private GComponent _menuRoot;

        /// <summary>
        /// 创建本地服务并显示屏幕按钮入口。
        /// </summary>
        private void Start()
        {
            _service = new UIServiceBuilder()
                .WithBackend(new FairyGUIBackendFactory(LoadSampleView))
                .Build();
            FairyGUISampleRuntime.Service = _service;
            BuildMenu();
        }

        /// <summary>
        /// 关停本地服务并断开示例运行时桥。
        /// </summary>
        private void OnDestroy()
        {
            DestroyMenu();

            if (ReferenceEquals(FairyGUISampleRuntime.Service, _service))
            {
                FairyGUISampleRuntime.Service = null;
            }

            _service?.ShutdownForTests();
            _service = null;
        }

        /// <summary>
        /// 构建示例入口菜单。
        /// </summary>
        private void BuildMenu()
        {
            if (_menuRoot != null)
            {
                return;
            }

            FairyGUISampleControls.EnsureDefaultFont();
            _menuRoot = new GComponent { name = "FairyGUISampleMenu" };
            _menuRoot.SetSize(MENU_WIDTH, MENU_HEIGHT);
            GRoot.inst.AddChild(_menuRoot);
            CenterMenu();

            FairyGUISampleControls.AddBackground(_menuRoot, MENU_WIDTH, MENU_HEIGHT);
            FairyGUISampleControls.AddLabel(_menuRoot, "FairyGUI UI Patterns", 24f, 18f, 22,
                new Color(0.75f, 0.90f, 1f));
            FairyGUISampleControls.AddLabel(_menuRoot, "点击按钮打开示例；示例窗口右上角关闭后返回本菜单。",
                24f, 62f, 14, new Color(0.62f, 0.70f, 0.82f));

            FairyGUISampleControls.AddButton(_menuRoot, "MVP · 登录", 24f, 104f, 220f, 36f,
                () => Open<FairyGUILoginWindow>(MVP_WINDOW_ID));
            FairyGUISampleControls.AddButton(_menuRoot, "MVC · 商店", 24f, 150f, 220f, 36f,
                () => Open<FairyGUIShopWindow>(MVC_WINDOW_ID));
            FairyGUISampleControls.AddButton(_menuRoot, "MVVM · 角色状态", 24f, 196f, 220f, 36f,
                () => Open<FairyGUIPlayerStatusWindow>(MVVM_WINDOW_ID));
        }

        /// <summary>
        /// 移除示例入口菜单。
        /// </summary>
        private void DestroyMenu()
        {
            if (_menuRoot == null)
            {
                return;
            }

            if (_menuRoot.displayObject != null && _menuRoot.displayObject.gameObject != null)
            {
                _menuRoot.RemoveFromParent();
                _menuRoot.Dispose();
            }

            _menuRoot = null;
        }

        /// <summary>
        /// 把菜单居中到当前 GRoot。
        /// </summary>
        private void CenterMenu()
        {
            _menuRoot.SetXY((GRoot.inst.width - MENU_WIDTH) * 0.5f,
                (GRoot.inst.height - MENU_HEIGHT) * 0.5f);
        }

        /// <summary>
        /// 按窗口类型与标识打开示例；已在栈内时不重复装载。
        /// </summary>
        /// <typeparam name="TWindow">示例窗口类型。</typeparam>
        /// <param name="windowId">示例窗口标识。</param>
        private void Open<TWindow>(string windowId) where TWindow : UIWindow, new()
        {
            if (_service == null || _service.GetWindow(windowId) != null)
            {
                return;
            }

            _service.OpenAsync<TWindow, UIEmptyArgs>(windowId, default, default,
                CancellationToken.None).Forget();
        }

        /// <summary>
        /// 创建示例画布；返回的是运行期 GComponent，不是 Unity 预制体或 FairyGUI 包。
        /// </summary>
        /// <remarks>窗口标识只用于区分示例，不映射到 Resources 路径。</remarks>
        private static UniTask<GObject> LoadSampleView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var root = new GComponent { name = request.WindowId };
            root.SetSize(PANEL_WIDTH, PANEL_HEIGHT);
            return UniTask.FromResult<GObject>(root);
        }
    }
}
