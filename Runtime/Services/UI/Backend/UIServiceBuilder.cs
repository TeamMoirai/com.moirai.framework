using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.UGUI;
using Moirai.Atropos.UI.UITK;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// UI 服务构建器：收集后端工厂并构造实例化 <see cref="DefaultUIBackend"/>。
    /// </summary>
    /// <remarks>
    /// 支持 App 作用域装配与隔离测试实例（<see cref="UIFakeBackend"/>）；不触碰全局静态门面。
    /// </remarks>
    public sealed class UIServiceBuilder
    {
        /// <summary>后端工厂集合。</summary>
        private readonly List<IUIBackendFactory> _factories = new List<IUIBackendFactory>();

        /// <summary>绑定作用域工厂；空值使用生产 BindingContext。</summary>
        private Func<IBindingScope> _bindingScopeFactory;

        /// <summary>集合绑定增量落地器；空值走 SetItemCount 水位回退。</summary>
        private Binding.ICollectionBindDispatcher _collectionDispatcher;

        /// <summary>默认后端标识；空值取初始化顺序首个。</summary>
        private string _defaultBackendId;

        /// <summary>所有 UI 对象统一使用的层。</summary>
        private int _uiLayer = 5;

        /// <summary>转场超时秒数覆盖；NaN 表示读设置资产。</summary>
        private float _transitionTimeoutSeconds = float.NaN;

        /// <summary>装载超时秒数覆盖；NaN 表示读设置资产。</summary>
        private float _loadTimeoutSeconds = float.NaN;

        /// <summary>对话框展示器；空表示无视觉呈现能力。</summary>
        private IUIDialogPresenter _dialogPresenter;

        /// <summary>Toast 展示器；空表示无视觉呈现能力。</summary>
        private IUIToastPresenter _toastPresenter;

        /// <summary>Loading 展示器；空表示无视觉呈现能力。</summary>
        private IUILoadingPresenter _loadingPresenter;

        /// <summary>Loading 最短展示时长（unscaled 秒）。</summary>
        private float _loadingMinDisplaySeconds;

        /// <summary>Toast 同屏上限。</summary>
        private int _toastMaxOnScreen = 4;

        /// <summary>Toast 默认时长（unscaled 秒）。</summary>
        private float _toastDefaultDuration = 3f;

        /// <summary>
        /// 登记一个后端工厂。
        /// </summary>
        /// <param name="factory">后端工厂。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithBackend(IUIBackendFactory factory)
        {
            if (factory == null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            _factories.Add(factory);
            return this;
        }

        /// <summary>
        /// 登记内置 UGUI 后端，并幂等写入公开登记目录。
        /// </summary>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithUGUI()
        {
            RegisterCatalogOnce(UGUIBackendDescriptor.BACKEND_ID,
                new UGUIBackendDescriptor(), new UGUIBackendFactory());
            return WithBackend(new UGUIBackendFactory());
        }

        /// <summary>
        /// 登记内置 UITK 后端，并幂等写入公开登记目录。
        /// </summary>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithUITK()
        {
            RegisterCatalogOnce(UITKBackendDescriptor.BACKEND_ID,
                new UITKBackendDescriptor(), new UITKBackendFactory());
            return WithBackend(new UITKBackendFactory());
        }

        /// <summary>
        /// 登记假后端（测试与隔离验证用），并幂等写入公开登记目录。
        /// </summary>
        /// <param name="capabilities">假后端声明的能力矩阵。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithFakeBackend(EUIBackendCapability capabilities)
        {
            var descriptor = new UIFakeBackendDescriptor(capabilities);
            var factory = new UIFakeBackendFactory(new UIFakeBackend(descriptor));
            RegisterCatalogOnce(descriptor.Id, descriptor, factory);
            return WithBackend(factory);
        }

        /// <summary>
        /// 注入对话框展示器（应用/Samples 提供视觉呈现；Core 无视觉资源）。
        /// </summary>
        /// <param name="presenter">对话框展示器。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithDialogPresenter(IUIDialogPresenter presenter)
        {
            _dialogPresenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
            return this;
        }

        /// <summary>
        /// 注入 Toast 展示器与同屏配置（应用/Samples 提供视觉呈现）。
        /// </summary>
        /// <param name="presenter">Toast 展示器。</param>
        /// <param name="maxOnScreen">同屏上限。</param>
        /// <param name="defaultDuration">默认时长（unscaled 秒）。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithToastPresenter(IUIToastPresenter presenter, int maxOnScreen = 4,
            float defaultDuration = 3f)
        {
            _toastPresenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
            _toastMaxOnScreen = maxOnScreen < 1 ? 1 : maxOnScreen;
            _toastDefaultDuration = defaultDuration;
            return this;
        }

        /// <summary>
        /// 注入 Loading 展示器与最短展示配置（应用/Samples 提供视觉呈现）。
        /// </summary>
        /// <param name="presenter">Loading 展示器。</param>
        /// <param name="minDisplaySeconds">最短展示时长（unscaled 秒）。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithLoadingPresenter(IUILoadingPresenter presenter,
            float minDisplaySeconds = 0f)
        {
            _loadingPresenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
            _loadingMinDisplaySeconds = minDisplaySeconds > 0f ? minDisplaySeconds : 0f;
            return this;
        }

        /// <summary>
        /// 覆盖开/关转场超时秒数；不大于 0 表示不限。未调用时读取 <see cref="UIServiceSettings"/> 配置。
        /// </summary>
        /// <param name="seconds">超时秒数。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithTransitionTimeoutSeconds(float seconds)
        {
            _transitionTimeoutSeconds = seconds;
            return this;
        }

        /// <summary>
        /// 覆盖视图装载超时秒数；不大于 0 表示不限。未调用时读取 <see cref="UIServiceSettings"/> 配置。
        /// </summary>
        /// <param name="seconds">装载超时秒数。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithLoadTimeoutSeconds(float seconds)
        {
            _loadTimeoutSeconds = seconds;
            return this;
        }

        /// <summary>
        /// 按配置资产装配：读取 <c>UIServiceSettings.m_EnabledHandlers</c> 逐支注入后端，默认后端取清单首项。
        /// </summary>
        /// <remarks>
        /// 与旧服务一致：启用清单为空立即抬错；空槽位抬错；同一后端重复声明抬错。 <br />
        /// 显式 <see cref="WithBackend"/> / <see cref="WithDefaultBackendId"/> 先于本方法调用时保留显式注入，避免覆盖隔离测试装配。
        /// </remarks>
        /// <param name="settings">配置资产；空值抛异常。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithSettings(UIServiceSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _uiLayer = settings.UILayer;
            return WithEnabledHandlers(settings.EnabledHandlers);
        }

        /// <summary>
        /// 覆盖所有 UI 对象统一使用的层；须被 UI 相机 culling mask 包含。
        /// </summary>
        /// <param name="layer">层索引 0-31。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithUILayer(int layer)
        {
            _uiLayer = layer < 0 ? 0 : layer > 31 ? 31 : layer;
            return this;
        }

        /// <summary>
        /// 按启用清单逐支注入后端工厂与集合落地器；清单为空、含空项或重复标识时抬错。
        /// </summary>
        /// <param name="handlers">后端驱动者清单。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithEnabledHandlers(IEnumerable<UIBackendRegistration> handlers)
        {
            if (handlers == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    "UISERVICE: 后端启用清单为空引用；请在 UIServiceSettings 中至少启用一支后端。");
            }

            // 先整表校验再装配：重复项在注册进公开目录前就抬错，不留半装配副作用。
            var validated = new List<UIBackendRegistration>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var count = 0;
            foreach (var handler in handlers)
            {
                if (handler == null)
                {
                    throw new UIException(EUIErrorCode.InvalidRequest,
                        $"UISERVICE: 后端启用清单第 {count + 1} 项为空槽位，不允许空项。");
                }

                count++;
                var id = handler.BackendId;
                if (string.IsNullOrEmpty(id))
                {
                    throw new UIException(EUIErrorCode.InvalidRequest,
                        $"UISERVICE: 后端启用清单第 {count} 项标识为空。");
                }

                if (!seen.Add(id))
                {
                    throw new UIException(EUIErrorCode.InvalidRequest,
                        $"UISERVICE: 后端启用清单第 {count} 项标识 '{id}' 重复：同一后端只允许启用一次。");
                }

                validated.Add(handler);
            }

            if (count == 0)
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    "UISERVICE: 没有启用任何 UI 后端；请在 UIServiceSettings.m_EnabledHandlers 中至少列一支。");
            }

            Binding.ICollectionBindDispatcher configDispatcher = null;
            for (var i = 0; i < validated.Count; i++)
            {
                var handler = validated[i];
                var id = handler.BackendId;
                var factory = handler.CreateFactory();
                if (factory == null)
                {
                    throw new UIException(EUIErrorCode.BackendUnavailable,
                        $"UISERVICE: 后端 '{id}' 的驱动者未返回工厂。");
                }

                RegisterCatalogOnce(id, handler.Descriptor, factory);
                _factories.Add(factory);

                // 配置驱动的路径：dispatcher 由 handler 自带；显式 WithCollectionDispatcher 已设置时不覆盖。
                if (_collectionDispatcher == null && configDispatcher == null)
                {
                    configDispatcher = handler.CreateCollectionDispatcher();
                }
            }

            if (_collectionDispatcher == null)
            {
                _collectionDispatcher = configDispatcher;
            }

            return this;
        }

        /// <summary>
        /// 指定默认后端标识，覆盖"初始化顺序首个"的解析口径。
        /// </summary>
        /// <param name="backendId">默认后端标识。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithDefaultBackendId(string backendId)
        {
            _defaultBackendId = backendId;
            return this;
        }

        /// <summary>
        /// 从公开登记目录装配全部后端（按 InitializePriority 升序），用于组合根只依赖目录的场景。
        /// </summary>
        /// <param name="required">过滤所需能力；默认不过滤。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithCatalogBackends(EUIBackendCapability required = EUIBackendCapability.None)
        {
            var registrations = new List<UIBackendCatalog.UIBackendRegistration>(UIBackendCatalog.RegisteredCount);
            UIBackendCatalog.ExportOrderedRegistrations(registrations);
            for (var i = 0; i < registrations.Count; i++)
            {
                var registration = registrations[i];
                if (UIBackendCatalog.HasCapabilities(registration.Descriptor.Capabilities, required))
                {
                    _factories.Add(registration.Factory);
                }
            }

            return this;
        }

        /// <summary>
        /// 幂等登记到公开目录：已登记时跳过，避免测试内多次构建同 id 抛异常。
        /// </summary>
        private static void RegisterCatalogOnce(string backendId, IUIBackendDescriptor descriptor,
            IUIBackendFactory factory)
        {
            if (!UIBackendCatalog.TryGet(backendId, out _, out _))
            {
                UIBackendCatalog.Register(backendId, descriptor, factory);
            }
        }

        /// <summary>
        /// 登记绑定作用域工厂，用于隔离测试或宿主定制。
        /// </summary>
        public UIServiceBuilder WithBindingScopeFactory(Func<IBindingScope> factory)
        {
            _bindingScopeFactory = factory ?? throw new ArgumentNullException(nameof(factory));
            return this;
        }

        /// <summary>
        /// 注入集合绑定增量落地器；未显式设置绑定作用域工厂时，默认 BindingContext 会携带该落地器。
        /// </summary>
        /// <param name="dispatcher">集合落地器。</param>
        /// <returns>构建器本身。</returns>
        public UIServiceBuilder WithCollectionDispatcher(Binding.ICollectionBindDispatcher dispatcher)
        {
            _collectionDispatcher = dispatcher;
            return this;
        }

        /// <summary>
        /// 构造 UI 服务实例。
        /// </summary>
        /// <returns>新的 UI 服务。</returns>
        public DefaultUIBackend Build()
        {
            return new DefaultUIBackend(_factories, _bindingScopeFactory, _defaultBackendId, _collectionDispatcher,
                _uiLayer, _transitionTimeoutSeconds, _dialogPresenter, _toastPresenter,
                _toastMaxOnScreen, _toastDefaultDuration, _loadingPresenter,
                _loadingMinDisplaySeconds, _loadTimeoutSeconds);
        }
    }
}
