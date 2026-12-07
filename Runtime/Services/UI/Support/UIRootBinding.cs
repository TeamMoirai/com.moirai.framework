using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI
{
    /// <summary>
    /// UI 根绑定：挂在充当 UI 根的物体上，声明各 UI 后端往这里编组；跨场景存活，无必填配置。
    /// </summary>
    /// <remarks>
    /// 解析三档：已登记绑定优先，其次按 <see cref="DEFAULT_ROOT_NAME"/> 认领已加载场景的根物体，最后由调用方新建兜底。<br />
    /// 单例为手写登记（不取用 <c>SingletonMono</c>）：胜出者整物体持久化，没有持久化开关可配错。<br />
    /// 先到先得：第二个根只报警不认领——宿主视图靠显式销毁摘账，销毁活根会在账本里留死引用。<br />
    /// 按名档与就地补挂只在播放态生效：编辑模式不向场景写入物体，也不把场景同名物体当运行期依赖（与 <c>SingletonMono</c> 同口径）。<br />
    /// 编辑模式不执行 <c>Awake</c> 且拒绝持久化：代码装配与用例走 <see cref="Internal_Bind"/>。<br />
    /// 全部入口限主线程（创建物体与遍历场景）。
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)]
    public sealed class UIRootBinding : MonoBehaviour
    {
        /// <summary>第二档按名认领的场景根物体名称</summary>
        public const string DEFAULT_ROOT_NAME = "UIRoot";

        /// <summary>当前登记的 UI 根绑定；无登记为 <c>null</c></summary>
        private static UIRootBinding s_Instance;

        /// <summary>场景根遍历的复用缓冲，避免解析路径上的分配</summary>
        private static readonly List<GameObject> s_RootBuffer = new List<GameObject>(16);

        /// <summary>
        /// 解析当前 UI 根：已登记绑定优先，播放态下再按名认领已加载场景的根物体。
        /// </summary>
        /// <returns>UI 根变换；未命中为 <c>null</c>。不创建物体，也不改写场景。</returns>
        public static Transform TryResolve()
        {
            var instance = s_Instance;
            if (instance != null)
            {
                return instance.transform;
            }

            return Application.isPlaying ? FindNamedRoot(DEFAULT_ROOT_NAME, out _) : null;
        }

        /// <summary>
        /// 解析当前 UI 根，三档全空时新建：按名认领到的根就地补挂本组件，此后走第一档。
        /// </summary>
        /// <returns>UI 根变换；不为 <c>null</c>。</returns>
        public static Transform ResolveOrCreate()
        {
            return Internal_ResolveOrCreate(DEFAULT_ROOT_NAME);
        }

        /// <summary>
        /// 在当前解析出的 UI 根及其子级中查找组件。
        /// </summary>
        /// <typeparam name="T">要查找的组件类型。</typeparam>
        /// <param name="includeInactive">是否包含未激活的子物体。</param>
        /// <returns>命中的组件；无根或未命中为 <c>null</c>。</returns>
        public static T FindInRoot<T>(bool includeInactive = true) where T : Component
        {
            var root = TryResolve();
            return root != null ? root.GetComponentInChildren<T>(includeInactive) : null;
        }

        /// <summary>
        /// 登记本物体为当前 UI 根（供宿主代码装配与用例夹具：编辑模式不执行 <c>Awake</c>）。
        /// </summary>
        internal void Internal_Bind()
        {
            if (s_Instance == this)
            {
                return;
            }

            var incumbent = s_Instance;
            if (incumbent != null)
            {
                LogUtility.Warning("UIROOT: 已登记 UI 根 '{0}'，物体 '{1}' 未被认领。", incumbent.name, name);
                return;
            }

            s_Instance = this;
            if (Application.isPlaying)
            {
                UObject.DontDestroyOnLoad(gameObject);
            }
        }

        /// <summary>
        /// 按指定根名走完整三档解析（供宿主代码与用例复验兜底档；按名档只在播放态参与）。
        /// </summary>
        /// <param name="rootName">按名认领与自建兜底使用的根物体名称。</param>
        /// <returns>UI 根变换；不为 <c>null</c>。</returns>
        internal static Transform Internal_ResolveOrCreate(string rootName)
        {
            var instance = s_Instance;
            if (instance != null)
            {
                return instance.transform;
            }

            var inactiveMatch = false;
            if (Application.isPlaying)
            {
                var named = FindNamedRoot(rootName, out inactiveMatch);
                if (named != null)
                {
                    ReportResolution(true, inactiveMatch, rootName);
                    return named;
                }
            }

            var created = new GameObject(rootName);
            var binding = created.AddComponent<UIRootBinding>();
            binding.Internal_Bind();
            ReportResolution(false, inactiveMatch, rootName);
            return binding.transform;
        }

        /// <summary>
        /// 按指定名称认领已加载场景的根物体，就地补挂本组件并登记（此后走第一档）。
        /// </summary>
        /// <param name="rootName">要认领的根物体名称。</param>
        /// <param name="inactiveMatch">是否存在同名但未激活的场景根（不算命中）。</param>
        /// <returns>认领并登记后的根变换；未命中为 <c>null</c>。</returns>
        internal static Transform Internal_AdoptNamedRoot(string rootName, out bool inactiveMatch)
        {
            var named = FindNamedRoot(rootName, out inactiveMatch);
            if (named == null)
            {
                return null;
            }

            var binding = named.GetComponent<UIRootBinding>();
            if (binding == null)
            {
                binding = named.gameObject.AddComponent<UIRootBinding>();
            }

            binding.Internal_Bind();
            return binding.transform;
        }

        /// <summary>
        /// 清空手写登记静态，回到干净域状态（供用例与播放会话起始复用）。
        /// </summary>
        internal static void Internal_ResetForTests()
        {
            s_Instance = null;
            s_RootBuffer.Clear();
        }

        /// <summary>
        /// 播放会话起始清残留：关闭 Domain Reload 的工作流下静态不会随域复位。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsOnPlay()
        {
            Internal_ResetForTests();
        }

        private void Awake()
        {
            Internal_Bind();
        }

        private void OnDestroy()
        {
            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }

        /// <summary>
        /// 按指定名称认领已加载场景的根物体。
        /// </summary>
        /// <param name="rootName">要认领的根物体名称。</param>
        /// <param name="foundInactive">是否存在同名但未激活的场景根（不算命中，仅供调用方报警）。</param>
        /// <returns>命中的根物体变换；未命中为 <c>null</c>。</returns>
        private static Transform FindNamedRoot(string rootName, out bool foundInactive)
        {
            foundInactive = false;
            Transform resolved = null;
            for (var i = 0; i < SceneManager.sceneCount && resolved == null; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    continue;
                }

                s_RootBuffer.Clear();
                scene.GetRootGameObjects(s_RootBuffer);
                for (var j = 0; j < s_RootBuffer.Count; j++)
                {
                    var candidate = s_RootBuffer[j];
                    if (candidate == null || candidate.name != rootName)
                    {
                        continue;
                    }

                    if (candidate.activeInHierarchy)
                    {
                        resolved = candidate.transform;
                        break;
                    }

                    foundInactive = true;
                }
            }

            s_RootBuffer.Clear();
            return resolved;
        }

        /// <summary>
        /// 记录本次兜底解析的落点，只报运行期实际命中的档位落空，不把未验证的成因写进文案。
        /// </summary>
        /// <param name="adoptedByName">是否按名认领到既有场景根。</param>
        /// <param name="inactiveMatch">是否存在未激活的同名场景根。</param>
        /// <param name="rootName">本次解析使用的根物体名称。</param>
        private static void ReportResolution(bool adoptedByName, bool inactiveMatch, string rootName)
        {
            if (adoptedByName)
            {
                if (inactiveMatch)
                {
                    LogUtility.Warning("UIROOT: 场景存在未激活的 '{0}'，已改认领激活的同名根。", rootName);
                }

                return;
            }

            if (inactiveMatch)
            {
                LogUtility.Warning("UIROOT: 场景的 '{0}' 未激活，未认领；已自建 UI 根。", rootName);
                return;
            }

            LogUtility.Warning("UIROOT: 场景未挂 {0} 也无同名根 '{1}'，已自建 UI 根。",
                nameof(UIRootBinding), rootName);
        }
    }
}
