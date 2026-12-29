using UnityEngine.Scripting.APIUpdating;
using System;
using UnityEngine;
using Moirai.Atropos.Asset;

namespace Moirai.Atropos
{
    /// <summary>
    /// 默认版本号处理器。
    /// </summary>
    [ProviderDisplay(title: "默认版本号", description: "游戏版本读 Application.version，资源版本读资源服务清单")]
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos", "Moirai.Atropos", "DefaultVersionHandler")]
    internal sealed class DefaultGameVersionProvider : GameVersionProvider
    {
        public override string GameVersion => "Ver." + Application.version;
        
        public override string InternalGameVersion => string.Empty;

        public override string ResourceVersion => "ResVer." + (GameApp.TryGet<IAssetService>(out IAssetService asset) ? asset.GetPackageVersion() : string.Empty);

        public override string InternalResourceVersion => "InternalResVer." + (GameApp.TryGet<IAssetService>(out IAssetService asset) ? asset.InternalResourceVersion : 0).ToString();
    }
}