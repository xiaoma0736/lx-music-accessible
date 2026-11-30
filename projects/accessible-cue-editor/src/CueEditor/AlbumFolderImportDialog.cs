using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using CueEditor.Core.Albums;

namespace CueEditor;

internal sealed class AlbumFolderImportDialog : Form
{
    private const string HelpText =
        "扫描专辑文件夹并批量修补：每个文件夹需要恰好一个 CUE 和一个歌曲说明文件" +
        "（TXT/LRC/CSV/TSV），多个或缺失时跳过并说明原因。" +
        "修补会直接保存回 CUE 文件，原文件按备份设置生成 .bak。" +
        "当前打开文档所在的文件夹会被跳过，以免覆盖未保存的更改。";

    private readonly TextBox folderTextBox;
    private readonly CheckBox includeSubCheckBox;
    private readonly ListView folderList;
    private readonly TextBox summaryTextBox;
    private readonly Button okButton;

    private readonly string? currentDocumentPath;
    private readonly bool createBackup;
    private IReadOnlyList<AlbumFolderInfo> folders = new List<AlbumFolderInfo>();
    private string scanRoot = string.Empty;

    public IReadOnlyList<AlbumFolderImportResult> Results { get; private set; }
        = new List<AlbumFolderImportResult>();

    public AlbumFolderImportDialog(string? currentDocumentPath, bool createBackup)
    {
        this.currentDocumentPath = string.IsNullOrWhiteSpace(currentDocumentPath)
            ? null
            : Path.GetFullPath(currentDocumentPath);
        this.createBackup = createBackup;

        Text = "批量导入文件夹";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
            TabStop = false
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var folderLabel = new Label
        {
            Text = "专辑文件夹(&F)",
            AccessibleName = "专辑文件夹",
            AutoSize = true,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 0
        };
        folderTextBox = new TextBox
        {
            AccessibleName = "专辑文件夹",
            AccessibleDescription = "输入或浏览包含 CUE、歌曲说明和音频文件的专辑根文件夹。",
            Width = 340,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 1
        };
        var browseButton = new Button
        {
            Text = "浏览...(&B)",
            AccessibleName = "浏览文件夹",
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 2
        };
        browseButton.Click += (_, _) => BrowseFolder();

        includeSubCheckBox = new CheckBox
        {
            Text = "包含子文件夹(&S)",
            AccessibleName = "包含子文件夹",
            Checked = true,
            AutoSize = true,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 3,
            UseVisualStyleBackColor = true
        };
        var scanButton = new Button
        {
            Text = "扫描(&C)",
            AccessibleName = "扫描文件夹",
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 4
        };
        scanButton.Click += (_, _) => Scan();

        folderList = new ListView
        {
            AccessibleName = "文件夹列表",
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            Size = new Size(600, 220),
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 5
        };
        folderList.Columns.Add("文件夹", 300, HorizontalAlignment.Left);
        folderList.Columns.Add("CUE", 50, HorizontalAlignment.Left);
        folderList.Columns.Add("歌曲说明", 80, HorizontalAlignment.Left);
        folderList.Columns.Add("音频", 50, HorizontalAlignment.Left);
        folderList.Columns.Add("结果", 240, HorizontalAlignment.Left);

        summaryTextBox = new TextBox
        {
            AccessibleName = "扫描结果",
            ReadOnly = true,
            Multiline = true,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.ControlText,
            Text = "尚未扫描。请选择专辑文件夹后执行扫描。",
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 6,
            TabStop = true,
            Height = 52
        };

        var helpTextBox = new TextBox
        {
            AccessibleName = "批量导入说明",
            Text = HelpText,
            ReadOnly = true,
            Multiline = true,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.ControlText,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 7,
            TabStop = true,
            Height = 68
        };

        okButton = new Button
        {
            Text = "导入(&I)",
            AccessibleName = "导入",
            AutoSize = true,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 8
        };
        okButton.Click += (_, _) => ConfirmImport();

        var cancelButton = new Button
        {
            Text = "取消",
            AccessibleName = "取消",
            AutoSize = true,
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 9
        };

        CancelButton = cancelButton;

        layout.Controls.Add(folderLabel, 0, 0);
        layout.Controls.Add(folderTextBox, 1, 0);
        layout.Controls.Add(browseButton, 2, 0);
        layout.Controls.Add(includeSubCheckBox, 0, 1);
        layout.SetColumnSpan(includeSubCheckBox, 2);
        layout.Controls.Add(scanButton, 2, 1);
        layout.Controls.Add(folderList, 0, 2);
        layout.SetColumnSpan(folderList, 3);
        layout.Controls.Add(summaryTextBox, 0, 3);
        layout.SetColumnSpan(summaryTextBox, 3);
        layout.Controls.Add(helpTextBox, 0, 4);
        layout.SetColumnSpan(helpTextBox, 3);
        layout.Controls.Add(okButton, 1, 5);
        layout.Controls.Add(cancelButton, 2, 5);

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Controls.Add(layout);

        folderTextBox.Select();
    }

    private void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择包含专辑文件的根文件夹。",
            ShowNewFolderButton = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            folderTextBox.Text = dialog.SelectedPath;
            folderTextBox.Focus();
        }
    }

    private void Scan()
    {
        var path = folderTextBox.Text.Trim();
        if (path.Length == 0)
        {
            summaryTextBox.Text = "错误：请先输入或选择专辑文件夹。";
            folderTextBox.Focus();
            return;
        }

        List<AlbumFolderInfo> scanned;
        try
        {
            scanned = AlbumFolderScanner.Scan(path, includeSubCheckBox.Checked).ToList();
        }
        catch (Exception error) when (error is ArgumentException or DirectoryNotFoundException
            or UnauthorizedAccessException or IOException)
        {
            summaryTextBox.Text = "错误：扫描失败。" + error.Message;
            return;
        }

        scanRoot = Path.GetFullPath(path);
        folders = scanned;
        folderList.BeginUpdate();
        folderList.Items.Clear();
        foreach (var folder in scanned)
        {
            var item = new ListViewItem(GetDisplayPath(folder.Directory))
            {
                SubItems =
                {
                    folder.CueFiles.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    folder.SongTextFiles.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    folder.AudioFiles.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    DescribeReadiness(folder)
                }
            };
            folderList.Items.Add(item);
        }

        folderList.EndUpdate();

        var ready = scanned.Count(IsProcessable);
        var skipped = scanned.Count - ready;
        summaryTextBox.Text = $"扫描完成：找到 {scanned.Count} 个文件夹，可处理 {ready} 个，跳过 {skipped} 个。";
        summaryTextBox.Focus();
    }

    private bool IsCurrentDocumentFolder(AlbumFolderInfo folder)
    {
        return currentDocumentPath != null
            && folder.CueFiles.Any(cue => string.Equals(
                Path.GetFullPath(cue),
                currentDocumentPath,
                StringComparison.OrdinalIgnoreCase));
    }

    private bool IsProcessable(AlbumFolderInfo folder)
    {
        return folder.Readiness == AlbumFolderReadiness.Ready && !IsCurrentDocumentFolder(folder);
    }

    private string DescribeReadiness(AlbumFolderInfo folder)
    {
        if (IsCurrentDocumentFolder(folder))
        {
            return "跳过：当前文档已打开";
        }

        return folder.Readiness switch
        {
            AlbumFolderReadiness.Ready => "可处理",
            AlbumFolderReadiness.MissingCue => "缺 CUE 文件",
            AlbumFolderReadiness.MultipleCues => "多个 CUE 文件",
            AlbumFolderReadiness.MissingSongText => "缺歌曲说明文件",
            AlbumFolderReadiness.MultipleSongTexts => "多个歌曲说明文件",
            _ => "未知状态"
        };
    }

    private string GetDisplayPath(string directory)
    {
        if (string.Equals(directory, scanRoot, StringComparison.OrdinalIgnoreCase))
        {
            return "(根文件夹)";
        }

        var relative = directory.Substring(scanRoot.Length).TrimStart('\\', '/');
        return relative.Length == 0 ? directory : relative;
    }

    private void ConfirmImport()
    {
        if (folders.Count == 0)
        {
            summaryTextBox.Text = "错误：请先扫描文件夹，并确认至少一个可处理的文件夹。";
            folderTextBox.Focus();
            return;
        }

        var targets = folders.Where(IsProcessable).ToList();
        if (targets.Count == 0)
        {
            summaryTextBox.Text = "错误：没有可处理的文件夹。请查看文件夹列表中的原因。";
            folderList.Focus();
            return;
        }

        var results = new List<AlbumFolderImportResult>();
        folderList.BeginUpdate();
        for (var index = 0; index < folders.Count; index++)
        {
            var folder = folders[index];
            var row = folderList.Items[index];
            if (!IsProcessable(folder))
            {
                continue;
            }

            var result = AlbumFolderImporter.Process(folder, createBackup);
            results.Add(result);
            row.SubItems[4].Text = result.Message;
        }

        folderList.EndUpdate();
        Results = results;

        var patched = results.Count(item => item.Outcome == AlbumFolderOutcome.Patched);
        var skipped = results.Count(item => item.Outcome == AlbumFolderOutcome.Skipped);
        var failed = results.Count(item => item.Outcome == AlbumFolderOutcome.Failed);
        summaryTextBox.Text =
            $"批量导入完成：成功 {patched} 个，跳过 {skipped} 个，失败 {failed} 个。详情见文件夹列表的结果列。";
        summaryTextBox.Focus();

        DialogResult = DialogResult.OK;
        Close();
    }
}
