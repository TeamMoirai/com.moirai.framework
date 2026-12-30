using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos
{
    /// <summary>
    /// 泛型 App 服务缓存：静态门面热路径的读取面。
    /// </summary>
    /// <remarks>
    /// 缓存不是事实源：默认世界引用 + <see cref="ServiceWorld.AppBindingVersion"/> 共同决定有效性，App 绑定增/删后自动重绑定。 <br />
    /// 热路径只做静态字段读取、引用比较与整数比较——不查字典、不分配；绑定未变时未注册的服务也命中缓存（null 即未注册）。 <br />
    /// 只负责读不负责装配：缓存落空后是否懒装配由门面生成的冷路径决定；世界不存在时返回 null，由冷路径判红，不静默。 <br />
    /// 线程口径：仅主线程读写；public 读/失效面供 <c>ProviderHandlerHost</c> 生成代码调用（宿主程序集无框架 IVT，生成文本直呼本类）， <br />
    /// 业务代码不得直接访问——门面 API 是唯一公共服务入口。
    /// </remarks>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class AppServiceCache<T> where T : class
    {
        private static ServiceWorld s_World;
        private static int s_Version = -1;
        private static T s_Service;

        /// <summary>
        /// 读取缓存的 App 服务；绑定失效或世界重建时重绑定。
        /// </summary>
        /// <remarks>定点失效哨兵：处理器直驱销毁（容器绑定未变）后维持空读数，不把已销毁实例重新投影回读面。</remarks>
        /// <returns>当前绑定的 App 服务实例；未注册、已定点失效或世界不存在返回 null。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T GetOrNull()
        {
            GameServices.EnsureMainThread();
            var world = GameServices.GetDefaultWorldOrNull();
            var cachedWorld = s_World;
            var cachedVersion = s_Version;

            if (ReferenceEquals(cachedWorld, world) && world != null)
            {
                if (cachedVersion == world.AppBindingVersion)
                {
                    return s_Service;
                }

                // 定点失效哨兵（负数编码：-(绑定版本 + 2)）：绑定版本未变前维持「已失效」空读数，不回查容器；
                // 任何真实绑定变化（注册/注销）都会递增版本、绕过哨兵走重绑定。
                if (cachedVersion < -1 && -cachedVersion - 2 == world.AppBindingVersion)
                {
                    return null;
                }
            }

            return Rebind(world);
        }

        /// <summary>
        /// 定点失效：仅当缓存仍持该实例时进入哨兵态（处理器关停后门面必须降级，不得把已销毁实例重新投影回读面）。
        /// </summary>
        /// <param name="handler">要失效的实例。</param>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static void InvalidateIf(T handler)
        {
            if (ReferenceEquals(s_Service, handler))
            {
                s_Service = null;
                var world = s_World;
                s_Version = world != null ? -2 - world.AppBindingVersion : -1;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static T Rebind(ServiceWorld world)
        {
            GameServices.EnsureMainThread();
            s_World = world;
            s_Service = null;
            s_Version = -1;
            if (world == null) return null;

            // 关闭中：读面降级为未绑定（旧清槽语义），且不落缓存——世界重建后自然重绑。
            if (world.IsShuttingDown) return null;

            // 只按绑定查，不按世界初始化状态设闸；
            // 未注册同样记下版本：后续读取直接命中缓存，不再查字典，直到 App 绑定变化。
            world.TryGetApp(out T service);
            s_Service = service;
            s_Version = world.AppBindingVersion;
            return service;
        }
    }
}
