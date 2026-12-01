using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using CueEditor.Core;
using CueEditor.Core.Albums;
using CueEditor.Core.Audio;
using CueEditor.Core.SongText;

namespace CueEditor;

public partial class MainForm : Form
{
    private CueWorkspace? workspace;
    private int selectedTrackIndex = -1;
    private CheckBox createBackupCheckBox = null!;

    public MainForm()
    {
        InitializeComponent();
        RefreshAll();
        InitializeBackupSetting();
    }

    private void InitializeBackupSetting()
    {
        createBackupCheckBox = new CheckBox
        {
            Text = "保存时创建备份(&B)",
            AccessibleName = "保存时创建备份",
            AccessibleDescription = "选择保存时是否用当前文档替换旧的备份文件。",
            AutoSize = true,
            Checked = true,
            Dock = DockStyle.Top,
            Padding = new Padding(2, 6, 2, 6),
            TabIndex = 0,
            UseVisualStyleBackColor = true
        };
        createBackupCheckBox.CheckedChanged += (_, _) =>
        {
            if (workspace != null)
            {
                workspace.CreateBackup = createBackupCheckBox.Checked;
            }
        };

        Controls.Add(createBackupCheckBox);
        createBackupCheckBox.BringToFront();
        UpdateEnabledState();
    }

    private void OpenDocument()
    {
        RunAction("打开", () =>
        {
            if (!ConfirmDiscardChanges())
            {
                SetStatus("打开已取消。当前文档保持打开状态。", isError: false);
                RestoreFocusAfterDialog();
                return;
            }

            using var dialog = new OpenFileDialog
            {
                Title = "打开 CUE 文档",
                Filter = "CUE 文件 (*.cue)|*.cue|所有文件 (*.*)|*.*",
                DefaultExt = "cue",
                AddExtension = true,
                CheckFileExists = true,
                ReadOnlyChecked = false
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("打开已取消。请选择“文件 > 打开”重试。");
                RestoreFocusAfterDialog();
                return;
            }

            var loaded = CueWorkspace.Load(dialog.FileName);
            workspace = loaded;
            workspace.CreateBackup = createBackupCheckBox.Checked;
            selectedTrackIndex = -1;
            RefreshAll();
            SetStatus($"已打开 {Path.GetFileName(workspace.FilePath)}。");
            RestoreFocusAfterDialog();
        });
    }

    private void SaveDocument()
    {
        RunAction("保存", () =>
        {
            var current = RequireWorkspace();
            if (string.IsNullOrEmpty(current.FilePath))
            {
                if (!TrySaveAsCore())
                {
                    SetStatus("保存已取消。请选择文件和编码以保存文档。", isError: true);
                }

                return;
            }

            current.Save();
            RefreshAll(selectedTrackIndex);
            SetStatus($"已保存 {Path.GetFileName(current.FilePath)}。");
            RestoreFocusAfterDialog();
        });
    }

    private void SaveDocumentAs()
    {
        RunAction("另存为", () =>
        {
            if (!TrySaveAsCore())
            {
                SetStatus("另存为已取消。文档保留当前名称和编码。");
            }
        });
    }

    private bool TrySaveAsCore()
    {
        var current = RequireWorkspace();
        var originalPath = current.FilePath;

        using var saveDialog = new SaveFileDialog
        {
            Title = "将 CUE 文档另存为",
            Filter = "CUE 文件 (*.cue)|*.cue|所有文件 (*.*)|*.*",
            FileName = string.IsNullOrEmpty(originalPath)
                ? "未命名.cue"
                : Path.GetFileName(originalPath),
            InitialDirectory = string.IsNullOrEmpty(originalPath)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(originalPath) ?? string.Empty,
            DefaultExt = "cue",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (saveDialog.ShowDialog(this) != DialogResult.OK)
        {
            SetStatus("另存为已取消：尚未选择文件。");
            RestoreFocusAfterDialog();
            return false;
        }

        using var encodingDialog = new EncodingDialog(current.Encoding);
        if (encodingDialog.ShowDialog(this) != DialogResult.OK)
        {
            SetStatus("另存为已取消：尚未选择编码。原始文件未更改。");
            RestoreFocusAfterDialog();
            return false;
        }

        current.SaveAs(saveDialog.FileName, encodingDialog.SelectedEncoding, createBackupCheckBox.Checked);
        RefreshAll(selectedTrackIndex);
        SetStatus($"已另存为 {Path.GetFileName(current.FilePath)}，编码为 {current.Encoding.Name}。");
        RestoreFocusAfterDialog();
        return true;
    }

    private bool ConfirmDiscardChanges()
    {
        if (workspace == null || !workspace.IsDirty)
        {
            return true;
        }

        var confirmation = MessageBox.Show(
            this,
            "文档有未保存的更改。是否在继续之前保存？",
            "未保存的更改",
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button3);

        return confirmation switch
        {
            DialogResult.Yes => SaveBeforeContinuing(),
            DialogResult.No => true,
            _ => false
        };
    }

    private bool SaveBeforeContinuing()
    {
        try
        {
            var current = RequireWorkspace();
            if (string.IsNullOrEmpty(current.FilePath))
            {
                return TrySaveAsCore();
            }

            current.Save();
            RefreshAll(selectedTrackIndex);
            SetStatus($"已保存 {Path.GetFileName(current.FilePath)}。");
            RestoreFocusAfterDialog();
            return true;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            ReportError("保存", error);
            return false;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason != CloseReason.WindowsShutDown && workspace is { IsDirty: true })
        {
            if (!ConfirmDiscardChanges())
            {
                e.Cancel = true;
                SetStatus("关闭已取消。请先保存或放弃未保存的更改。");
                RestoreFocusAfterDialog();
                return;
            }
        }

        base.OnFormClosing(e);
    }

    private void ImportSongText()
    {
        RunAction("导入歌曲说明", () =>
        {
            using var dialog = new SongTextImportDialog();
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("导入歌曲说明已取消。文档未更改。");
                RestoreFocusAfterDialog();
                return;
            }

            var entries = dialog.Entries;
            var audioPath = string.IsNullOrWhiteSpace(dialog.AudioFilePath)
                ? null
                : dialog.AudioFilePath;
            var fileName = Path.GetFileName(dialog.SourceFilePath);

            switch (dialog.Mode)
            {
                case SongTextImportMode.NewDraft:
                {
                    if (!ConfirmDiscardChanges())
                    {
                        SetStatus("导入歌曲说明已取消。当前文档保持打开状态。");
                        RestoreFocusAfterDialog();
                        return;
                    }

                    var draft = SongTextImporter.CreateDraft(entries, audioPath!);
                    workspace = CueWorkspace.FromDraft(draft);
                    workspace.CreateBackup = createBackupCheckBox.Checked;

                    // 音频元数据是辅助信息：读取失败不应阻断草稿导入。
                    var audioStatusSuffix = string.Empty;
                    try
                    {
                        var service = CreateAudioMetadataService();
                        var audioInfo = service.Read(audioPath!);
                        workspace.AttachAudio(audioInfo);
                        audioStatusSuffix = $"，音频时长 {FormatDuration(audioInfo.Duration)}";
                    }
                    catch (Exception error) when (error is not OperationCanceledException)
                    {
                        audioStatusSuffix = "；音频元数据读取失败，时长未知。";
                    }

                    selectedTrackIndex = -1;
                    RefreshAll();
                    SetStatus($"已从 {fileName} 生成新 CUE 草稿：{entries.Count} 首曲目{audioStatusSuffix}。");
                    break;
                }
                case SongTextImportMode.ReplaceTracks:
                {
                    if (!ConfirmDiscardChanges())
                    {
                        SetStatus("导入歌曲说明已取消。当前文档保持打开状态。");
                        RestoreFocusAfterDialog();
                        return;
                    }

                    var current = RequireWorkspace();
                    current.ImportSongText(entries, SongTextImportMode.ReplaceTracks, audioPath);
                    RefreshAll(-1);
                    SetStatus($"已用 {fileName} 替换曲目列表：{entries.Count} 首曲目。");
                    break;
                }
                default:
                {
                    var current = RequireWorkspace();
                    current.ImportSongText(entries, SongTextImportMode.PatchTracks, audioPath);
                    RefreshAll(-1);
                    SetStatus($"已从 {fileName} 修补曲目：共处理 {entries.Count} 首歌曲。");
                    break;
                }
            }

            RestoreFocusAfterDialog();
        });
    }

    private void BatchImportFolders()
    {
        RunAction("批量导入文件夹", () =>
        {
            var currentPath = workspace?.FilePath;
            using var dialog = new AlbumFolderImportDialog(
                string.IsNullOrEmpty(currentPath) ? null : currentPath,
                createBackupCheckBox.Checked);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("批量导入文件夹已取消。文档未更改。");
                RestoreFocusAfterDialog();
                return;
            }

            var results = dialog.Results;
            var patched = results.Count(item => item.Outcome == AlbumFolderOutcome.Patched);
            var skipped = results.Count(item => item.Outcome == AlbumFolderOutcome.Skipped);
            var failed = results.Count(item => item.Outcome == AlbumFolderOutcome.Failed);
            var summary = $"批量导入完成：成功 {patched} 个，跳过 {skipped} 个，失败 {failed} 个。";
            var patchedResult = results.FirstOrDefault(item =>
                item.Outcome == AlbumFolderOutcome.Patched
                && !string.IsNullOrWhiteSpace(item.CueFilePath));

            if (patchedResult == null)
            {
                SetStatus(summary);
                RestoreFocusAfterDialog();
                return;
            }

            if (patched > 1)
            {
                SetStatus(summary + " 已保留当前文档；请使用“文件 > 打开”查看各个导入结果。");
                RestoreFocusAfterDialog();
                return;
            }

            if (!ConfirmDiscardChanges())
            {
                SetStatus(summary + " 打开导入结果已取消，当前文档保持不变。");
                RestoreFocusAfterDialog();
                return;
            }

            var loaded = CueWorkspace.Load(patchedResult.CueFilePath);
            workspace = loaded;
            workspace.CreateBackup = createBackupCheckBox.Checked;
            selectedTrackIndex = -1;
            RefreshAll();
            SetStatus($"{summary} 已打开 {Path.GetFileName(workspace.FilePath)}。");
            RestoreFocusAfterDialog(trackList);
        });
    }

    private void ImportAudio()
    {
        RunAction("从音频新建", () =>
        {
            if (!ConfirmDiscardChanges())
            {
                SetStatus("从音频新建已取消。当前文档保持打开状态。");
                RestoreFocusAfterDialog();
                return;
            }

            using var dialog = new OpenFileDialog
            {
                Title = "选择音频文件以生成 CUE 草稿",
                Filter = "常见音频文件|*.wav;*.flac;*.mp3;*.m4a;*.aac;*.ogg;*.oga;*.ape;*.wv|所有文件 (*.*)|*.*",
                CheckFileExists = true
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("从音频新建已取消。请选择“文件 > 从音频新建”重试。");
                RestoreFocusAfterDialog();
                return;
            }

            var audioPath = dialog.FileName;
            var service = CreateAudioMetadataService();
            var audioInfo = service.Read(audioPath);
            var draft = CueWorkspace.FromAudio(audioInfo);
            workspace = draft;
            workspace.CreateBackup = createBackupCheckBox.Checked;
            selectedTrackIndex = -1;
            RefreshAll();
            SetStatus($"已从音频新建草稿：{Path.GetFileName(audioPath)}，时长 {FormatDuration(audioInfo.Duration)}。");
            RestoreFocusAfterDialog();
        });
    }

    private AudioMetadataService CreateAudioMetadataService()
    {
        var store = new AudioSettingsStore(AudioSettingsStore.GetDefaultPath());
        var settings = store.Load();
        var ffprobePath = (settings.FFprobePath ?? string.Empty).Trim();
        FFProbeAudioMetadataReader? ffprobeReader = null;
        if (!string.IsNullOrEmpty(ffprobePath))
        {
            ffprobeReader = new FFProbeAudioMetadataReader(ffprobePath, new FFProbeProcessRunner());
        }

        return new AudioMetadataService(new TagLibAudioMetadataReader(), ffprobeReader);
    }

    private void OpenAudioSettings()
    {
        RunAction("音频设置", () =>
        {
            var storePath = AudioSettingsStore.GetDefaultPath();
            var store = new AudioSettingsStore(storePath);
            var settings = store.Load();

            using var dialog = new AudioSettingsDialog(settings.FFprobePath);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("音频设置未更改。");
                RestoreFocusAfterDialog();
                return;
            }

            var trimmed = dialog.FFprobePath.Trim();
            store.Save(new AudioSettings { FFprobePath = trimmed });
            SetStatus(string.IsNullOrEmpty(trimmed)
                ? "已清除 ffprobe 路径。"
                : $"已保存 ffprobe 路径：{trimmed}。");
            RestoreFocusAfterDialog();
        });
    }

    private CueWorkspace RequireWorkspace()
    {
        return workspace ?? throw new InvalidOperationException(
            "请先打开 CUE 文档。请选择“文件 > 打开”以选择 CUE 文件。");
    }
}