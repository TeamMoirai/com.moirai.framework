using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// UI 服务懒加载宿主：首次取用时按 <see cref="UIServiceSettings"/> 装配并注册 <see cref="IUIService"/> 契约。
    /// </summary>
    /// <remarks>
    /// 刻意声明为非 static 宿主（方案 W7.4.4）：内置服务预热清单只收 static 接口契约宿主，UI 因此保持"首次取用才装配"的懒加载语义， <br />
    /// 不进组合根预热——项目侧组合根经 <c>UIServiceBuilder</c> 注册的实例由懒链优先复用。 <br />
    /// 若测试、Mod 或宿主已提前注入服务（经 <see cref="Service"/> / <see cref="Internal_UseHandler"/> 或 GameServices 契约注册）， <br />
    /// 懒链直接复用既有实例，不再读取配置构建组合根。 <br />
    /// 双契约：装配时除 <see cref="IUIService"/> 消费契约外，具体类型 <see cref="UIService"/> 作为兼容入口一并注册。 <br />
    /// <see cref="Handler"/> / <see cref="Internal_UseHandler"/> 等成员由 <c>ProviderHandlerHostGenerator</c> 生成。
    /// </remarks>
    [ProviderHandlerHost(typeof(IUIService))]
    public partial class UIServiceHost
    {
        /// <summary>当前 UI 服务：首次读取触发按配置懒装配；可直接换入测试或 Mod 提供的实现（经默认世界 App 绑定替换，W7.6 接缝语义）。</summary>
        public static IUIService Service
        {
            get => Handler;
            set => _ = Internal_UseHandler(value);
        }

        /// <summary>当前具体 UI 服务实例；非 <see cref="UIService"/> 实现的契约服务返回 null。</summary>
        internal static UIService Current => Handler as UIService;

        /// <summary>
        /// 懒链 settings 来源：已有契约/具体实例优先，否则按框架配置装配默认实例。
        /// </summary>
        /// <returns>待注册的 UI 服务实例；不为 null。</returns>
        internal static IUIService GetHandlerFromSettings()
        {
            var contractService = GameServices.GetService<IUIService>();
            if (contractService != null)
            {
                RegisterConcreteContract(contractService);
                return contractService;
            }

            var concreteService = GameServices.GetService<UIService>();
            if (concreteService != null)
            {
                return concreteService;
            }

            var created = CreateFromSettings(UIServiceSettings.Instance);
            GameServices.RegisterService(EServiceScopeKind.App, created);
            return created;
        }

        /// <summary>按指定配置构建 UI 服务实例（懒链与测试共用）。</summary>
        /// <param name="settings">UI 服务配置；不能为 null。</param>
        /// <returns>构建好的 UI 服务。</returns>
        internal static UIService CreateFromSettings(UIServiceSettings settings)
        {
            return new UIServiceBuilder()
                .WithSettings(settings)
                .Build();
        }

        /// <summary>为已有契约实现补登具体类型契约，兼容按 <see cref="UIService"/> 解析的旧入口。</summary>
        private static void RegisterConcreteContract(IUIService service)
        {
            if (service is UIService concrete)
            {
                GameServices.RegisterService(EServiceScopeKind.App, concrete);
            }
        }
    }
}
