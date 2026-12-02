using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UGUI;
using Moirai.Atropos.UI.UGUI.Binding;
using UnityEngine;

namespace Moirai.Atropos.UI.Samples.Core
{
    /// <summary>
    /// CoreSample 主入口：组装 UI 服务 → 定义窗口 → 开窗 → 读取结构化结果 → 关窗。
    /// </summary>
    public sealed class SampleUsage : MonoBehaviour
    {
        /// <summary>UI 服务实例。</summary>
        private UIService _service;

        /// <summary>
        /// Play 模式下调用：跑通最小开窗闭环。
        /// </summary>
        public async UniTaskVoid Run()
        {
            // 1. 组装：登记内置 UGUI 后端 + 集合增量落地器 + 显式默认后端。
            //    文档见 Documentation~/UI/QuickStart.md。
            _service = new UIServiceBuilder()
                .WithUGUI()
                .WithCollectionDispatcher(new UGUICollectionBindDispatcher())
                .WithDefaultBackendId(UGUIBackendDescriptor.BACKEND_ID)
                .Build();

            // 2. 开窗：结构化结果，预期失败不抛异常。
            var ct = this.GetCancellationTokenOnDestroy();
            UIOpenResult result = await _service.OpenAsync<SampleWindow, SampleArgs>(
                "sample", new SampleArgs { Title = "Hello UI" }, default, ct);

            if (result.IsSuccess)
            {
                Debug.Log($"[CoreSample] opened '{result.Window.WindowId}' handle={result.WindowHandle.Id}/{result.WindowHandle.Generation}");
            }
            else
            {
                Debug.LogWarning($"[CoreSample] open failed: {result.ErrorCode}");
                return;
            }

            // 3. 查询与系统返回。
            Debug.Log($"[CoreSample] top='{_service.GetTopWindow()?.WindowId}' modal='{_service.CurrentModal?.WindowId}'");

            // 4. 关窗（永久停放档窗口复用时零装载零分配）。
            await _service.CloseAsync(result.WindowHandle, default, ct);
        }

        /// <summary>示例参数。</summary>
        public readonly struct SampleArgs : IUIParameterSet
        {
            /// <summary>窗口标题。</summary>
            public string Title { get; init; }
        }

        /// <summary>示例窗口（常规 UI 层、模态、永久停放档）。</summary>
        [Window(EUILayer.UI, modal: EUIModal.Modal, cacheTimeToDestroy: -1f)]
        private sealed class SampleWindow : UIWindow
        {
        }
    }
}
