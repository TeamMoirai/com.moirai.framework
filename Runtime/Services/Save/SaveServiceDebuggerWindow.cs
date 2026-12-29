using System;
using System.Collections.Generic;
using System.IO;
using Moirai.Atropos.Debugger;
using UnityEngine.UIElements;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档服务调试视图（原生 UI Toolkit，由存档后端实现 <see cref="IServiceDebuggerPanels"/> 自动登记进游戏内调试器 "Profiler/Save"）。
    /// </summary>
    /// <remarks>
    /// 展示管线状态（处理器/存储后端/压缩/默认后端/截图开关）、槽位清单与选中槽位详情（块表、元数据、坏块可视化）；文件夹/槽位选择控件区常驻（不随轮询重建），数据区按 1s 节流重建。
    /// </remarks>
    public sealed class SaveServiceDebuggerWindow : ScrollableDebuggerWindowBase
    {
        #region 常量 [CONSTANTS]

        /// <summary>数据区刷新间隔（秒）。</summary>
        private const float REFRESH_INTERVAL = 1f;

        /// <summary>块表行宽占比（键 1/2，元信息 1/2）。</summary>
        private const float BLOCK_TITLE_RATIO = 0.5f;

        #endregion

        #region 字段 [FIELDS]

        private VisualElement _dataRoot;
        private DropdownField _folderField;
        private DropdownField _slotField;
        private string _selectedFileName;
        private float _countdown;

        #endregion

        #region 构建窗口 [BUILD WINDOW]

        /// <inheritdoc />
        protected override void BuildWindow(VisualElement root)
        {
            if (!GameApp.IsAvailable<ISaveService>())
            {
                root.Add(DebuggerUI.CreateSectionTitle("Save Service"));
                root.Add(DebuggerUI.CreateHintLabel("Save service not ready (enter Play Mode and finish initialization)."));
                return;
            }

            VisualElement pipelineCard = AddSection(root, "PIPELINE");
            var handler = SaveServiceSettings.SaveBackend as SaveBackend;
            AddRow(pipelineCard, "Handler", handler != null ? handler.GetType().Name : "null");
            AddRow(pipelineCard, "Storage", handler != null ? handler.StorageBackend.GetType().Name : "null");
            AddRow(pipelineCard, "Compression", handler != null && handler.CompressionProvider != null ? handler.CompressionProvider.GetType().Name : "None");
            AddRow(pipelineCard, "Default Backend", SaveBackendIds.DisplayName(SaveServiceSettings.DefaultBackend));
            AddRow(pipelineCard, "Screenshot On Save", SaveServiceSettings.CaptureScreenshotOnSave.ToString());

            VisualElement controlCard = AddSection(root, "SELECTION");
            _folderField = new DropdownField("Folder");
            _folderField.RegisterValueChangedCallback(_ =>
            {
                _selectedFileName = null;
                RefreshSlotChoices();
                RefreshData();
            });
            controlCard.Add(_folderField);

            _slotField = new DropdownField("Slot");
            _slotField.RegisterValueChangedCallback(evt =>
            {
                _selectedFileName = evt.newValue;
                RefreshData();
            });
            controlCard.Add(_slotField);

            VisualElement dataCard = AddSection(root, "DETAIL");
            _dataRoot = dataCard;

            RefreshFolderChoices();
            RefreshSlotChoices();
            RefreshData();
        }

        #endregion

        #region 生命周期 [LIFECYCLE]

        /// <inheritdoc />
        public override void OnEnter()
        {
            _countdown = 0f;
        }

        /// <inheritdoc />
        public override void OnUpdate(float elapseSeconds, float realElapseSeconds)
        {
            _countdown -= realElapseSeconds;
            if (_countdown > 0f || _dataRoot == null)
            {
                return;
            }

            _countdown = REFRESH_INTERVAL;
            RefreshFolderChoices();
            RefreshSlotChoices();
            RefreshData();
        }

        #endregion

        #region 选择刷新 [CHOICES]

        /// <summary>当前选择的文件夹名（缺省默认存档文件夹）。</summary>
        private string SelectedFolder => _folderField == null || string.IsNullOrEmpty(_folderField.value)
            ? SaveServiceDefaults.DEFAULT_FOLDER_NAME
            : _folderField.value;

        /// <summary>
        /// 刷新文件夹选项（数据根目录枚举；默认文件夹恒在选项中，保持既有选择不失效）。
        /// </summary>
        private void RefreshFolderChoices()
        {
            if (_folderField == null)
            {
                return;
            }

            var choices = new List<string> { SaveServiceDefaults.DEFAULT_FOLDER_NAME };
            string rootDirectory = GameApp.Save.DetermineSavePath(string.Empty);
            if (!string.IsNullOrEmpty(rootDirectory) && Directory.Exists(rootDirectory))
            {
                string[] directories = Directory.GetDirectories(rootDirectory);
                for (int i = 0; i < directories.Length; i++)
                {
                    string folderName = Path.GetFileName(directories[i]);
                    if (!string.IsNullOrEmpty(folderName) && !choices.Contains(folderName))
                    {
                        choices.Add(folderName);
                    }
                }
            }

            string current = _folderField.value;
            _folderField.choices = choices;
            _folderField.value = choices.Contains(current) ? current : SaveServiceDefaults.DEFAULT_FOLDER_NAME;
            _folderField.SetEnabled(choices.Count > 0);
        }

        /// <summary>
        /// 刷新槽位选项（按当前文件夹枚举；保持既有选择不失效）。
        /// </summary>
        private void RefreshSlotChoices()
        {
            if (_slotField == null)
            {
                return;
            }

            SaveFileInfo[] files = GameApp.Save.GetSaveFiles(SelectedFolder);
            var choices = new List<string>(files.Length);
            for (int i = 0; i < files.Length; i++)
            {
                choices.Add(files[i].FileName);
            }

            string current = _selectedFileName;
            _slotField.choices = choices;
            _slotField.value = choices.Contains(current) ? current : null;
            _selectedFileName = _slotField.value;
            _slotField.SetEnabled(choices.Count > 0);
        }

        #endregion

        #region 数据区 [DATA]

        /// <summary>
        /// 重建数据区（选中槽位的概要/块表/元数据/截图 sidecar 状态）。
        /// </summary>
        private void RefreshData()
        {
            if (_dataRoot == null)
            {
                return;
            }

            _dataRoot.Clear();
            if (string.IsNullOrEmpty(_selectedFileName))
            {
                _dataRoot.Add(DebuggerUI.CreateHintLabel("No save slots in the current folder."));
                return;
            }

            string folderName = SelectedFolder;

            SaveFileInfo[] files = GameApp.Save.GetSaveFiles(folderName);
            for (int i = 0; i < files.Length; i++)
            {
                if (string.Equals(files[i].FileName, _selectedFileName, StringComparison.Ordinal))
                {
                    AddRow(_dataRoot, "Size", StringUtility.Format("{0} B", files[i].SizeBytes));
                    AddRow(_dataRoot, "Last Write", files[i].LastWriteTimeUtc.ToString("yyyy-MM-dd HH:mm:ss") + " UTC");
                    break;
                }
            }

            string directoryPath = GameApp.Save.DetermineSavePath(folderName);
            string screenshotPath = string.IsNullOrEmpty(directoryPath)
                ? null
                : Path.Combine(directoryPath, SaveScreenshotUtility.DetermineScreenshotFileName(_selectedFileName));
            AddRow(_dataRoot, "Screenshot Sidecar", screenshotPath != null && File.Exists(screenshotPath) ? "Yes" : "No");

            SaveResult<SaveMetadata> metadataResult = GameApp.Save.TryLoadMetadata(_selectedFileName, folderName);
            if (metadataResult.IsSuccess)
            {
                SaveMetadata metadata = metadataResult.Data;
                AddRow(_dataRoot, "Game Version", metadata.GameVersion ?? "-");
                AddRow(_dataRoot, "Save Version", metadata.SaveVersion.ToString());
                AddRow(_dataRoot, "Scene", metadata.SceneName ?? "-");
                AddRow(_dataRoot, "Play Time", metadata.PlayTimeTicks > 0L ? new TimeSpan(metadata.PlayTimeTicks).ToString() : "-");
                AddRow(_dataRoot, "Migrations", metadata.MigrationHistory != null ? metadata.MigrationHistory.Count.ToString() : "0");
            }

            SaveBlockInfo[] blocks = GameApp.Save.GetBlockInfos(_selectedFileName, folderName);
            if (blocks.Length == 0)
            {
                _dataRoot.Add(DebuggerUI.CreateHintLabel("No data blocks (or the file is corrupt / not ready)."));
                return;
            }

            for (int i = 0; i < blocks.Length; i++)
            {
                SaveBlockInfo block = blocks[i];
                if (block.Error != SaveError.None)
                {
                    // 坏块可视化：键不可读时以序号占位；结构性坏块元信息为零值仅报错误码
                    string title = block.Key ?? StringUtility.Format("<Corrupt block #{0}>", i);
                    string meta = StringUtility.Format("{0} | v{1} | {2} B",
                        SaveBackendIds.DisplayName(block.Backend), block.DataVersion, block.SizeBytes);
                    string content = block.HasMetadata
                        ? meta + " | " + block.Error
                        : StringUtility.Format("Structure unreadable | {0}", block.Error);
                    VisualElement row = DebuggerUI.CreateRow(title, content, BLOCK_TITLE_RATIO);
                    row.AddToClassList("dbg-text--danger");
                    _dataRoot.Add(row);
                    continue;
                }

                string rowContent = StringUtility.Format("{0} | v{1} | {2} B",
                    SaveBackendIds.DisplayName(block.Backend), block.DataVersion, block.SizeBytes);
                AddRow(_dataRoot, block.Key, rowContent, BLOCK_TITLE_RATIO);
            }
        }

        #endregion
    }
}
