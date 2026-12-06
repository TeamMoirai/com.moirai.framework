using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.Editor
{
    /// <summary>
    /// 序列化基线再生成入口（W6.1）：菜单一键采集四源（[SerializeReference] 宿主/派生 + Save 后端 + [SaveData] 类型 + 迁移器）并覆盖入库基线。
    /// </summary>
    /// <remarks>
    /// 基线入库后由 <see cref="SerializationBaselineBuildValidator"/>（Unity 发布构建）与
    /// <see cref="SerializationCompatibilityGate"/>（HybridCLR 热更构建）据以对账。
    /// </remarks>
    public static class SerializationBaselineMenu
    {
        [MenuItem("Tools/Moirai/Serialization/Regenerate Serialization Baseline", false, 101)]
        public static void Regenerate()
        {
            var backends = SerializationManifestScanner.CollectSaveBackends();
            var dataTypes = SerializationManifestScanner.CollectSaveDataTypes();
            var migrators = SerializationManifestScanner.CollectSaveMigrators();
            
            SerializationManifest manifest = SerializationManifestScanner.BuildManifest(
                SerializationManifestScanner.CollectDeclaredTypes(),
                System.DateTime.UtcNow.ToString("yyyy-MM-dd"), backends, dataTypes, migrators);
            SerializationManifestScanner.SaveManifest(manifest, SerializationManifestScanner.BASELINE_PATH);
            
            AssetDatabase.ImportAsset(SerializationManifestScanner.BASELINE_PATH, ImportAssetOptions.ForceUpdate);
            
            Debug.Log("[SerializationBaseline] Regenerated: " + manifest.Types.Count + " types, " +
                      backends.Count + " save backends, " + dataTypes.Count + " [SaveData] types, " +
                      migrators.Count + " migrators -> " + SerializationManifestScanner.BASELINE_PATH);
        }
    }
}
