using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos
{
    /// <summary>
    /// 默认游戏配置处理器。
    /// </summary>
    [ProviderDisplay(title: "默认配置（文件）", description: "persistentDataPath 下单文件整档存取（Setting.dat）")]
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos", "Moirai.Atropos", "PersistentSettingHandler")]
    internal sealed partial class PersistentSettingStore : GameSettingStore
    {
        [SerializeField] private string m_SettingFileName = "Setting.dat";

        // 游戏配置存储文件路径
        [NonSerialized] private string _filePath;
        // 游戏配置
        [NonSerialized] private Settings _settings;
        // 游戏配置序列化器
        [NonSerialized] private Serializer _serializer;

        public override int Count => _settings?.Count ?? 0;

        protected override void OnInit()
        {
            _filePath = PathUtility.FormatToUnityPath(Path.Combine(Application.persistentDataPath, m_SettingFileName));
            _settings = new Settings();
            _serializer = new Serializer();
            _serializer.RegisterSerializeCallback(0, SerializeDefaultSettingCallback);
            _serializer.RegisterDeserializeCallback(0, DeserializeDefaultSettingCallback);

            Load();
        }

        protected override void OnShutdown()
        {
            _settings = null;
            _serializer = null;
        }

        private bool SerializeDefaultSettingCallback(Stream stream, Settings settings)
        {
            _settings.Serialize(stream);
            return true;
        }

        private Settings DeserializeDefaultSettingCallback(Stream stream)
        {
            _settings.Deserialize(stream);
            return _settings;
        }
        
        public override bool Load()
        {
            try
            {
                if (!File.Exists(_filePath))
                {
                    return true;
                }

                using (FileStream fileStream = new FileStream(_filePath, FileMode.Open, FileAccess.Read))
                {
                    _serializer.Deserialize(fileStream);
                    return true;
                }
            }
            catch (Exception exception)
            {
                LogUtility.Warning("Load settings failure with exception '{0}'.", exception);
                return false;
            }
        }

        public override bool Save()
        {
            try
            {
                using (FileStream fileStream = new FileStream(_filePath, FileMode.Create, FileAccess.Write))
                {
                    return _serializer.Serialize(fileStream, _settings);
                }
            }
            catch (Exception exception)
            {
                LogUtility.Warning("Save settings failure with exception '{0}'.", exception);
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override string[] GetAllSettingNames()
        {
            return _settings.GetAllSettingNames();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void GetAllSettingNames(List<string> results)
        {
            _settings.GetAllSettingNames(results);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override bool HasSetting(string settingName)
        {
            return _settings.HasSetting(settingName);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override bool RemoveSetting(string settingName)
        {
            return _settings.RemoveSetting(settingName);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void RemoveAllSettings()
        {
            _settings.RemoveAllSettings();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override bool GetBool(string settingName)
        {
            return _settings.GetBool(settingName);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override bool GetBool(string settingName, bool defaultValue)
        {
            return _settings.GetBool(settingName, defaultValue);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void SetBool(string settingName, bool value)
        {
            _settings.SetBool(settingName, value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override int GetInt(string settingName)
        {
            return _settings.GetInt(settingName);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override int GetInt(string settingName, int defaultValue)
        {
            return _settings.GetInt(settingName, defaultValue);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void SetInt(string settingName, int value)
        {
            _settings.SetInt(settingName, value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override float GetFloat(string settingName)
        {
            return _settings.GetFloat(settingName);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override float GetFloat(string settingName, float defaultValue)
        {
            return _settings.GetFloat(settingName, defaultValue);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void SetFloat(string settingName, float value)
        {
            _settings.SetFloat(settingName, value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override string GetString(string settingName)
        {
            return _settings.GetString(settingName);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override string GetString(string settingName, string defaultValue)
        {
            return _settings.GetString(settingName, defaultValue);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void SetString(string settingName, string value)
        {
            _settings.SetString(settingName, value);
        }
    }
}