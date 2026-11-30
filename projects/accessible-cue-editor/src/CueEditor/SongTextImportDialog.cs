using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using CueEditor.Core;
using CueEditor.Core.SongText;

namespace CueEditor;

internal sealed class SongTextImportDialog : Form
{
    private const string HelpText =
        "支持 TXT（空行分块或编号行，含“唱片曲目：”专辑说明模版）、LRC（时间戳）、" +
        "CSV 和 TSV（表头或固定列序）。导入前请核对预览列表。" +
        "修补模式只更新已提供的字段，其余曲目内容保持不变。";

    private readonly TextBox fileTextBox;
    private readonly ComboBox formatComboBox;
    private readonly TextBox encodingTextBox;
    private readonly RadioButton patchModeButton;
    private readonly RadioButton replaceModeButton;
    private readonly RadioButton newDraftModeButton;
    private readonly TextBox audioTextBox;
    private readonly TextBox helpTextBox;
    private readonly ListView previewList;
    private readonly TextBox parseStatusTextBox;
    private readonly Button okButton;

    private string? songFileText;
    private IReadOnlyList<SongTextEntry> entries = new List<SongTextEntry>();
    private IReadOnlyList<SongTextIssue> issues = new List<SongTextIssue>();

    public IReadOnlyList<SongTextEntry> Entries => entries;
    public SongTextImportMode Mode { get; private set; }
    public string AudioFilePath { get; private set; } = string.Empty;
    public string SourceFilePath { get; private set; } = string.Empty;

    public SongTextImportDialog()
    {
        Text = "导入歌曲说明";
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

        var fileLabel = CreateLabel("歌曲说明文件(&F)", "歌曲说明文件", 0);
        fileTextBox = new TextBox
        {
            AccessibleName = "歌曲说明文件",
            ReadOnly = true,
            Width = 320,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 1
        };

        var browseButton = new Button
        {
            Text = "浏览...(&B)",
            AccessibleName = "浏览歌曲说明文件",
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 2
        };
        browseButton.Click += (_, _) => BrowseSongFile();

        var formatLabel = CreateLabel("格式(&T)", "歌曲说明格式", 1);
        formatComboBox = new ComboBox
        {
            AccessibleName = "歌曲说明格式",
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 320,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 4
        };
        formatComboBox.Items.Add("自动（按扩展名）");
        formatComboBox.Items.Add("TXT（文本文档）");
        formatComboBox.Items.Add("LRC（歌词）");
        formatComboBox.Items.Add("CSV（逗号分隔）");
        formatComboBox.Items.Add("TSV（制表符分隔）");
        formatComboBox.SelectedIndex = 0;
        formatComboBox.SelectedIndexChanged += (_, _) => ReparseIfLoaded();

        var encodingLabel = CreateLabel("检测到的编码(&E)", "检测到的编码", 2);
        encodingTextBox = new TextBox
        {
            AccessibleName = "检测到的编码",
            ReadOnly = true,
            Text = "尚未读取文件。",
            Width = 320,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 5
        };

        var modeLabel = CreateLabel("导入模式(&M)", "导入模式", 3);
        var modePanel = new FlowLayoutPanel
        {
            AccessibleName = "导入模式",
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 6
        };
        patchModeButton = new RadioButton
        {
            Text = "修补现有曲目（保留未提供的字段）(&P)",
            AccessibleName = "修补现有曲目",
            Checked = true,
            AutoSize = true,
            Margin = new Padding(0, 0, 3, 3),
            TabIndex = 0,
            UseVisualStyleBackColor = true
        };
        replaceModeButton = new RadioButton
        {
            Text = "替换曲目列表（清除现有曲目后重建）(&R)",
            AccessibleName = "替换曲目列表",
            AutoSize = true,
            Margin = new Padding(0, 0, 3, 3),
            TabIndex = 1,
            UseVisualStyleBackColor = true
        };
        newDraftModeButton = new RadioButton
        {
            Text = "生成新 CUE 草稿（需要音频文件路径）(&D)",
            AccessibleName = "生成新 CUE 草稿",
            AutoSize = true,
            Margin = new Padding(0, 0, 3, 3),
            TabIndex = 2,
            UseVisualStyleBackColor = true
        };
        modePanel.Controls.Add(patchModeButton);
        modePanel.Controls.Add(replaceModeButton);
        modePanel.Controls.Add(newDraftModeButton);

        var audioLabel = CreateLabel("音频文件路径(&A)", "音频文件路径", 4);
        audioTextBox = new TextBox
        {
            AccessibleName = "音频文件路径",
            AccessibleDescription = "生成新草稿时必需；修补或替换现有文档时，用于匹配 FILE 段或新增 FILE。",
            Width = 240,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 8
        };
        var audioBrowseButton = new Button
        {
            Text = "浏览...(&O)",
            AccessibleName = "浏览音频文件",
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 9
        };
        audioBrowseButton.Click += (_, _) => BrowseAudioFile();

        helpTextBox = new TextBox
        {
            AccessibleName = "导入说明",
            Text = HelpText,
            ReadOnly = true,
            Multiline = true,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.ControlText,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 10,
            TabStop = true,
            Height = 52
        };

        previewList = new ListView
        {
            AccessibleName = "歌曲预览",
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            Size = new Size(560, 200),
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 11
        };
        previewList.Columns.Add("序号", 50, HorizontalAlignment.Left);
        previewList.Columns.Add("标题", 180, HorizontalAlignment.Left);
        previewList.Columns.Add("表演者", 130, HorizontalAlignment.Left);
        previewList.Columns.Add("开始时间", 90, HorizontalAlignment.Left);
        previewList.Columns.Add("源行", 60, HorizontalAlignment.Left);

        parseStatusTextBox = new TextBox
        {
            AccessibleName = "解析结果",
            ReadOnly = true,
            Multiline = true,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.ControlText,
            Text = "尚未读取歌曲说明文件。",
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 12,
            TabStop = true,
            Height = 52
        };

        okButton = new Button
        {
            Text = "导入(&I)",
            AccessibleName = "导入",
            AutoSize = true,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 13
        };
        okButton.Click += (_, _) => ConfirmImport();

        var cancelButton = new Button
        {
            Text = "取消",
            AccessibleName = "取消",
            AutoSize = true,
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 14
        };

        // 不设置 AcceptButton：预览列表或文本框中按 Enter 不得触发导入。
        CancelButton = cancelButton;

        layout.Controls.Add(fileLabel, 0, 0);
        layout.Controls.Add(fileTextBox, 1, 0);
        layout.Controls.Add(browseButton, 2, 0);
        layout.Controls.Add(formatLabel, 0, 1);
        layout.Controls.Add(formatComboBox, 1, 1);
        layout.Controls.Add(encodingLabel, 0, 2);
        layout.Controls.Add(encodingTextBox, 1, 2);
        layout.Controls.Add(modeLabel, 0, 3);
        layout.Controls.Add(modePanel, 1, 3);
        layout.Controls.Add(audioLabel, 0, 4);
        layout.Controls.Add(audioTextBox, 1, 4);
        layout.Controls.Add(audioBrowseButton, 2, 4);
        layout.Controls.Add(helpTextBox, 0, 5);
        layout.SetColumnSpan(helpTextBox, 3);
        layout.Controls.Add(previewList, 0, 6);
        layout.SetColumnSpan(previewList, 3);
        layout.Controls.Add(parseStatusTextBox, 0, 7);
        layout.SetColumnSpan(parseStatusTextBox, 3);
        layout.Controls.Add(okButton, 1, 8);
        layout.Controls.Add(cancelButton, 2, 8);

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Controls.Add(layout);

        browseButton.Select();
    }

    private static Label CreateLabel(string text, string accessibleName, int tabIndex)
    {
        return new Label
        {
            Text = text,
            AccessibleName = accessibleName,
            AutoSize = true,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = tabIndex
        };
    }

    private void BrowseSongFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择歌曲说明文件",
            Filter = "歌曲说明文件|*.txt;*.lrc;*.csv;*.tsv|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            parseStatusTextBox.Text = "已取消选择文件。";
            return;
        }

        try
        {
            var file = SongTextStorage.Read(dialog.FileName);
            songFileText = file.Text;
            fileTextBox.Text = dialog.FileName;
            encodingTextBox.Text = file.Encoding.Name;
            Reparse();
            parseStatusTextBox.Focus();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            songFileText = null;
            parseStatusTextBox.Text = "错误：读取文件失败。" + error.Message;
        }
    }

    private void BrowseAudioFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择音频文件",
            Filter = "常见音频文件|*.wav;*.flac;*.mp3;*.m4a;*.aac;*.ogg;*.oga;*.ape;*.wv|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            audioTextBox.Text = dialog.FileName;
            audioTextBox.Focus();
        }
    }

    private SongTextFormat ResolveFormat()
    {
        switch (formatComboBox.SelectedIndex)
        {
            case 1:
                return SongTextFormat.Txt;
            case 2:
                return SongTextFormat.Lrc;
            case 3:
                return SongTextFormat.Csv;
            case 4:
                return SongTextFormat.Tsv;
            default:
                return SongTextParsers.TryResolveFromExtension(
                    Path.GetExtension(fileTextBox.Text),
                    out var resolved)
                    ? resolved
                    : SongTextFormat.Txt;
        }
    }

    private void ReparseIfLoaded()
    {
        if (songFileText != null)
        {
            Reparse();
        }
    }

    private void Reparse()
    {
        if (songFileText == null) return;

        var parser = SongTextParsers.Resolve(ResolveFormat());
        var result = parser.Parse(songFileText);
        entries = result.Entries;
        issues = result.Issues;

        previewList.BeginUpdate();
        previewList.Items.Clear();
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            var item = new ListViewItem((index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))
            {
                SubItems =
                {
                    entry.Title,
                    entry.Performer,
                    entry.StartTime ?? "未提供",
                    entry.SourceLineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)
                }
            };
            previewList.Items.Add(item);
        }

        previewList.EndUpdate();
        previewList.AccessibleDescription = entries.Count == 0
            ? "没有解析到歌曲。"
            : entries.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 首歌曲。";

        var warnings = issues.Count(issue => issue.Severity == SongTextIssueSeverity.Warning);
        var errors = issues.Count(issue => issue.Severity == SongTextIssueSeverity.Error);
        var summary = $"解析完成：{entries.Count} 首，{warnings} 个警告，{errors} 个错误。";
        if (result.AlbumTitle.Length > 0 || result.AlbumPerformer.Length > 0)
        {
            summary += $" 专辑标题：{result.AlbumTitle}；专辑表演者：{result.AlbumPerformer}。";
        }

        if (issues.Count > 0)
        {
            summary += Environment.NewLine + string.Join(
                Environment.NewLine,
                issues.Take(6).Select(issue =>
                    $"{issue.Code} 第 {issue.LineNumber} 行：{issue.Message}"));
            if (issues.Count > 6)
            {
                summary += $"{Environment.NewLine}…其余 {issues.Count - 6} 条未显示。";
            }
        }

        parseStatusTextBox.Text = summary;
    }

    private void ConfirmImport()
    {
        if (entries.Count == 0)
        {
            parseStatusTextBox.Text = "错误：请先选择歌曲说明文件，并确认解析到至少一首歌曲。";
            parseStatusTextBox.Focus();
            return;
        }

        if (ResolveMode() == SongTextImportMode.NewDraft
            && audioTextBox.Text.Trim().Length == 0)
        {
            parseStatusTextBox.Text = "错误：生成新 CUE 草稿需要音频文件路径。请提供音频文件后重试。";
            audioTextBox.Focus();
            return;
        }

        Mode = ResolveMode();
        AudioFilePath = audioTextBox.Text.Trim();
        SourceFilePath = fileTextBox.Text;
        DialogResult = DialogResult.OK;
        Close();
    }

    private SongTextImportMode ResolveMode()
    {
        if (patchModeButton.Checked) return SongTextImportMode.PatchTracks;
        if (replaceModeButton.Checked) return SongTextImportMode.ReplaceTracks;
        return SongTextImportMode.NewDraft;
    }
}
