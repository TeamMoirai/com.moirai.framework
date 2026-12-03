using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Input;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;

namespace Moirai.Atropos.UI
{
    /// <summary>
    /// UI 全局查询入口：把散落在旧静态门面上的跨模块查询收敛到 UI 服务实例。
    /// </summary>
    /// <remarks>
    /// 模态、根节点、相机、交互资格与批量关窗等跨模块便利查询，旧版由 <c>UIServiceHelper</c>/静态门面承担，
    /// 本类改为经 <see cref="GameServices"/> 按具体类型解析；未装配完成时全部返回安全默认值，不抛异常。
    /// </remarks>
    public static class UIAccess
    {
        /// <summary>当前 UI 服务；首次读取可按配置懒装配，未就绪时返回 null。</summary>
        public static UIService Service
        {
            get
            {
                var service = UIServiceHost.Current;
                if (service != null) return service;

                GameServices.TryGetService<UIService>(out service);
                return service;
            }
        }

        /// <summary>是否存在模态窗遮挡交互。</summary>
        /// <remarks>一般用于[非UI组件]但想与UI交互的前置判断。</remarks>
        public static bool IsInteractionBlockedByModal =>
            InputService.PreventInteractionUI || Service?.CurrentModal != null;

        /// <summary>UI 根节点（<see cref="UIRootBinding"/> 登记或同名场景根）；未就绪时为 null，不触发新建。</summary>
        public static Transform UIRoot => UIRootBinding.TryResolve();

        /// <summary>当前 UI 相机：优先取 UGUI 后端宿主相机，回退主相机。</summary>
        public static Camera UICamera
        {
            get
            {
                var camera = Service?.UICamera;
                if (camera == null)
                {
                    camera = Camera.main;
                }

                if (camera == null)
                {
                    camera = Object.FindAnyObjectByType<Camera>();
                }

                return camera;
            }
        }

        /// <summary>指定 UI 对象当前是否可交互。</summary>
        /// <remarks>
        /// 对齐旧 <c>UIServiceHelper</c> 口径：全局压制位（加载/转场期）优先；模态遮挡逐对象判定且
        /// 豁免模态窗自身。全局压制位覆盖模态全生命周期，因此模态自身控件须
        /// 经 <see cref="IsCurrentModalObject"/> 豁免穿透，否则模态窗自己的按钮会被压死。
        /// </remarks>
        public static bool IsUIObjectInteractable(GameObject uiObject, bool ignoreModal = false)
        {
            if (uiObject == null || !uiObject.activeInHierarchy) return false;
            if (!ignoreModal && IsBlockedByModal(uiObject)) return false;
            return !InputService.PreventInteractionUI || IsCurrentModalObject(uiObject);
        }

        /// <summary>指定对象是否被模态遮挡；模态窗自身的视图（含子物体）不受自己压制（对齐旧账本口径）。</summary>
        public static bool IsBlockedByModal(GameObject uiObject)
        {
            if (uiObject == null) return false;
            return Service?.CurrentModal != null && !IsCurrentModalObject(uiObject);
        }

        /// <summary>判断对象是否属于当前模态窗的视图（视图根自身或其子物体）。</summary>
        private static bool IsCurrentModalObject(GameObject uiObject)
        {
            var modal = Service?.CurrentModal;
            if (modal?.View is UGUIView view && view.Root != null)
            {
                return view.Root == uiObject || uiObject.IsChildOf(view.Root);
            }

            return false;
        }

        /// <summary>关闭全部窗口（含停放）。</summary>
        public static void CloseAll()
        {
            var service = Service;
            if (service == null) return;

            List<UIWindow> windows = service.Ledger.GetAllWindows();
            for (var i = 0; i < windows.Count; i++)
            {
                var window = windows[i];
                if (window != null)
                {
                    service.CloseAsync(window.Handle).Forget();
                }
            }
        }

        /// <summary>按窗口标识取窗口；未命中为 null。</summary>
        public static UIWindow GetWindow(string windowId) => Service?.GetWindow(windowId);

        /// <summary>按窗口标识关闭窗口（关窗按句柄，标识先取句柄）。</summary>
        public static void Close(string windowId)
        {
            var service = Service;
            var window = service?.GetWindow(windowId);
            if (window != null)
            {
                service.CloseAsync(window.Handle).Forget();
            }
        }

        /// <summary>关闭指定层级以外的全部窗口（对应旧 CloseAllWithOut）。</summary>
        public static void CloseAllExceptLayer(EUILayer layer)
        {
            var service = Service;
            if (service == null) return;

            List<UIWindow> windows = service.Ledger.GetAllWindows();
            for (var i = 0; i < windows.Count; i++)
            {
                var window = windows[i];
                if (window != null && window.WindowLayer != (int)layer)
                {
                    service.CloseAsync(window.Handle).Forget();
                }
            }
        }

        /// <summary>关闭指定层级的全部窗口。</summary>
        public static void CloseAllOfLayer(EUILayer layer)
        {
            var service = Service;
            if (service == null) return;

            List<UIWindow> windows = service.Ledger.GetAllWindows();
            for (var i = 0; i < windows.Count; i++)
            {
                var window = windows[i];
                if (window != null && window.WindowLayer == (int)layer)
                {
                    service.CloseAsync(window.Handle).Forget();
                }
            }
        }
    }
}
