using System;
using System.Collections.Generic;
using UnityEngine.Scripting.APIUpdating;

namespace Moirai.Atropos
{
    /// <summary>
    /// 游戏配置存储抽象：按用户隔离的键值配置读写。
    /// </summary>
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos", "Moirai.Atropos", "GameSettingHandler")]
    public abstract class GameSettingStore : FrameworkHandler
    {
        /// <summary>获取配置项数量。</summary>
        public abstract int Count { get; }

        /// <summary>加载配置。</summary>
        public abstract bool Load();

        /// <summary>保存配置。</summary>
        public abstract bool Save();

        /// <summary>获取所有配置项名称。</summary>
        public abstract string[] GetAllSettingNames();

        /// <summary>获取所有配置项名称。</summary>
        public abstract void GetAllSettingNames(List<string> results);

        /// <summary>检查是否存在指定配置项。</summary>
        public abstract bool HasSetting(string settingName);

        /// <summary>移除指定配置项。</summary>
        public abstract bool RemoveSetting(string settingName);

        /// <summary>清空所有配置项。</summary>
        public abstract void RemoveAllSettings();

        /// <summary>读取布尔值。</summary>
        public abstract bool GetBool(string settingName);

        /// <summary>读取布尔值（带默认值）。</summary>
        public abstract bool GetBool(string settingName, bool defaultValue);

        /// <summary>写入布尔值。</summary>
        public abstract void SetBool(string settingName, bool value);

        /// <summary>读取整数值。</summary>
        public abstract int GetInt(string settingName);

        /// <summary>读取整数值（带默认值）。</summary>
        public abstract int GetInt(string settingName, int defaultValue);

        /// <summary>写入整数值。</summary>
        public abstract void SetInt(string settingName, int value);

        /// <summary>读取浮点值。</summary>
        public abstract float GetFloat(string settingName);

        /// <summary>读取浮点值（带默认值）。</summary>
        public abstract float GetFloat(string settingName, float defaultValue);

        /// <summary>写入浮点值。</summary>
        public abstract void SetFloat(string settingName, float value);

        /// <summary>读取字符串值。</summary>
        public abstract string GetString(string settingName);

        /// <summary>读取字符串值（带默认值）。</summary>
        public abstract string GetString(string settingName, string defaultValue);

        /// <summary>写入字符串值。</summary>
        public abstract void SetString(string settingName, string value);
    }

    /// <summary>
    /// 游戏配置入口：读写按用户隔离的键值配置，供启动流程与设置界面使用。
    /// </summary>
    /// <remarks>
    /// 默认后端为 persistentDataPath 下的 <c>Setting.dat</c>（与旧配置资产磁盘格式兼容）；<br />
    /// 可在 <c>GameAppSettings</c> 的 Provider 下拉中切换为 <see cref="PlayerPrefsSettingStore"/> 等可选后端。
    /// </remarks>
    [ProviderHandlerHost(typeof(GameSettingStore), typeof(PersistentSettingStore))]
    public static partial class GameSettings
    {
        /// <summary>资源版本配置键（值同 <c>GameConstant.GAME_VERSION</c>）。</summary>
        public const string GAME_VERSION_KEY = "GameVersion";

        /// <summary>获取当前配置项数量。</summary>
        public static int Count => Handler.Count;

        /// <summary>加载游戏配置。</summary>
        public static bool Load() => Handler.Load();

        /// <summary>保存游戏配置。</summary>
        public static bool Save() => Handler.Save();

        /// <summary>获取所有游戏配置项的名称。</summary>
        public static string[] GetAllSettingNames() => Handler.GetAllSettingNames();

        /// <summary>获取所有游戏配置项的名称。</summary>
        public static void GetAllSettingNames(List<string> results) => Handler.GetAllSettingNames(results);

        /// <summary>检查是否存在指定配置项。</summary>
        public static bool HasSetting(string settingName)
        {
            ValidateName(settingName);
            return Handler.HasSetting(settingName);
        }

        /// <summary>移除指定配置项。</summary>
        public static bool RemoveSetting(string settingName)
        {
            ValidateName(settingName);
            return Handler.RemoveSetting(settingName);
        }

        /// <summary>清空所有配置项。</summary>
        public static void RemoveAllSettings() => Handler.RemoveAllSettings();

        /// <summary>读取布尔值。</summary>
        public static bool GetBool(string settingName)
        {
            ValidateName(settingName);
            return Handler.GetBool(settingName);
        }

        /// <summary>读取布尔值（带默认值）。</summary>
        public static bool GetBool(string settingName, bool defaultValue)
        {
            ValidateName(settingName);
            return Handler.GetBool(settingName, defaultValue);
        }

        /// <summary>写入布尔值。</summary>
        public static void SetBool(string settingName, bool value)
        {
            ValidateName(settingName);
            Handler.SetBool(settingName, value);
        }

        /// <summary>读取整数值。</summary>
        public static int GetInt(string settingName)
        {
            ValidateName(settingName);
            return Handler.GetInt(settingName);
        }

        /// <summary>读取整数值（带默认值）。</summary>
        public static int GetInt(string settingName, int defaultValue)
        {
            ValidateName(settingName);
            return Handler.GetInt(settingName, defaultValue);
        }

        /// <summary>写入整数值。</summary>
        public static void SetInt(string settingName, int value)
        {
            ValidateName(settingName);
            Handler.SetInt(settingName, value);
        }

        /// <summary>读取浮点值。</summary>
        public static float GetFloat(string settingName)
        {
            ValidateName(settingName);
            return Handler.GetFloat(settingName);
        }

        /// <summary>读取浮点值（带默认值）。</summary>
        public static float GetFloat(string settingName, float defaultValue)
        {
            ValidateName(settingName);
            return Handler.GetFloat(settingName, defaultValue);
        }

        /// <summary>写入浮点值。</summary>
        public static void SetFloat(string settingName, float value)
        {
            ValidateName(settingName);
            Handler.SetFloat(settingName, value);
        }

        /// <summary>读取字符串值。</summary>
        public static string GetString(string settingName)
        {
            ValidateName(settingName);
            return Handler.GetString(settingName);
        }

        /// <summary>读取字符串值（带默认值）。</summary>
        public static string GetString(string settingName, string defaultValue)
        {
            ValidateName(settingName);
            return Handler.GetString(settingName, defaultValue);
        }

        /// <summary>写入字符串值。</summary>
        public static void SetString(string settingName, string value)
        {
            ValidateName(settingName);
            Handler.SetString(settingName, value);
        }

        private static GameSettingStore GetHandlerFromSettings() => GameAppSettings.SettingHandler;

        private static void ValidateName(string settingName)
        {
            if (string.IsNullOrEmpty(settingName))
            {
                throw new GameException("Setting name is invalid.");
            }
        }
    }
}
