using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.Tests.PlayMode.Runtime
{
    /// <summary>
    /// UI 根绑定的播放态生命周期：登记即持久化与销毁后清登记。
    /// </summary>
    /// <remarks>
    /// 三档解析的静态判据在 L1 的 <c>UIRootBindingTests</c>；本档只留必须播放态才成立的两格——
    /// <c>DontDestroyOnLoad</c> 在编辑模式抛异常，失效登记后的自愈要等 <c>Destroy</c> 走完一帧。
    /// </remarks>
    public sealed class UIRootBindingPersistenceTests
    {
        [SetUp]
        public void SetUp()
        {
            UIRootBinding.Internal_ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            UIRootBinding.Internal_ResetForTests();
        }

        /// <summary>
        /// 播放态登记_根物体转入DontDestroyOnLoad
        /// </summary>
        [UnityTest]
        public IEnumerator PlayModeRegistration_MovesRootToDontDestroyOnLoad()
        {
            var root = new GameObject("PersistenceRoot");
            root.AddComponent<UIRootBinding>();
            yield return null;

            try
            {
                Assert.AreEqual("DontDestroyOnLoad", root.scene.name,
                    "UI 根须跨场景存活，否则其下宿主与安全区随场景卸载一起销毁。");
                Assert.AreSame(root.transform, UIRootBinding.TryResolve());
            }
            finally
            {
                UObject.Destroy(root);
            }

            yield return null;
        }

        /// <summary>
        /// 播放态登记根销毁_解析自愈_落到同名场景根
        /// </summary>
        [UnityTest]
        public IEnumerator PlayModeRootDestroyed_ResolveHealsToNamedSceneRoot()
        {
            var namedRoot = new GameObject(UIRootBinding.DEFAULT_ROOT_NAME);
            var boundRoot = new GameObject("DyingPlayRoot");
            boundRoot.AddComponent<UIRootBinding>();
            Assert.AreSame(boundRoot.transform, UIRootBinding.TryResolve());

            UObject.Destroy(boundRoot);
            yield return null;

            Assert.AreSame(namedRoot.transform, UIRootBinding.TryResolve(),
                "已登记根销毁后解析必须自愈到下一档，不能停在失效登记上。");
            UObject.Destroy(namedRoot);
        }
    }
}
