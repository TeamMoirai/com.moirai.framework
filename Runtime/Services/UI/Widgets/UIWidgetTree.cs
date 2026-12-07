using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Widgets
{
    /// <summary>
    /// 子 Widget 树：统一创建、登记与级联销毁一组子视图，并把父级寿命令牌接到每个实例。
    /// </summary>
    /// <remarks>
    /// 窗口经 <see cref="UIWidgetContext.LifetimeToken"/> 建立根树，Widget 经 <see cref="UIWidget.Children"/> 建立子树，形成一棵随父销毁的树。 <br />
    /// 创建中的异步续体在树销毁后一律丢弃已得视图并销毁，不得回填已销毁的视图树。 <br />
    /// 本类主线程契约；销毁幂等；令牌取消后不重复销毁。
    /// </remarks>
    public sealed class UIWidgetTree : IDisposable
    {
        /// <summary>后端子视图宿主。</summary>
        private readonly IUIWidgetHost _host;

        /// <summary>默认挂载槽位。</summary>
        private readonly object _mountRoot;

        /// <summary>所属 UI 服务；可为空。</summary>
        private readonly IUIService _ui;

        /// <summary>父子视图；窗口直属树为空。</summary>
        private readonly UIWidget _parent;

        /// <summary>本树寿命令牌源；随 Dispose 取消，不 Dispose 以便在途续体安全读取。</summary>
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();

        /// <summary>父级令牌登记；空令牌为默认值。</summary>
        private readonly CancellationTokenRegistration _parentRegistration;

        /// <summary>已创建的子树列表（按创建顺序）。</summary>
        private readonly List<UIWidget> _widgets = new List<UIWidget>(4);

        /// <summary>是否已销毁。</summary>
        private bool _isDisposed;

        /// <summary>
        /// 构造子 Widget 树。
        /// </summary>
        /// <param name="host">后端子视图宿主。</param>
        /// <param name="mountRoot">默认挂载槽位；空值由后端回退到自己的默认根。</param>
        /// <param name="ui">所属 UI 服务；纯逻辑测试可为空。</param>
        /// <param name="parentToken">父级寿命令牌；取消即级联销毁本树。</param>
        /// <param name="parent">父子视图；窗口直属树为空。</param>
        public UIWidgetTree(IUIWidgetHost host, object mountRoot = null, IUIService ui = null,
            CancellationToken parentToken = default, UIWidget parent = null)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _mountRoot = mountRoot;
            _ui = ui;
            _parent = parent;
            if (parentToken.CanBeCanceled)
            {
                _parentRegistration = parentToken.Register(static state => ((UIWidgetTree)state).Dispose(), this);
            }
        }

        /// <summary>获取本树寿命令牌；树销毁时取消。</summary>
        public CancellationToken LifetimeToken => _lifetime.Token;

        /// <summary>获取是否已销毁。</summary>
        public bool IsDisposed => _isDisposed;

        /// <summary>获取已创建的子树快照（按创建顺序）。</summary>
        public IReadOnlyList<UIWidget> Widgets => _widgets;

        /// <summary>
        /// 创建一个子 Widget（无参构造）。
        /// </summary>
        /// <typeparam name="TWidget">子 Widget 类型。</typeparam>
        /// <param name="request">装载请求。</param>
        /// <param name="ct">调用方取消令牌；与树令牌链接。</param>
        /// <returns>创建完成的子 Widget。</returns>
        public UniTask<TWidget> CreateAsync<TWidget>(UIWidgetLoadRequest request, CancellationToken ct = default)
            where TWidget : UIWidget, new()
        {
            return CreateAsync(static () => new TWidget(), request, ct);
        }

        /// <summary>
        /// 创建一个子 Widget（显式工厂，供带参构造或复用实例）。
        /// </summary>
        /// <typeparam name="TWidget">子 Widget 类型。</typeparam>
        /// <param name="factory">实例工厂。</param>
        /// <param name="request">装载请求。</param>
        /// <param name="ct">调用方取消令牌；与树令牌链接。</param>
        /// <returns>创建完成的子 Widget。</returns>
        /// <exception cref="ObjectDisposedException">树已销毁。</exception>
        /// <exception cref="OperationCanceledException">创建期间树或调用方取消；已得视图已被销毁。</exception>
        public async UniTask<TWidget> CreateAsync<TWidget>(Func<TWidget> factory, UIWidgetLoadRequest request,
            CancellationToken ct = default) where TWidget : UIWidget
        {
            if (factory == null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(UIWidgetTree));
            }

            var linked = ct.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(LifetimeToken, ct)
                : null;
            var token = linked != null ? linked.Token : LifetimeToken;
            IUIWidgetView view;
            try
            {
                view = await _host.CreateWidgetAsync(ResolveRequest(request), token);
            }
            catch
            {
                linked?.Dispose();
                throw;
            }

            if (view == null)
            {
                linked?.Dispose();
                throw new UIException(EUIErrorCode.ViewAssetMissing,
                    $"UIWIDGET: 模板装载返回空视图 '{request.AssetLocation}'。");
            }

            // 树已销毁（父窗口关闭/父 Widget 释放）：丢弃迟到视图，不回填列表。
            if (_isDisposed)
            {
                _host.DestroyWidget(view);
                linked?.Dispose();
                throw new OperationCanceledException("UIWIDGET: 所属树已销毁，丢弃迟到视图。");
            }

            var widget = factory();
            if (widget == null)
            {
                _host.DestroyWidget(view);
                linked?.Dispose();
                throw new InvalidOperationException("UIWIDGET: 子 Widget 工厂返回空实例。");
            }

            var context = new UIWidgetContext(_ui, _host, _parent, LifetimeToken);
            widget.Attach(context, view, request.TemplateId);
            _widgets.Add(widget);
            linked?.Dispose();
            return widget;
        }

        /// <summary>
        /// 销毁整棵树：取消令牌、按逆序销毁全部子 Widget；幂等。
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _lifetime.Cancel();
            for (var i = _widgets.Count - 1; i >= 0; i--)
            {
                _widgets[i].Dispose();
            }

            _widgets.Clear();
            _parentRegistration.Dispose();
        }

        /// <summary>
        /// 解析装载槽位：请求显式槽位优先，否则用树默认槽位。
        /// </summary>
        /// <param name="request">原始请求。</param>
        /// <returns>挂载槽位已补全的请求。</returns>
        private UIWidgetLoadRequest ResolveRequest(UIWidgetLoadRequest request)
        {
            if (request.MountRoot != null || _mountRoot == null)
            {
                return request;
            }

            return new UIWidgetLoadRequest(request.TemplateId, request.AssetLocation, _mountRoot,
                request.FromResources);
        }
    }
}
