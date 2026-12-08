using System;
using System.Collections.Generic;
using System.Threading;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 零反射窗口注册表：窗口类型到「描述符 + 工厂」的唯一登记处，由 <c>UIWindowCodegen</c> 在模块初始化期逐类型填表。
    /// </summary>
    /// <remarks>
    /// 工厂是编译期生成的 <c>static () =&gt; new X()</c>：零运行期反射、IL2CPP 同构，开窗路径不碰 <c>Activator</c>。<br />
    /// 重复登记抛出 <see cref="UIException"/>：生成的模块初始化器每个程序集只登记自己的类型，
    /// 跨程序集同型不可能撞号，撞号只可能来自手写与生成双登记，属于应立即暴露的缺陷。<br />
    /// 线程契约：注册与读取都在主线程（模块初始化与开窗同线程）。
    /// </remarks>
    public static class UIWindowRegistry
    {
        /// <summary>窗口类型到登记条目的表；窗口引用类型键，零装箱。</summary>
        private static readonly Dictionary<Type, UIWindowRegistryEntry> s_Entries =
            new Dictionary<Type, UIWindowRegistryEntry>(64);

        /// <summary>窗口类型到生命周期代次的表；每次创建递增，供句柄代次防 ABA。</summary>
        private static readonly Dictionary<Type, ushort> s_Generations = new Dictionary<Type, ushort>(64);

        /// <summary>全局窗口编号；句柄编号全局单调。</summary>
        private static int s_NextWindowId;

        /// <summary>
        /// 登记一个窗口类。
        /// </summary>
        /// <param name="windowType">窗口类。</param>
        /// <param name="descriptor">注册期解析好的元数据描述符。</param>
        /// <param name="factory">窗口工厂（编译期生成的无参构造委托）。</param>
        public static void Register(Type windowType, UIWindowDescriptor descriptor, Func<UIWindow> factory)
        {
            if (windowType == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "UIWINDOWREGISTRY: 窗口类型为空，无法登记。");
            }

            if (factory == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UIWINDOWREGISTRY: 窗口 '{windowType.FullName}' 的工厂为空，无法登记。");
            }

            if (!typeof(UIWindow).IsAssignableFrom(windowType))
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UIWINDOWREGISTRY: 类型 '{windowType.FullName}' 不是 UIWindow 派生类，无法登记。");
            }

            if (s_Entries.ContainsKey(windowType))
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UIWINDOWREGISTRY: 窗口 '{windowType.FullName}' 已登记，禁止重复登记。");
            }

            s_Entries[windowType] = new UIWindowRegistryEntry(descriptor, factory);
        }

        /// <summary>
        /// 用登记的工厂创建窗口实例，并按给定描述符初始化窗口身份。
        /// </summary>
        /// <remarks>
        /// 窗口标识与默认资产位置取窗口类型名；句柄编号全局单调、代次按类型递增。
        /// 开窗协调器可携带实际资产位置重新 <see cref="UIWindow.Initialize"/>。
        /// </remarks>
        /// <param name="windowType">窗口类。</param>
        /// <param name="descriptor">创建期生效的元数据描述符。</param>
        /// <param name="window">创建的窗口；失败时为 <c>null</c>。</param>
        /// <returns>创建成功时为真。</returns>
        public static bool TryCreate(Type windowType, UIWindowDescriptor descriptor, out UIWindow window)
        {
            window = null;
            if (windowType == null || !s_Entries.TryGetValue(windowType, out var entry))
            {
                return false;
            }

            var created = entry.Factory();
            if (created == null)
            {
                return false;
            }

            created.Initialize(new UIWindowHandle(Interlocked.Increment(ref s_NextWindowId), NextGeneration(windowType)),
                windowType.Name, descriptor.WindowLayer, windowType.Name, descriptor.FromResources, descriptor.FullScreen);
            created.SetModal(ResolveIsModal(descriptor.Modal, descriptor.WindowLayer));
            window = created;
            return true;
        }

        /// <summary>
        /// 解析模态档：显式 <see cref="EUIModal.Modal"/>/<see cref="EUIModal.NonModal"/> 直接生效；
        /// <see cref="EUIModal.Inherit"/> 按层级派生（UI/Popup/System 为模态层，对齐旧实现口径）。
        /// </summary>
        /// <param name="modal">描述符模态档原值。</param>
        /// <param name="windowLayer">窗口层级。</param>
        /// <returns>是否模态。</returns>
        private static bool ResolveIsModal(byte modal, int windowLayer)
        {
            return modal switch
            {
                (byte)EUIModal.Modal => true,
                (byte)EUIModal.NonModal => false,
                _ => windowLayer == (int)EUILayer.UI || windowLayer == (int)EUILayer.Popup
                    || windowLayer == (int)EUILayer.System,
            };
        }

        /// <summary>
        /// 按窗口类型取登记描述符。
        /// </summary>
        /// <param name="windowType">窗口类。</param>
        /// <param name="descriptor">登记的元数据描述符；未登记为默认值。</param>
        /// <returns>已登记时为真。</returns>
        public static bool TryGetDescriptor(Type windowType, out UIWindowDescriptor descriptor)
        {
            if (windowType != null && s_Entries.TryGetValue(windowType, out var entry))
            {
                descriptor = entry.Descriptor;
                return true;
            }

            descriptor = default;
            return false;
        }

        /// <summary>
        /// 清空登记、编号与代次表，仅供测试隔离使用。
        /// </summary>
        public static void ResetForTests()
        {
            s_Entries.Clear();
            s_Generations.Clear();
            s_NextWindowId = 0;
        }

        /// <summary>
        /// 取窗口类型的下一个生命周期代次；首次为 1。
        /// </summary>
        /// <param name="windowType">窗口类。</param>
        /// <returns>递增后的代次。</returns>
        private static ushort NextGeneration(Type windowType)
        {
            if (!s_Generations.TryGetValue(windowType, out var generation))
            {
                generation = 0;
            }

            generation++;
            s_Generations[windowType] = generation;
            return generation;
        }

        /// <summary>
        /// 登记条目：描述符与工厂成对，开窗一次查表全取。
        /// </summary>
        private readonly struct UIWindowRegistryEntry
        {
            /// <summary>注册期解析好的元数据描述符。</summary>
            public readonly UIWindowDescriptor Descriptor;

            /// <summary>窗口工厂（编译期生成的无参构造委托）。</summary>
            public readonly Func<UIWindow> Factory;

            /// <summary>
            /// 构造一条登记。
            /// </summary>
            /// <param name="descriptor">元数据描述符。</param>
            /// <param name="factory">窗口工厂。</param>
            public UIWindowRegistryEntry(UIWindowDescriptor descriptor, Func<UIWindow> factory)
            {
                Descriptor = descriptor;
                Factory = factory;
            }
        }
    }
}
