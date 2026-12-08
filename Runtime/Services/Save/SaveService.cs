using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Debugger;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档服务外观（Facade）：统一的静态存档访问入口。
    /// </summary>
    /// <remarks>
    /// 存档为「单文件多数据块」容器：块级 API（<c>SaveBlockAsync</c>/<c>LoadBlockAsync</c>/…）为主体， <br />
    /// 便捷单对象 API（<c>SaveAsync</c>/<c>LoadAsync</c>/…）映射到保留块 <see cref="MAIN_BLOCK_KEY"/>。 <br />
    /// 序列化后端（JSON/MessagePack/MemoryPack/protobuf-net）与存储管线（明文/AES 加密）两轴可插拔，经 <see cref="SaveServiceSettings"/> 配置。 <br />
    /// 懒装配经 <c>GetHandlerFromSettings</c> 解析，settings 未配置则回退 <see cref="CreateDefaultHandler"/>； <br />
    /// <see cref="Handler"/> 由 <c>ProviderHandlerHostGenerator</c> 源生成器生成（线程安全懒加载）。
    /// </remarks>
    /// <example>
    /// <code lang="csharp">
    /// await SaveService.SaveAsync(save, "slot1");
    /// MySave restored = await SaveService.LoadAsync&lt;MySave&gt;("slot1");
    /// </code>
    /// </example>
    [ProviderHandlerHost(typeof(ISaveService), typeof(PlainSaveBackend))]
    public static partial class SaveService
    {
        /// <summary>便捷单对象 API 读写的保留数据块键。</summary>
        public const string MAIN_BLOCK_KEY = SaveServiceDefaults.MAIN_BLOCK_KEY;

        #region 生命周期 [LIFECYCLE]

        /// <summary>
        /// 从 <see cref="SaveServiceSettings"/> 解析存档处理器。
        /// </summary>
        /// <remarks>
        /// 由生成的懒装配链调用（预热在入图期、懒加载在世界就绪后）；解析出的实例经容器登记契约绑定。
        /// </remarks>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static ISaveService GetHandlerFromSettings()
        {
            return SaveServiceSettings.SaveBackend;
        }

        /// <summary>同步镜像读告警去重标志（会话级——一次告警足够让调用方改用异步裁决读）。</summary>
        private static bool s_WarnedSyncMirrorRead;

#if UNITY_EDITOR
        /// <summary>
        /// 重置静态状态：兼容关闭 Domain Reload 的编辑器工作流（进入 Play 时清空上一会话残留）。
        /// </summary>
        /// <remarks>
        /// 告警去重位归零；订阅生命周期自负盈亏，关闭域重载时上一会话的订阅者不得跨会话残留重复收报。
        /// </remarks>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_WarnedSyncMirrorRead = false;
        }
#endif

        /// <summary>
        /// 门面可选能力协商（编译期化）：核心契约（<see cref="ISaveBackend"/>）由接入方实现时编译期强制；
        /// 可选能力（<see cref="ISaveBackendScreenshotCapability"/> / <see cref="ISaveBackendSyncBlockWriteCapability"/>）
        /// 经本口运行期协商：读路径与非关键 sidecar 缺失按未就绪同款降级（会话级告警 + 跳过），写路径走 <c>RequireCapability</c> fail-fast。
        /// </summary>
        /// <typeparam name="THandler"></typeparam>
        /// <typeparam name="TCapability">能力契约类型（internal 接口）。</typeparam>
        /// <param name="handler">契约处理器。</param>
        /// <param name="capability">能力视图；协商失败为 null。</param>
        /// <returns>能力可用返回 <c>true</c>。</returns>
        internal static bool TryGetCapability<THandler, TCapability>(THandler handler, out TCapability capability)
            where THandler : class
            where TCapability : class
        {
            capability = handler as TCapability;
            return capability != null;
        }

        /// <summary>
        /// 写路径能力协商（require 语义）：后端未声明该能力时 fail-fast 并给出接入指引——写不得静默丢档。
        /// </summary>
        /// <typeparam name="TCapability">能力契约类型（internal 接口）。</typeparam>
        /// <param name="apiName">调用点 API 名（进入错误消息定位）。</param>
        /// <returns>能力视图。</returns>
        private static TCapability RequireCapability<TCapability>(string apiName)
            where TCapability : class
        {
            ISaveService handler = RequireHandler();
            return handler as TCapability ?? throw new GameException(StringUtility.Format(
                "SaveService.{0}: 后端 '{1}' 未实现 {2} 能力契约（门面内部能力）。内建路径：派生 SaveBackend；框架友元程序集可直接实现该 internal 契约。",
                apiName, handler.GetType().FullName, typeof(TCapability).Name));
        }

        /// <summary>
        /// 门面能力协商（peek 语义）：能力缺失时返回 null，由调用点走未就绪同款降级（读路径静默丢档不可接受度低于写路径）。
        /// </summary>
        /// <param name="handler">已就绪的契约处理器。</param>
        /// <returns>能力视图；协商失败为 null。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ISaveBackend PeekBackend(ISaveService handler) => handler as ISaveBackend;

        /// <summary>能力缺失降级会话级一次性告警去重标志（与镜像读告警同款去重纪律）。</summary>
        private static bool s_WarnedCapabilityMissing;

        /// <summary>
        /// peek 站点能力缺失时发出会话级一次性告警（降级语义等价于处理器未就绪）。
        /// </summary>
        private static void WarnCapabilityMissingOnce(string apiName)
        {
            if (s_WarnedCapabilityMissing)
            {
                return;
            }

            s_WarnedCapabilityMissing = true;
            LogUtility.Warning("[SaveService] {0}: handler does not implement ISaveBackend capability contract — degraded like an unready handler. Derive SaveBackend or implement the internal capability contract.", apiName);
        }

        /// <summary>
        /// 存储后端同步读非权威（云镜像）时对同步裸名读 API 发出会话级一次性告警。
        /// </summary>
        /// <remarks>
        /// 同步读 API 返回本地镜像，可能滞后于远端；远端内容须经异步 API 族裁决获取。
        /// </remarks>
        private static void WarnSyncMirrorReadOnce()
        {
            if (s_WarnedSyncMirrorRead || Internal_PeekHandler() == null)
            {
                return;
            }

            SaveStorageBackend storage = PeekBackend(Internal_PeekHandler())?.StorageBackend;
            if (storage == null || storage.Capabilities.SyncReadsAuthoritative)
            {
                return;
            }

            s_WarnedSyncMirrorRead = true;
            LogUtility.Warning("[SaveService] Sync read APIs return the local mirror only (SyncReadsAuthoritative=false) — remote/cloud content requires the async API family.");
        }


        /// <summary>
        /// 初始化存档服务。由容器在构建期调用。
        /// </summary>
        /// <remarks>
        /// 调用时触发 <see cref="Handler"/> 懒加载并完成赋值。
        /// </remarks>
        /// <summary>
        /// 容器编排（后端 OnInit 经 Manager 钩子调用）：注册调试面板。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void OnHandlerInitialized(IDebuggerService debugger)
        {
            debugger.RegisterDebuggerWindow("Profiler/Save", new SaveServiceDebuggerWindow());
        }

        /// <summary>
        /// 容器收尾（后端 OnShutdown 经 Manager 钩子调用）：注销调试面板。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void OnHandlerShuttingDown(IDebuggerService debugger)
        {
            debugger?.UnregisterDebuggerWindow("Profiler/Save");
        }

        #endregion

        #region 块级读写 [BLOCK SAVE / LOAD]

        /// <summary>
        /// 将数据块异步写入存档文件（读-改-写合并进既有块集合）。
        /// </summary>
        /// <remarks>
        /// 同文件写路径串行排队，落盘为原子替换；失败或处理器未就绪时抛 <see cref="GameException"/>（不静默丢档）。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="data">存档数据对象。</param>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="key">数据块键（保留前缀 <c>__</c> 不可用）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>写入完成的异步任务。</returns>
        public static async UniTask SaveBlockAsync<T>(T data, string fileName, string key, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
        {
            ushort backend = ResolveBackend<T>();
            await RequireHandler().SaveBlockAsync(data, fileName, key, folderName, backend, ResolveDataVersion<T>(), cancellationToken);
            await CaptureScreenshotOnSaveIfEnabledAsync(fileName, folderName, key);
        }

        /// <summary>
        /// 从存档文件异步加载指定数据块。
        /// </summary>
        /// <remarks>
        /// 文件/块不存在或加载失败（损坏/解密失败/反序列化失败，均记错误日志）返回 <c>default</c>；需要错误判别时改用 <see cref="TryLoadBlockAsync{T}"/>。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="key">数据块键。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>反序列化后的块数据；失败返回默认值。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<T> LoadBlockAsync<T>(string fileName, string key, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            Internal_PeekHandler()?.LoadBlockAsync<T>(fileName, key, folderName, cancellationToken) ?? UniTask.FromResult<T>(default);

        /// <summary>
        /// 从存档文件异步加载指定数据块，返回带错误类别的结果。
        /// </summary>
        /// <remarks>
        /// 处理器未就绪时降级为 <see cref="SaveError.HandlerNotReady"/> 失败结果。 <br />
        /// 块缺失细分：目标块损坏返回 <see cref="SaveError.Corrupted"/>（不影响其余健康块），确无该块才返回 <see cref="SaveError.FileNotFound"/>。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="key">数据块键。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>加载结果（区分无档/无块/损坏/解密失败等错误类别）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<SaveResult<T>> TryLoadBlockAsync<T>(string fileName, string key, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            Internal_PeekHandler()?.TryLoadBlockAsync<T>(fileName, key, folderName, cancellationToken) ?? UniTask.FromResult(SaveResult<T>.Failure(SaveError.HandlerNotReady));

        /// <summary>
        /// 将数据块同步写入存档文件（在调用线程执行完整管线，阻塞至完成）。
        /// </summary>
        /// <remarks>
        /// 仅限主线程调用；处理器未就绪时抛 <see cref="GameException"/>。适用于退出前落盘等必须同步完成的场景，大数据量请用 <see cref="SaveBlockAsync{T}"/>。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="data">存档数据对象。</param>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="key">数据块键（保留前缀 <c>__</c> 不可用）。</param>
        /// <param name="folderName">文件夹名称。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SaveBlock<T>(T data, string fileName, string key, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
        {
            RequireCapability<ISaveBackendSyncBlockWriteCapability>(nameof(SaveBlock))
                .SaveBlock(data, fileName, key, folderName, ResolveBackend<T>(), ResolveDataVersion<T>());
        }

        /// <summary>
        /// 从存档文件同步加载指定数据块（在调用线程执行，阻塞至完成）。
        /// </summary>
        /// <remarks>
        /// 仅限主线程调用；文件/块不存在或加载失败（均记错误日志）、处理器未就绪均返回 <c>default</c>。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="key">数据块键。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>反序列化后的块数据；失败返回默认值。</returns>
        public static T LoadBlock<T>(string fileName, string key, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
        {
            WarnSyncMirrorReadOnce();
            return Internal_PeekHandler() != null ? Internal_PeekHandler().LoadBlock<T>(fileName, key, folderName) : default;
        }

        /// <summary>
        /// 从存档文件同步加载指定数据块，返回带错误类别的结果（在调用线程执行，阻塞至完成）。
        /// </summary>
        /// <remarks>
        /// 仅限主线程调用；处理器未就绪时降级为 <see cref="SaveError.HandlerNotReady"/> 失败结果。 <br />
        /// 块缺失细分：目标块损坏返回 <see cref="SaveError.Corrupted"/>（不影响其余健康块），确无该块才返回 <see cref="SaveError.FileNotFound"/>。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="key">数据块键。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>加载结果（区分无档/无块/损坏/解密失败等错误类别）。</returns>
        public static SaveResult<T> TryLoadBlock<T>(string fileName, string key, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
        {
            WarnSyncMirrorReadOnce();
            return Internal_PeekHandler()?.TryLoadBlock<T>(fileName, key, folderName) ?? SaveResult<T>.Failure(SaveError.HandlerNotReady);
        }

        /// <summary>
        /// 异步删除存档文件中的指定数据块（删除最后一个块时整档移除）。
        /// </summary>
        /// <remarks>
        /// IO 在工作线程执行；失败抛 <see cref="GameException"/>，处理器未就绪时静默降级为空任务。
        /// </remarks>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="key">数据块键。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>删除完成的异步任务。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask DeleteBlockAsync(string fileName, string key, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            Internal_PeekHandler()?.DeleteBlockAsync(fileName, key, folderName, cancellationToken) ?? UniTask.CompletedTask;

        /// <summary>
        /// 从存档文件中删除指定数据块（在调用线程执行，阻塞直至完成；处理器未就绪时静默降级为空操作）。
        /// </summary>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="key">数据块键。</param>
        /// <param name="folderName">文件夹名称。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void DeleteBlock(string fileName, string key, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            Internal_PeekHandler()?.DeleteBlock(fileName, key, folderName);

        /// <summary>
        /// 同步枚举存档文件内的全部数据块（含保留块）。
        /// </summary>
        /// <remarks>
        /// 加密处理器下需解密整档。坏块同样列入清单：<see cref="SaveBlockInfo.Error"/> 非 <see cref="SaveError.None"/> 即坏块，
        /// 其框架字段仅在 <see cref="SaveBlockInfo.HasMetadata"/> 为 <c>true</c> 时可信。
        /// </remarks>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>块元信息数组（健康块在前、坏块在后）；整档缺档/损坏/处理器未就绪时为空数组（损坏已记录错误日志）。</returns>
        public static SaveBlockInfo[] GetBlockInfos(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
        {
            WarnSyncMirrorReadOnce();
            return Internal_PeekHandler()?.GetBlockInfos(fileName, folderName) ?? Array.Empty<SaveBlockInfo>();
        }

        #endregion

        #region 便捷读写 [QUICK SAVE / LOAD]

        /// <summary>
        /// 将存档对象异步写入磁盘（映射到保留块 <see cref="MAIN_BLOCK_KEY"/>）。
        /// </summary>
        /// <remarks>
        /// IO 在工作线程执行；失败（含路径上下文）或处理器未就绪时抛 <see cref="GameException"/>。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="saveObject">存档对象。</param>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>写入完成的异步任务。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask SaveAsync<T>(T saveObject, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            SaveBlockAsync(saveObject, fileName, MAIN_BLOCK_KEY, folderName, cancellationToken);

        /// <summary>
        /// 从磁盘异步加载存档（映射到保留块 <see cref="MAIN_BLOCK_KEY"/>）。
        /// </summary>
        /// <remarks>
        /// IO 在工作线程执行；文件不存在或加载失败（损坏/解密失败/反序列化失败，均记错误日志）返回 <c>default</c>；需要错误判别时改用 <see cref="TryLoadAsync{T}"/>。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>反序列化后的存档对象；失败返回默认值。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<T> LoadAsync<T>(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            LoadBlockAsync<T>(fileName, MAIN_BLOCK_KEY, folderName, cancellationToken);

        /// <summary>
        /// 从磁盘异步加载存档，返回带错误类别的结果。
        /// </summary>
        /// <remarks>
        /// IO 在工作线程执行；处理器未就绪时降级为 <see cref="SaveError.HandlerNotReady"/> 失败结果。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>加载结果（区分无档/损坏/解密失败等错误类别）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<SaveResult<T>> TryLoadAsync<T>(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            TryLoadBlockAsync<T>(fileName, MAIN_BLOCK_KEY, folderName, cancellationToken);

        /// <summary>
        /// 将存档对象同步写入磁盘（映射到保留块 <see cref="MAIN_BLOCK_KEY"/>，在调用线程执行，阻塞至完成）。
        /// </summary>
        /// <remarks>
        /// 仅限主线程调用；适用于退出前落盘等必须同步完成的场景，大数据量请用 <see cref="SaveAsync{T}"/>。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="saveObject">存档对象。</param>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Save<T>(T saveObject, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            SaveBlock(saveObject, fileName, MAIN_BLOCK_KEY, folderName);

        /// <summary>
        /// 从磁盘同步加载存档（映射到保留块 <see cref="MAIN_BLOCK_KEY"/>，在调用线程执行，阻塞至完成）。
        /// </summary>
        /// <remarks>
        /// 仅限主线程调用；文件不存在或加载失败（均记错误日志）、处理器未就绪均返回 <c>default</c>。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>反序列化后的存档对象；失败返回默认值。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T Load<T>(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            LoadBlock<T>(fileName, MAIN_BLOCK_KEY, folderName);

        /// <summary>
        /// 从磁盘同步加载存档，返回带错误类别的结果（在调用线程执行，阻塞至完成）。
        /// </summary>
        /// <remarks>
        /// 仅限主线程调用；处理器未就绪时降级为 <see cref="SaveError.HandlerNotReady"/> 失败结果。
        /// </remarks>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>加载结果（区分无档/损坏/解密失败等错误类别）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static SaveResult<T> TryLoad<T>(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            TryLoadBlock<T>(fileName, MAIN_BLOCK_KEY, folderName);

        #endregion

        #region 组件存取 [COMPONENTS]

        /// <summary>
        /// 将全部已注册 <see cref="SaveComponent"/> 的勾选字段异步写入存档文件（每组件一个 KVT 块）。
        /// </summary>
        /// <remarks>
        /// 组件捕获在主线程、合并写回在工作线程；重复块键的组件记录告警并跳过。 <br />
        /// 实体管线管理的实体组件（<c>entity:</c> 前缀块键）跳过——经 <c>SaveEntitiesAsync</c> 持久化。 <br />
        /// 失败或处理器未就绪时抛 <see cref="GameException"/>（不静默丢档）。
        /// </remarks>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>写入完成的异步任务。</returns>
        public static async UniTask SaveComponentsAsync(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
        {
            ISaveBackend backend = RequireCapability<ISaveBackend>(nameof(SaveComponentsAsync));

            List<SaveBlockEntry> entries = CaptureComponentsToEntries(fileName, folderName);
            if (entries.Count == 0)
            {
                return;
            }

            SavePaths paths = SavePathResolver.ResolveSavePaths(fileName, folderName);
            await backend.UpsertRawBlocksAsync(paths, entries, cancellationToken);
            await CaptureScreenshotOnSaveIfEnabledAsync(fileName, folderName, null);
        }

        /// <summary>
        /// 从存档文件异步恢复全部已注册 <see cref="SaveComponent"/> 的勾选字段（读盘在工作线程，字段写回在主线程）。
        /// </summary>
        /// <remarks>
        /// 缺块组件保留当前值；KVT 损坏的组件记录错误日志并跳过，不阻断其它组件。 <br />
        /// 实体管线管理的实体组件（<c>entity:</c> 前缀块键）跳过——经 <c>RestoreEntitiesAsync</c> 恢复。
        /// </remarks>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>恢复完成的异步任务。</returns>
        public static async UniTask LoadComponentsAsync(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default)
        {
            if (Internal_PeekHandler() is null)
            {
                return;
            }

            SaveComponent[] components = SaveComponentRegistry.Snapshot();
            if (components.Length == 0)
            {
                return;
            }

            ISaveBackend backend = PeekBackend(Internal_PeekHandler());
            if (backend is null)
            {
                WarnCapabilityMissingOnce(nameof(LoadComponentsAsync));
                return;
            }

            SavePaths paths = SavePathResolver.ResolveSavePaths(fileName, folderName);
            Dictionary<string, byte[]> blocks = await backend.ReadRawBlocksAsync(paths, cancellationToken);

            // 读档续体经 RunOnThreadPool(configureAwait:false) 完成——可能停留在线程池；组件字段写回触及 Unity 对象，须先切回主线程
            if (!MainThreadDispatcher.IsMainThread)
            {
                await UniTask.SwitchToMainThread(cancellationToken);
            }

            // 主线程写回组件字段（blocks 已在工作线程解析完毕；ref struct 读取器不可进 async 上下文，故收敛到独立方法）
            RestoreComponentsOnMainThread(components, blocks, fileName, folderName);
        }

        /// <summary>
        /// 在主线程将块字节恢复到组件字段。
        /// </summary>
        /// <remarks>
        /// 非 async 方法（<c>SaveKeyValueReader</c> 为 ref struct）；按批触发 <see cref="SaveProgressEvent"/> 事件。
        /// </remarks>
        /// <param name="components">活跃组件快照。</param>
        /// <param name="blocks">块键 → 载荷字节。</param>
        /// <param name="fileName">存档文件名（进度事件参数）。</param>
        /// <param name="folderName">存档文件夹名称（进度事件参数）。</param>
        private static void RestoreComponentsOnMainThread(SaveComponent[] components, Dictionary<string, byte[]> blocks, string fileName, string folderName)
        {
            int total = components.Length;
            for (int i = 0; i < components.Length; i++)
            {
                SaveComponent component = components[i];
                // 实体块（entity: 前缀）由实体管线 RestoreEntitiesAsync 独占恢复——组件管线跳过
                if (component != null && !string.IsNullOrEmpty(component.ResolvedBlockKey) && !SaveEntityPersistence.IsEntityBlockKey(component.ResolvedBlockKey) && blocks.TryGetValue(component.ResolvedBlockKey, out byte[] bytes))
                {
                    try
                    {
                        var reader = new SaveKeyValueReader(bytes);
                        component.Restore(ref reader);
                    }
                    catch (SaveKvFormatException exception)
                    {
                        LogUtility.Error("[SaveService] Component restore failed, key: {0}, message: {1}.", component.ResolvedBlockKey, exception.Message);
                    }
                }

                int completed = i + 1;
                if (ShouldReportProgress(completed, total))
                {
                    RaiseLoadProgress(fileName, folderName, completed, total);
                }
            }
        }

        /// <summary>
        /// 捕获全部活跃组件为块条目（主线程；重复块键记录告警并跳过；按批触发 <see cref="SaveProgressEvent"/> 事件）。
        /// </summary>
        /// <param name="fileName">存档文件名（进度事件参数）。</param>
        /// <param name="folderName">存档文件夹名称（进度事件参数）。</param>
        /// <returns>块条目列表（可能为空）。</returns>
        private static List<SaveBlockEntry> CaptureComponentsToEntries(string fileName, string folderName)
        {
            SaveComponent[] components = SaveComponentRegistry.Snapshot();
            var entries = new List<SaveBlockEntry>(components.Length);
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            int total = components.Length;
            for (int i = 0; i < components.Length; i++)
            {
                SaveComponent component = components[i];
                if (component != null)
                {
                    string blockKey = component.ResolvedBlockKey;
                    if (string.IsNullOrEmpty(blockKey))
                    {
                        LogUtility.Warning("[SaveService] SaveComponent '{0}' is not activated (block key unresolved), skipped.", component.name);
                    }
                    else if (SaveEntityPersistence.IsEntityBlockKey(blockKey))
                    {
                        // 实体块由实体管线 SaveEntitiesAsync 独占捕获——组件管线跳过
                    }
                    else if (!seenKeys.Add(blockKey))
                    {
                        LogUtility.Warning("[SaveService] Duplicate component block key '{0}' on '{1}', skipped.", blockKey, component.name);
                    }
                    else
                    {
                        var writer = new SaveKeyValueWriter(256);
                        component.Capture(ref writer);
                        entries.Add(new SaveBlockEntry(blockKey, 1, SaveBackendIds.KEY_VALUE, writer.ToArray()));
                    }
                }

                int completed = i + 1;
                if (ShouldReportProgress(completed, total))
                {
                    RaiseSaveProgress(fileName, folderName, completed, total);
                }
            }

            return entries;
        }

        #endregion

        #region 槽位元数据 [METADATA]

        /// <summary>
        /// 将槽位元数据异步写入存档文件（保留块 <c>__meta</c>，JSON 后端）。
        /// </summary>
        /// <remarks>
        /// 失败或处理器未就绪时抛 <see cref="GameException"/>（不静默丢档）。
        /// </remarks>
        /// <param name="metadata">槽位元数据。</param>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>写入完成的异步任务。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask SaveMetadataAsync(SaveMetadata metadata, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            RequireHandler().SaveBlockAsync(metadata, fileName, SaveServiceDefaults.META_BLOCK_KEY, folderName, SaveBackendIds.JSON, 1, cancellationToken);

        /// <summary>
        /// 从存档文件异步读取槽位元数据（保留块 <c>__meta</c>）。
        /// </summary>
        /// <remarks>
        /// 元数据缺失返回 <see cref="SaveError.FileNotFound"/>（既有存档可无元数据块）；处理器未就绪时降级为 <see cref="SaveError.HandlerNotReady"/>。
        /// </remarks>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>元数据加载结果。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<SaveResult<SaveMetadata>> TryLoadMetadataAsync(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            Internal_PeekHandler()?.TryLoadBlockAsync<SaveMetadata>(fileName, SaveServiceDefaults.META_BLOCK_KEY, folderName, cancellationToken)
                ?? UniTask.FromResult(SaveResult<SaveMetadata>.Failure(SaveError.HandlerNotReady));

        /// <summary>
        /// 将槽位元数据写入存档文件（在调用线程执行，阻塞直至完成；处理器未就绪时抛 <see cref="GameException"/>）。
        /// </summary>
        /// <param name="metadata">槽位元数据。</param>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SaveMetadata(SaveMetadata metadata, string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            RequireCapability<ISaveBackendSyncBlockWriteCapability>(nameof(SaveMetadata))
                .SaveBlock(metadata, fileName, SaveServiceDefaults.META_BLOCK_KEY, folderName, SaveBackendIds.JSON, 1);

        /// <summary>
        /// 从存档文件读取槽位元数据（在调用线程执行，阻塞直至完成）。
        /// </summary>
        /// <param name="fileName">文件名（自动追加配置的扩展名）。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>元数据加载结果。</returns>
        public static SaveResult<SaveMetadata> TryLoadMetadata(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME)
        {
            WarnSyncMirrorReadOnce();
            return Internal_PeekHandler()?.TryLoadBlock<SaveMetadata>(fileName, SaveServiceDefaults.META_BLOCK_KEY, folderName)
                ?? SaveResult<SaveMetadata>.Failure(SaveError.HandlerNotReady);
        }

        #endregion

        #region 存档删除 [DELETE]

        /// <summary>
        /// 从磁盘中删除单个存档（含全部数据块）。
        /// </summary>
        /// <param name="fileName">文件名。</param>
        /// <param name="folderName">文件夹名称。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void DeleteSave(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            RequireHandler().DeleteSave(fileName, folderName);

        /// <summary>
        /// 删除整个存档文件夹。
        /// </summary>
        /// <param name="folderName">文件夹名称。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void DeleteSaveFolder(string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            RequireHandler().DeleteSaveFolder(folderName);

        /// <summary>
        /// 删除存档数据根目录及其下所有存档。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void DeleteAllSaveFiles() =>
            RequireHandler().DeleteAllSaveFiles();

        /// <summary>
        /// 从磁盘中异步删除单个存档（含全部数据块，删除退避重试在工作线程执行）。
        /// </summary>
        /// <param name="fileName">文件名。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>删除完成的异步任务。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask DeleteSaveAsync(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            RequireHandler().DeleteSaveAsync(fileName, folderName, cancellationToken);

        /// <summary>
        /// 异步删除整个存档文件夹。
        /// </summary>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>删除完成的异步任务。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask DeleteSaveFolderAsync(string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            RequireHandler().DeleteSaveFolderAsync(folderName, cancellationToken);

        /// <summary>
        /// 异步删除存档数据根目录及其下所有存档。
        /// </summary>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>删除完成的异步任务。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask DeleteAllSaveFilesAsync(CancellationToken cancellationToken = default) =>
            RequireHandler().DeleteAllSaveFilesAsync(cancellationToken);

        /// <summary>
        /// 删除单个存档并返回目标先前的存在性（幂等语义与 <see cref="DeleteSave"/> 一致；<c>false</c> = 目标本不存在）。
        /// </summary>
        /// <param name="fileName">文件名。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>存在并已删除返回 <c>true</c>；本不存在或处理器未就绪（未发生删除）返回 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryDeleteSave(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            Internal_PeekHandler()?.TryDeleteSave(fileName, folderName) ?? false;

        /// <summary>
        /// 删除整个存档文件夹并返回目录先前的存在性（事件行为与 <see cref="DeleteSaveFolder"/> 一致；<c>false</c> = 目录本不存在）。
        /// </summary>
        /// <param name="folderName">文件夹名称；不允许为空。</param>
        /// <returns>存在并已删除返回 <c>true</c>；本不存在或处理器未就绪（未发生删除）返回 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryDeleteSaveFolder(string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            Internal_PeekHandler()?.TryDeleteSaveFolder(folderName) ?? false;

        /// <summary>
        /// 删除存档数据根目录并返回目录先前的存在性（事件行为与 <see cref="DeleteAllSaveFiles"/> 一致；<c>false</c> = 根目录本不存在）。
        /// </summary>
        /// <returns>存在并已删除返回 <c>true</c>；本不存在或处理器未就绪（未发生删除）返回 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryDeleteAllSaveFiles() =>
            Internal_PeekHandler()?.TryDeleteAllSaveFiles() ?? false;

        /// <summary>
        /// 异步删除单个存档并返回目标先前的存在性（幂等语义与 <see cref="DeleteSaveAsync"/> 一致；<c>false</c> = 目标本不存在）。
        /// </summary>
        /// <param name="fileName">文件名。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>存在并已删除返回 <c>true</c>；本不存在或处理器未就绪（未发生删除）返回 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<bool> TryDeleteSaveAsync(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            Internal_PeekHandler()?.TryDeleteSaveAsync(fileName, folderName, cancellationToken) ?? UniTask.FromResult(false);

        /// <summary>
        /// 异步删除整个存档文件夹并返回目录先前的存在性（事件行为与 <see cref="DeleteSaveFolderAsync"/> 一致；<c>false</c> = 目录本不存在）。
        /// </summary>
        /// <param name="folderName">文件夹名称；不允许为空。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>存在并已删除返回 <c>true</c>；本不存在或处理器未就绪（未发生删除）返回 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<bool> TryDeleteSaveFolderAsync(string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            Internal_PeekHandler()?.TryDeleteSaveFolderAsync(folderName, cancellationToken) ?? UniTask.FromResult(false);

        /// <summary>
        /// 异步删除存档数据根目录并返回目录先前的存在性（事件行为与 <see cref="DeleteAllSaveFilesAsync"/> 一致；<c>false</c> = 根目录本不存在）。
        /// </summary>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>存在并已删除返回 <c>true</c>；本不存在或处理器未就绪（未发生删除）返回 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<bool> TryDeleteAllSaveFilesAsync(CancellationToken cancellationToken = default) =>
            Internal_PeekHandler()?.TryDeleteAllSaveFilesAsync(cancellationToken) ?? UniTask.FromResult(false);

        #endregion

        #region 存档查询 [QUERY]

        /// <summary>
        /// 是否存在存档文件。
        /// </summary>
        /// <param name="fileName">文件名。</param>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>存在返回 <c>true</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool FileExists(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            Internal_PeekHandler()?.FileExists(fileName, folderName) ?? false;

        /// <summary>
        /// 枚举指定文件夹内的全部存档槽位（按最后写入时间倒序，最近优先）。
        /// </summary>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>存档元数据数组；处理器未就绪时降级为空数组。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static SaveFileInfo[] GetSaveFiles(string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            Internal_PeekHandler()?.GetSaveFiles(folderName) ?? Array.Empty<SaveFileInfo>();

        /// <summary>
        /// 异步枚举指定文件夹内的全部存档槽位（枚举与排序在工作线程执行）。
        /// </summary>
        /// <param name="folderName">文件夹名称。</param>
        /// <param name="cancellationToken">取消令牌（协作式）。</param>
        /// <returns>存档元数据数组（按最后写入时间倒序）；缺目录/处理器未就绪时为空数组。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<SaveFileInfo[]> GetSaveFilesAsync(string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME, CancellationToken cancellationToken = default) =>
            Internal_PeekHandler()?.GetSaveFilesAsync(folderName, cancellationToken) ?? UniTask.FromResult(Array.Empty<SaveFileInfo>());

        /// <summary>
        /// 创建存档的单槽备份（<c>.bak</c> 后缀，覆盖旧备份；存档缺失时抛出 <see cref="GameException"/>）。
        /// </summary>
        /// <param name="fileName">文件名。</param>
        /// <param name="folderName">文件夹名称。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void CreateBackup(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            RequireHandler().CreateBackup(fileName, folderName);

        /// <summary>
        /// 从单槽备份恢复存档（备份缺失或处理器未就绪时抛出 <see cref="GameException"/>）。
        /// </summary>
        /// <param name="fileName">文件名。</param>
        /// <param name="folderName">文件夹名称。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void RestoreBackup(string fileName, string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            RequireHandler().RestoreBackup(fileName, folderName);

        #endregion

        #region 路径管理 [PATH]

        /// <summary>
        /// 获取文件夹的完整保存路径（以目录分隔符结尾）。
        /// </summary>
        /// <param name="folderName">文件夹名称。</param>
        /// <returns>保存路径；处理器未就绪时降级返回 <c>null</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string DetermineSavePath(string folderName = SaveServiceDefaults.DEFAULT_FOLDER_NAME) =>
            Internal_PeekHandler()?.DetermineSavePath(folderName);

        #endregion

        #region 块描述解析 [BLOCK DESCRIPTOR]

        /// <summary>
        /// 解析数据类型的序列化后端（<see cref="SaveDataAttribute"/> 显式声明优先，未声明取 <see cref="SaveServiceSettings.DefaultBackend"/>）。
        /// </summary>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <returns>序列化后端标识。</returns>
        private static ushort ResolveBackend<T>()
        {
            if (SaveBlockDescriptor<T>.HasAttribute)
            {
                return SaveBlockDescriptor<T>.Backend;
            }

            return SaveSettingsPolicy.DefaultBackend;
        }

        /// <summary>
        /// 解析数据类型的模式版本（<see cref="SaveDataAttribute"/> 声明值；未声明为 1）。
        /// </summary>
        /// <typeparam name="T">存档数据类型。</typeparam>
        /// <returns>数据块模式版本。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ResolveDataVersion<T>()
        {
            return SaveBlockDescriptor<T>.Version;
        }

        #endregion
    }
}
