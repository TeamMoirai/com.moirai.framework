using System;
using System.Reflection;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 设置资产元数据：供设置窗口发现、分组与排序。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class FrameworkSettingAttribute : Attribute
    {
        /// <summary>设置资产默认保存目录。</summary>
        public const string DEFAULT_SAVE_FOLDER = "Assets/Settings/Framework/Resources/";

        /// <summary>显示标题。</summary>
        public string Title { get; }

        /// <summary>描述说明。</summary>
        public string Description { get; }

        /// <summary>排序顺序（越小越靠前）。</summary>
        public int Order { get; }

        /// <summary>配置所在目录。</summary>
        public string SaveFolder { get; }

        /// <summary>
        /// 是否从 <see cref="FrameworkSettingsWindow"/> 的配置列表中隐藏（宿主专属设置由宿主自己的窗口展示）。
        /// </summary>
        public bool HideInSettingsWindow { get; set; }

        /// <summary>创建设置元数据。</summary>
        /// <param name="title">显示标题。</param>
        /// <param name="description">描述说明。</param>
        /// <param name="order">排序顺序。</param>
        /// <param name="saveFolder">配置所在目录。</param>
        public FrameworkSettingAttribute(string title, string description = null, int order = 0,
            string saveFolder = DEFAULT_SAVE_FOLDER)
        {
            Title = title;
            Description = description;
            Order = order;
            SaveFolder = saveFolder;
        }
    }

    /// <summary>
    /// 设置资产基类：优先从 Resources 加载，编辑器下按期望路径回退读取，缺资产时以代码默认值兜底。
    /// </summary>
    /// <typeparam name="T">派生设置资产类型（CRTP）。</typeparam>
    public abstract class FrameworkSettings<T> : ScriptableObject where T : FrameworkSettings<T>
    {
        private static T s_Instance;
        private static readonly System.IDisposable s_CacheResetRegistration =
            FrameworkSettingsCacheRegistry.Register(() => s_Instance = null);

        /// <summary>获取设置实例。</summary>
        public static T Instance
        {
            get
            {
                if (s_Instance != null) return s_Instance;

                string assetName = typeof(T).Name;
                s_Instance = Resources.Load<T>(assetName);

#if UNITY_EDITOR
                if (s_Instance == null)
                {
                    string assetPath = GetSaveFolder() + assetName + ".asset";
                    s_Instance = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(assetPath);
                    if (s_Instance == null)
                    {
                        Debug.LogError($"Could not find {assetName} at path '{assetPath}'! Falling back to code defaults.");
                        s_Instance = CreateInstance<T>();
                    }
                }
#else
                if (s_Instance == null)
                {
                    Debug.LogError($"Could not find {assetName} in Resources! Falling back to code defaults.");
                    s_Instance = CreateInstance<T>();
                }
#endif

                return s_Instance;
            }
        }

        private static string GetSaveFolder()
        {
            FrameworkSettingAttribute attribute = typeof(T).GetCustomAttribute<FrameworkSettingAttribute>();
            return attribute != null ? attribute.SaveFolder : FrameworkSettingAttribute.DEFAULT_SAVE_FOLDER;
        }
    }
}
