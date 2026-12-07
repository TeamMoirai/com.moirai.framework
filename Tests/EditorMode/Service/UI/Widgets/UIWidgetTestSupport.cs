using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Widgets;

namespace Moirai.Atropos.UI.Tests.EditorMode.Widgets
{
    /// <summary>
    /// Widget 测试替身：可注入装载行为的宿主与可观测的视图。
    /// </summary>
    internal sealed class FakeWidgetHost : IUIWidgetHost
    {
        /// <summary>已创建的视图（按创建顺序）。</summary>
        public readonly List<FakeWidgetView> Views = new List<FakeWidgetView>();

        /// <summary>装载钩子；为空时立即返回新视图。</summary>
        public Func<UIWidgetLoadRequest, CancellationToken, UniTask<IUIWidgetView>> Handler;

        /// <summary>宿主被调用创建的总次数。</summary>
        public int CreateCount;

        /// <inheritdoc />
        public UniTask<IUIWidgetView> CreateWidgetAsync(UIWidgetLoadRequest request, CancellationToken ct)
        {
            CreateCount++;
            if (Handler != null)
            {
                return Handler(request, ct);
            }

            return UniTask.FromResult<IUIWidgetView>(NewView(request));
        }

        /// <summary>
        /// 登记并返回一个新视图。
        /// </summary>
        /// <param name="request">装载请求。</param>
        /// <returns>新视图。</returns>
        public FakeWidgetView NewView(UIWidgetLoadRequest request)
        {
            var view = new FakeWidgetView(request.TemplateId);
            Views.Add(view);
            return view;
        }

        /// <inheritdoc />
        public void DestroyWidget(IUIWidgetView view)
        {
            view?.Destroy();
        }
    }

    /// <summary>
    /// 可观测的假子视图。
    /// </summary>
    internal sealed class FakeWidgetView : IUIWidgetView
    {
        /// <summary>
        /// 构造假视图。
        /// </summary>
        /// <param name="templateId">模板标识。</param>
        public FakeWidgetView(string templateId)
        {
            TemplateId = templateId;
            Root = new object();
        }

        /// <summary>获取模板标识。</summary>
        public string TemplateId { get; }

        /// <inheritdoc />
        public object Root { get; }

        /// <summary>获取是否激活。</summary>
        public bool IsActive { get; private set; }

        /// <summary>获取是否已销毁。</summary>
        public bool IsDestroyed { get; private set; }

        /// <inheritdoc />
        public void SetActive(bool active)
        {
            IsActive = active;
        }

        /// <inheritdoc />
        public void Destroy()
        {
            IsDestroyed = true;
            IsActive = false;
        }
    }

    /// <summary>
    /// 记录生命周期钩子调用次数与顺序的探针 Widget。
    /// </summary>
    internal class ProbeWidget : UIWidget
    {
        /// <summary>创建次数。</summary>
        public int CreatedCount;

        /// <summary>激活次数。</summary>
        public int ActivatedCount;

        /// <summary>停用次数。</summary>
        public int DeactivatedCount;

        /// <summary>销毁次数。</summary>
        public int DisposedCount;

        /// <summary>生命周期事件顺序（created/activated/deactivated/disposed）。</summary>
        public readonly List<string> Events = new List<string>();

        /// <summary>生命周期观察者；事件名与 <see cref="Events"/> 一致，用于跨实例断言顺序。</summary>
        public System.Action<string> Observer;

        /// <inheritdoc />
        protected override void OnCreated()
        {
            CreatedCount++;
            Events.Add("created");
            Observer?.Invoke("created");
        }

        /// <inheritdoc />
        protected override void OnActivated()
        {
            ActivatedCount++;
            Events.Add("activated");
            Observer?.Invoke("activated");
        }

        /// <inheritdoc />
        protected override void OnDeactivated()
        {
            DeactivatedCount++;
            Events.Add("deactivated");
            Observer?.Invoke("deactivated");
        }

        /// <inheritdoc />
        protected override void OnDisposed()
        {
            DisposedCount++;
            Events.Add("disposed");
            Observer?.Invoke("disposed");
        }
    }
}
