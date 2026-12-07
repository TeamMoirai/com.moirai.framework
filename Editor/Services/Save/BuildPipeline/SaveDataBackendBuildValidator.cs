using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 构建期存档数据块后端自检：<c>[SaveData]</c> 声明的后端须在册，二进制后端另须带对应的类型级序列化标注。
    /// </summary>
    /// <remarks>
    /// 开严通道与 <see cref="SaveSettingsBuildValidator"/> 同一条。 <br />
    /// 只判静态形状：序列化库的源生成器有没有给类型产出格式化器，编辑器期无从统一判定，留给 L3 玩家端往返验收。
    /// </remarks>
    public class SaveDataBackendBuildValidator : IPreprocessBuildWithReport
    {
        /// <inheritdoc />
        public int callbackOrder => 102;

        /// <inheritdoc />
        public void OnPreprocessBuild(BuildReport report)
        {
            EnsureBackendAssembliesInitialized();

            List<string> problems = SaveDataBackendPolicy.CollectProblems(
                SaveDataBackendPolicy.CollectDeclarations(TypeCache.GetTypesWithAttribute<SaveDataAttribute>()),
                IsBackendServed,
                SaveDataBackendPolicy.IsTypeAttributeDefined);
            if (problems.Count == 0)
            {
                return;
            }

            string detail = string.Join(" ", problems);
            Debug.LogWarning($"[SaveDataBackend] {detail}");

            if (SaveSettingsBuildValidator.IsStrictMode(report))
            {
                throw new BuildFailedException("[SaveData] blocks declare unusable serialization backends and strict mode is active (" +
                    SaveSettingsBuildValidator.STRICT_ENVIRONMENT_VARIABLE + "); " + detail);
            }
        }

        private static bool IsBackendServed(ushort backendId)
        {
            return SaveSerializerRegistry.TryGet(backendId, out _);
        }

        /// <summary>
        /// 跑一遍各后端所在程序集的模块初始化器：插件后端靠它自注册，没碰过的程序集此刻还没登记，不能据此判不在册。
        /// </summary>
        private static void EnsureBackendAssembliesInitialized()
        {
            var initialized = new HashSet<Assembly>();
            foreach (Type type in TypeCache.GetTypesWithAttribute<RegisterSerializerAttribute>())
            {
                if (initialized.Add(type.Assembly))
                {
                    RuntimeHelpers.RunModuleConstructor(type.Assembly.ManifestModule.ModuleHandle);
                }
            }
        }
    }

    /// <summary>
    /// <c>[SaveData]</c> 后端判据（纯函数：探针注入，无构建上下文亦可验证）。
    /// </summary>
    internal static class SaveDataBackendPolicy
    {
        /// <summary>
        /// 从类型集合取出 <c>[SaveData]</c> 声明；未标注的类型不出声明。
        /// </summary>
        internal static IEnumerable<SaveDataBackendDeclaration> CollectDeclarations(IEnumerable<Type> types)
        {
            foreach (Type type in types)
            {
                SaveDataAttribute declaration = type.GetCustomAttribute<SaveDataAttribute>(inherit: false);
                if (declaration != null)
                {
                    yield return new SaveDataBackendDeclaration(type, declaration.Backend);
                }
            }
        }

        /// <summary>
        /// 某后端要求的类型级序列化标注全名；无标注要求的后端（JSON 与项目自定义）返回 <c>null</c>。
        /// </summary>
        internal static string GetRequiredTypeAttribute(ushort backendId)
        {
            switch (backendId)
            {
                case SaveBackendIds.MESSAGE_PACK: return "MessagePack.MessagePackObjectAttribute";
                case SaveBackendIds.MEMORY_PACK: return "MemoryPack.MemoryPackableAttribute";
                case SaveBackendIds.PROTOBUF: return "ProtoBuf.ProtoContractAttribute";
                default: return null;
            }
        }

        /// <summary>
        /// 按特性全名比对：框架不引用二进制序列化库，拿不到特性类型。
        /// </summary>
        internal static bool IsTypeAttributeDefined(Type type, string attributeFullName)
        {
            return CustomAttributeData.GetCustomAttributes(type).Any(data => data.AttributeType.FullName == attributeFullName);
        }

        /// <summary>
        /// 逐条核对：后端不在册即报（写得出读不回），在册但缺该后端要求的标注另报。
        /// </summary>
        internal static List<string> CollectProblems(
            IEnumerable<SaveDataBackendDeclaration> declarations,
            Func<ushort, bool> isBackendServed,
            Func<Type, string, bool> isTypeAttributeDefined)
        {
            var problems = new List<string>();
            foreach (SaveDataBackendDeclaration declaration in declarations)
            {
                string backendName = SaveBackendIds.DisplayName(declaration.BackendId);
                if (!isBackendServed(declaration.BackendId))
                {
                    problems.Add($"[SaveData] type '{declaration.Type.FullName}' declares backend {backendName} with no registered serializer; " +
                                 "saves would be written but never read back.");
                    continue;
                }

                string requiredAttribute = GetRequiredTypeAttribute(declaration.BackendId);
                if (requiredAttribute != null && !isTypeAttributeDefined(declaration.Type, requiredAttribute))
                {
                    problems.Add($"[SaveData] type '{declaration.Type.FullName}' declares backend {backendName} but lacks [{requiredAttribute}].");
                }
            }

            return problems;
        }
    }

    /// <summary>
    /// 一条 <c>[SaveData]</c> 声明：块类型与其声明的序列化后端。
    /// </summary>
    internal readonly struct SaveDataBackendDeclaration
    {
        internal SaveDataBackendDeclaration(Type type, ushort backendId)
        {
            Type = type;
            BackendId = backendId;
        }

        internal Type Type { get; }

        internal ushort BackendId { get; }
    }
}
