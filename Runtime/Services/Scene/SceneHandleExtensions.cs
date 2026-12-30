using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Scene
{
    /// <summary>
    /// <see cref="SceneHandle"/> 场景句柄扩展（YooAsset 风格能力面，纯值句柄经 <see cref="GameApp.TryGet{T}(out T)"/> 解析当前世界）。
    /// </summary>
    /// <remarks>
    /// 加载一经发起不可中止，故不提供 Cancel；<c>Release</c> 仅回收引用计数，<c>WaitAsync</c> 的令牌仅取消等待。
    /// 服务未就绪或世界关停时读操作返回默认值、写操作空操作，不抛 <see cref="InvalidOperationException"/>。
    /// </remarks>
    public static class SceneHandleExtensions
    {
        /// <summary>句柄是否已结束（服务未就绪或句柄失效按已结束处理）。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsDone(this SceneHandle handle) =>
            !GameApp.TryGet<ISceneService>(out ISceneService scene) ||
            !scene.TryGetSceneState(handle, out var state) || state.IsDone;

        /// <summary>加载进度（0..1；卸载在途时报告卸载进度，服务未就绪返回 0）。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Progress(this SceneHandle handle) =>
            GameApp.TryGet<ISceneService>(out ISceneService scene) &&
            scene.TryGetSceneState(handle, out var state)
                ? (state.UnloadOperation != null ? state.UnloadOperation.Progress : state.Progress)
                : 0f;

        /// <summary>加载错误（成功或句柄失效时为 <c>null</c>）。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string Error(this SceneHandle handle) =>
            GameApp.TryGet<ISceneService>(out ISceneService scene) &&
            scene.TryGetSceneState(handle, out var state)
                ? state.Error
                : null;

        /// <summary>归一化场景短名（加载完成前为空串）。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string SceneName(this SceneHandle handle) =>
            GameApp.TryGet<ISceneService>(out ISceneService scene) &&
            scene.TryGetSceneState(handle, out var state)
                ? state.SceneName
                : string.Empty;

        /// <summary>场景资源定位地址。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string Location(this SceneHandle handle) =>
            GameApp.TryGet<ISceneService>(out ISceneService scene) &&
            scene.TryGetSceneState(handle, out var state)
                ? state.Location
                : string.Empty;

        /// <summary>加载完成的 Unity 场景对象（未完成或失效返回默认值）。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UnityEngine.SceneManagement.Scene SceneObject(this SceneHandle handle) =>
            GameApp.TryGet<ISceneService>(out ISceneService scene) &&
            scene.TryGetSceneState(handle, out var state)
                ? state.SceneObject
                : default;

        /// <summary>激活场景（仅 Loaded 项生效）。</summary>
        public static bool ActivateScene(this SceneHandle handle) =>
            handle.IsValid && GameApp.TryGet<ISceneService>(out ISceneService scene) && scene.ActivateScene(handle);

        /// <summary>取消挂起，允许场景继续加载并激活（仅 Loading 项生效）。</summary>
        public static bool UnSuspend(this SceneHandle handle) =>
            handle.IsValid && GameApp.TryGet<ISceneService>(out ISceneService scene) && scene.UnSuspend(handle);

        /// <summary>异步卸载子场景；失败返回 <c>false</c> 并保留登记供重试。</summary>
        public static UniTask<bool> UnloadAsync(this SceneHandle handle, Action<float> progressCallBack = null) =>
            handle.IsValid && GameApp.TryGet<ISceneService>(out ISceneService scene)
                ? scene.UnloadAsync(handle, progressCallBack)
                : UniTask.FromResult(false);

        /// <summary>卸载子场景（回调式）；无效请求不发起亦不回调。</summary>
        public static void Unload(this SceneHandle handle, Action<bool> callBack = null, Action<float> progressCallBack = null)
        {
            if (handle.IsValid && GameApp.TryGet<ISceneService>(out ISceneService scene))
            {
                scene.Unload(handle, callBack, progressCallBack);
            }
        }

        /// <summary>
        /// 仅回收底层资源引用计数，不中止加载（挂起中的加载仍须经 <see cref="UnSuspend"/> 收尾）。
        /// </summary>
        public static void Release(this SceneHandle handle)
        {
            if (!handle.IsValid || !GameApp.TryGet<ISceneService>(out ISceneService scene) ||
                !scene.TryGetSceneState(handle, out var state) || !state.IsLoaded)
            {
                return;
            }

            state.AssetHandle?.Release();
        }

        /// <summary>
        /// 等待场景加载完成；取消令牌仅取消等待，不中止底层加载（服务未就绪返回已完成任务）。
        /// </summary>
        public static UniTask WaitAsync(this SceneHandle handle, CancellationToken cancellationToken = default)
        {
            if (!GameApp.TryGet<ISceneService>(out ISceneService scene))
            {
                return UniTask.CompletedTask;
            }

            if (!scene.TryGetSceneState(handle, out _))
            {
                return UniTask.CompletedTask;
            }

            // 状态经元组传入 + 静态谓词：整个 await 期间每帧求值，不留闭包分配。
            return UniTask.WaitUntil((service: scene, token: handle), static s =>
                !s.service.TryGetSceneState(s.token, out var state) || state.IsDone,
                cancellationToken: cancellationToken);
        }
    }
}
