using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace Moirai.Atropos
{
    /// <summary>
    /// Unity 游戏配置默认文件存储：persistentDataPath 下 <c>Setting.dat</c> 单文件整档存取。
    /// </summary>
    /// <remarks>
    /// 磁盘格式：<c>MAS</c> 头 + 版本 0 + 7-bit 计数 + 排序键值对。
    /// </remarks>
    [ProviderDisplay(title: "默认配置（文件）", description: "persistentDataPath 下单文件整档存取（Setting.dat）")]
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos", "Moirai.Atropos", "PersistentSettingHandler")]
    internal sealed class PersistentSettingStore : GameSettingStore
    {
        private const string DefaultFileName = "Setting.dat";
        private static readonly byte[] s_Header = { (byte)'M', (byte)'A', (byte)'S' };

        private SortedDictionary<string, string> _settings;
        private string _filePath;

        /// <summary>创建默认文件存储；路径解析与加载推迟到 <see cref="OnInit"/>。</summary>
        public PersistentSettingStore() : this(null)
        {
        }

        internal PersistentSettingStore(string filePath)
        {
            // 不得在构造函数里访问 Application.persistentDataPath：
            // 本类是 GameAppSettings 的 [SerializeReference] 默认处理器字段，GameAppSettings 作为
            // ScriptableObject 在构造/反序列化期会实例化本类，Unity 禁止此时读取 persistentDataPath。
            // 默认路径补齐、_settings 初始化与 Load 统一推迟到 OnInit（经 Handler 的 Internal_Init 驱动）。
            if (!string.IsNullOrEmpty(filePath))
            {
                _filePath = filePath.Replace('\\', '/');
            }
        }

        /// <inheritdoc />
        protected override void OnInit()
        {
            base.OnInit();

            if (string.IsNullOrEmpty(_filePath))
            {
                _filePath = Path.Combine(Application.persistentDataPath, DefaultFileName).Replace('\\', '/');
            }

            // 设置资产反序列化可能绕过字段初始化器：运行态字段缺失时补齐再加载
            _settings ??= new SortedDictionary<string, string>(StringComparer.Ordinal);
            Load();
        }

        /// <inheritdoc />
        public override int Count => _settings?.Count ?? 0;

        /// <inheritdoc />
        public override bool Load()
        {
            try
            {
                if (!File.Exists(_filePath))
                {
                    return true;
                }

                using (FileStream stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read))
                {
                    if (stream.ReadByte() != s_Header[0]
                        || stream.ReadByte() != s_Header[1]
                        || stream.ReadByte() != s_Header[2])
                    {
                        LogUtility.Warning("Load settings failure: header is invalid.");
                        return false;
                    }

                    int version = stream.ReadByte();
                    if (version != 0)
                    {
                        LogUtility.Warning("Load settings failure: unsupported version '{0}'.", version);
                        return false;
                    }

                    _settings.Clear();
                    using (var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true))
                    {
                        int count = Read7BitEncodedInt(reader);
                        for (int i = 0; i < count; i++)
                        {
                            string key = reader.ReadString();
                            string value = reader.ReadString();
                            _settings[key] = value;
                        }
                    }
                }

                return true;
            }
            catch (Exception exception)
            {
                LogUtility.Warning("Load settings failure with exception '{0}'.", exception);
                return false;
            }
        }

        /// <inheritdoc />
        public override bool Save()
        {
            try
            {
                using (FileStream stream = new FileStream(_filePath, FileMode.Create, FileAccess.Write))
                {
                    stream.WriteByte(s_Header[0]);
                    stream.WriteByte(s_Header[1]);
                    stream.WriteByte(s_Header[2]);
                    stream.WriteByte(0);

                    using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
                    {
                        Write7BitEncodedInt(writer, _settings.Count);
                        foreach (KeyValuePair<string, string> setting in _settings)
                        {
                            writer.Write(setting.Key);
                            writer.Write(setting.Value);
                        }
                    }
                }

                return true;
            }
            catch (Exception exception)
            {
                LogUtility.Warning("Save settings failure with exception '{0}'.", exception);
                return false;
            }
        }

        /// <inheritdoc />
        public override string[] GetAllSettingNames()
        {
            var names = new string[_settings.Count];
            _settings.Keys.CopyTo(names, 0);
            return names;
        }

        /// <inheritdoc />
        public override void GetAllSettingNames(List<string> results)
        {
            if (results == null)
            {
                throw new GameException("Results is invalid.");
            }

            results.Clear();
            foreach (string key in _settings.Keys)
            {
                results.Add(key);
            }
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override bool HasSetting(string settingName) => _settings.ContainsKey(settingName);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override bool RemoveSetting(string settingName) => _settings.Remove(settingName);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void RemoveAllSettings() => _settings.Clear();

        /// <inheritdoc />
        public override bool GetBool(string settingName)
        {
            if (!_settings.TryGetValue(settingName, out string value))
            {
                LogUtility.Warning("Setting '{0}' is not exist.", settingName);
                return false;
            }

            return int.Parse(value) != 0;
        }

        /// <inheritdoc />
        public override bool GetBool(string settingName, bool defaultValue)
            => _settings.TryGetValue(settingName, out string value) ? int.Parse(value) != 0 : defaultValue;

        /// <inheritdoc />
        public override void SetBool(string settingName, bool value) => _settings[settingName] = value ? "1" : "0";

        /// <inheritdoc />
        public override int GetInt(string settingName)
        {
            if (!_settings.TryGetValue(settingName, out string value))
            {
                LogUtility.Warning("Setting '{0}' is not exist.", settingName);
                return 0;
            }

            return int.Parse(value);
        }

        /// <inheritdoc />
        public override int GetInt(string settingName, int defaultValue)
            => _settings.TryGetValue(settingName, out string value) ? int.Parse(value) : defaultValue;

        /// <inheritdoc />
        public override void SetInt(string settingName, int value) => _settings[settingName] = value.ToString();

        /// <inheritdoc />
        public override float GetFloat(string settingName)
        {
            if (!_settings.TryGetValue(settingName, out string value))
            {
                LogUtility.Warning("Setting '{0}' is not exist.", settingName);
                return 0f;
            }

            return float.Parse(value);
        }

        /// <inheritdoc />
        public override float GetFloat(string settingName, float defaultValue)
            => _settings.TryGetValue(settingName, out string value) ? float.Parse(value) : defaultValue;

        /// <inheritdoc />
        public override void SetFloat(string settingName, float value) => _settings[settingName] = value.ToString();

        /// <inheritdoc />
        public override string GetString(string settingName)
        {
            if (!_settings.TryGetValue(settingName, out string value))
            {
                LogUtility.Warning("Setting '{0}' is not exist.", settingName);
                return null;
            }

            return value;
        }

        /// <inheritdoc />
        public override string GetString(string settingName, string defaultValue)
            => _settings.TryGetValue(settingName, out string value) ? value : defaultValue;

        /// <inheritdoc />
        public override void SetString(string settingName, string value) => _settings[settingName] = value;

        private static void Write7BitEncodedInt(BinaryWriter writer, int value)
        {
            uint remaining = (uint)value;
            while (remaining >= 0x80)
            {
                writer.Write((byte)(remaining | 0x80));
                remaining >>= 7;
            }

            writer.Write((byte)remaining);
        }

        private static int Read7BitEncodedInt(BinaryReader reader)
        {
            int result = 0;
            int shift = 0;
            byte current;
            do
            {
                current = reader.ReadByte();
                result |= (current & 0x7F) << shift;
                shift += 7;
            }
            while ((current & 0x80) != 0);

            return result;
        }
    }
}
