using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using UnityEngine;
#if ENABLE_HYBRIDCLR
using HybridCLR;
#endif

namespace Moirai.GameMain
{
    /// <summary>
    /// 流程 => 代码初始化
    /// </summary>
    // ReSharper disable once ClassNeverInstantiated.Global
    [Serializable]
    public class ProcedureLoadAssembly : ProcedurePremainBase
    {
        /// <summary>是否走 Addressables 加载路径（固定默认值，非运行期状态）。</summary>
        private bool _enableAddressable = true;

        [NonSerialized] private int _loadAssetCount;
        [NonSerialized] private int _loadMetadataAssetCount;
        [NonSerialized] private int _failureAssetCount;
        [NonSerialized] private int _failureMetadataAssetCount;
        [NonSerialized] private bool _loadAssemblyComplete;
        [NonSerialized] private bool _loadMetadataAssemblyComplete;
        [NonSerialized] private bool _loadAssemblyWait;
#pragma warning disable CS0414
        [NonSerialized] private bool _loadMetadataAssemblyWait;
#pragma warning restore CS0414
        [NonSerialized] private Assembly _mainLogicAssembly;
        [NonSerialized] private List<Assembly> _hotfixAssemblyList;

        public override bool UseNativeDialog => true;

        /// <inheritdoc />
        protected override void OnInit()
        {
            base.OnInit();

            // 流程实例存在设置资产里、同域内跨多次启动复用：运行期状态必须在此复位
            _loadAssetCount = 0;
            _loadMetadataAssetCount = 0;
            _failureAssetCount = 0;
            _failureMetadataAssetCount = 0;
            _loadAssemblyComplete = false;
            _loadMetadataAssemblyComplete = false;
            _loadAssemblyWait = false;
            _loadMetadataAssemblyWait = false;
            _mainLogicAssembly = null;
            _hotfixAssemblyList = null;
        }

        protected override void OnEnter()
        {
            base.OnEnter();

            LoadAssembly().Forget();
        }

        private async UniTaskVoid LoadAssembly()
        {
            _loadAssemblyComplete = false;
            _hotfixAssemblyList = new List<Assembly>();

            // AOT Assembly加载原始 metadata
            if (UpdateSettings.Enable)
            {
#if !UNITY_EDITOR
                _loadMetadataAssemblyComplete = false;
                LoadMetadataForAOTAssembly();
#else
                _loadMetadataAssemblyComplete = true;
#endif
            }
            else
            {
                _loadMetadataAssemblyComplete = true;
            }

            if (!UpdateSettings.Enable || GameApp.Asset.PlayMode == EAssetPlayMode.EditorSimulate)
            {
                _mainLogicAssembly = GetMainLogicAssembly();
            }
            else
            {
                if (UpdateSettings.Enable)
                {
                    foreach (string hotUpdateDllName in UpdateSettings.HotUpdateAssemblies)
                    {
                        var assetLocation = hotUpdateDllName;
                        if (!_enableAddressable)
                        {
                            assetLocation = PathUtility.FormatToUnityPath(
                                Path.Combine(
                                    "Assets",
                                    UpdateSettings.AssemblyTextAssetPath,
                                    $"{hotUpdateDllName}{UpdateSettings.AssemblyTextAssetExtension}"));
                        }

                        LogUtility.Debug("LoadAsset: [ {0} ]", assetLocation);
                        _loadAssetCount++;
                        var lease = await GameApp.Asset.LoadLeaseAsync<TextAsset>(assetLocation);
                        try
                        {
                            LoadAssetSuccess(lease.Asset);
                        }
                        finally
                        {
                            // 租约所有权：Assembly.Load 完成后即释放租约，字节已拷贝进托管程序集。
                            lease.Dispose();
                        }
                    }

                    _loadAssemblyWait = true;
                }
                else
                {
                    _mainLogicAssembly = GetMainLogicAssembly();
                }
            }

            if (_loadAssetCount == 0)
            {
                _loadAssemblyComplete = true;
            }
        }

        protected override void OnUpdate(float elapseSeconds, float realElapseSeconds)
        {
            base.OnUpdate(elapseSeconds, realElapseSeconds);
            if (!_loadAssemblyComplete)
            {
                return;
            }
            if (!_loadMetadataAssemblyComplete)
            {
                return;
            }
            AllAssemblyLoadComplete();
        }

        private void AllAssemblyLoadComplete()
        {
            ChangeState<ProcedurePrepare4Entrance>();
#if UNITY_EDITOR
            _mainLogicAssembly = GetMainLogicAssembly();
#endif
            if (_mainLogicAssembly == null)
            {
                LogUtility.Fatal("Main logic assembly missing. Please check \'ENABLE_HYBRIDCLR\' is defined in Player Settings And check the file of {0}.bytes is exits.", UpdateSettings.LogicMainDllName);
                return;
            }

            string mainFullName = UpdateSettings.EntranceClass;
            Type appType = mainFullName != null ? _mainLogicAssembly.GetType(mainFullName) : null;
            if (appType == null)
            {
                LogUtility.Fatal("Main logic({0}) type '{1}' missing.", _mainLogicAssembly.GetName().Name, mainFullName);
                return;
            }
            
            var entryMethod = appType.GetMethod(UpdateSettings.EntranceMethod);
            if (entryMethod == null)
            {
                LogUtility.Fatal("Main logic entry method '{0}' missing.", UpdateSettings.EntranceMethod);
                return;
            }
            object[] objects = new object[] { new object[] { _hotfixAssemblyList } };
            entryMethod.Invoke(appType, objects);
        }

        private Assembly GetMainLogicAssembly()
        {
            _hotfixAssemblyList.Clear();
            Assembly mainLogicAssembly = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (string.Compare(UpdateSettings.LogicMainDllName, $"{assembly.GetName().Name}.dll", StringComparison.Ordinal) == 0)
                {
                    mainLogicAssembly = assembly;
                }

                foreach (var hotUpdateDllName in UpdateSettings.HotUpdateAssemblies)
                {
                    if (hotUpdateDllName == $"{assembly.GetName().Name}.dll")
                    {
                        _hotfixAssemblyList.Add(assembly);
                    }
                }

                if (mainLogicAssembly != null && _hotfixAssemblyList.Count == UpdateSettings.HotUpdateAssemblies.Count)
                {
                    break;
                }
            }

            return mainLogicAssembly;
        }

        /// <summary>
        /// 加载代码资源成功回调。
        /// </summary>
        /// <param name="textAsset">代码资产。</param>
        private void LoadAssetSuccess(TextAsset textAsset)
        {
            _loadAssetCount--;
            if (textAsset == null)
            {
                LogUtility.Warning("Load Assembly failed.");
                return;
            }

            var assetName = textAsset.name;
            LogUtility.Debug("LoadAssetSuccess, assetName: [ {0} ]", assetName);

            try
            {
                var assembly = Assembly.Load(textAsset.bytes);
                if (string.Compare(UpdateSettings.LogicMainDllName, assetName, StringComparison.Ordinal) == 0)
                {
                    _mainLogicAssembly = assembly;
                }
                _hotfixAssemblyList.Add(assembly);
                LogUtility.Debug("Assembly [ {0} ] loaded", assembly.GetName().Name);
            }
            catch (Exception e)
            {
                _failureAssetCount++;
                LogUtility.Fatal(e);
                throw;
            }
            finally
            {
                _loadAssemblyComplete = _loadAssemblyWait && 0 == _loadAssetCount;
            }
        }

        /// <summary>
        /// 为Aot Assembly加载原始metadata， 这个代码放Aot或者热更新都行。
        /// 一旦加载后，如果AOT泛型函数对应native实现不存在，则自动替换为解释模式执行。
        /// </summary>
        public void LoadMetadataForAOTAssembly()
        {
            // 可以加载任意aot assembly的对应的dll。但要求dll必须与unity build过程中生成的裁剪后的dll一致，而不能直接使用原始dll。
            // 在BuildProcessor_xxx里添加了处理代码，这些裁剪后的dll在打包时自动被复制到 {项目目录}/HybridCLRData/AssembliesPostIl2CppStrip/{Target} 目录。

            // 注意，补充元数据是给AOT dll补充元数据，而不是给热更新dll补充元数据。
            // 热更新dll不缺元数据，不需要补充，如果调用LoadMetadataForAOTAssembly会返回错误
            if (UpdateSettings.AOTMetaAssemblies.Count == 0)
            {
                _loadMetadataAssemblyComplete = true;
                return;
            }
            foreach (string aotDllName in UpdateSettings.AOTMetaAssemblies)
            {
                var assetLocation = aotDllName;
                if (!_enableAddressable)
                {
                    assetLocation = PathUtility.FormatToUnityPath(
                        Path.Combine(
                            "Assets",
                            UpdateSettings.AssemblyTextAssetPath,
                            $"{aotDllName}{UpdateSettings.AssemblyTextAssetExtension}"));
                }


                LogUtility.Debug("LoadMetadataAsset: [ {0} ]", assetLocation);
                _loadMetadataAssetCount++;
                var metaLease = GameApp.Asset.LoadLease<TextAsset>(assetLocation);
                try
                {
                    LoadMetadataAssetSuccess(metaLease.Asset);
                }
                finally
                {
                    // 租约所有权：LoadMetadataForAOTAssembly 完成后即释放租约，字节已拷贝进 HybridCLR 运行时。
                    metaLease.Dispose();
                }
            }
            _loadMetadataAssemblyWait = true;
        }

        /// <summary>
        /// 加载元数据资源成功回调。
        /// </summary>
        /// <param name="textAsset">代码资产。</param>
        private unsafe void LoadMetadataAssetSuccess(TextAsset textAsset)
        {
            _loadMetadataAssetCount--;
            if (null == textAsset)
            {
                LogUtility.Debug("LoadMetadataAssetSuccess:Load Metadata failed.");
                return;
            }

            string assetName = textAsset.name;
            LogUtility.Debug("LoadMetadataAssetSuccess, assetName: [ {0} ]", assetName);
            try
            {
                byte[] dllBytes = textAsset.bytes;
                fixed (byte* ptr = dllBytes)
                {
#if ENABLE_HYBRIDCLR
                    // 加载assembly对应的dll，会自动为它hook。一旦Aot泛型函数的native函数不存在，用解释器版本代码
                    HomologousImageMode mode = HomologousImageMode.SuperSet;
                    LoadImageErrorCode err = (LoadImageErrorCode)HybridCLR.RuntimeApi.LoadMetadataForAOTAssembly(dllBytes,mode); 
                    LogUtility.Warning("LoadMetadataForAOTAssembly:{0}. mode:{1} ret:{2}", assetName, mode, err);
#endif
                }
            }
            catch (Exception e)
            {
                _failureMetadataAssetCount++;
                LogUtility.Fatal(e);
                throw;
            }
            finally
            {
                _loadMetadataAssemblyComplete = _loadMetadataAssemblyWait && 0 == _loadMetadataAssetCount;
            }
        }
    }
}