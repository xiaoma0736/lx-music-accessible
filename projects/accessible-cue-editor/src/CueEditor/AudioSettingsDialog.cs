using System;
using System.IO;
using System.Windows.Forms;
using CueEditor.Core.Audio;

namespace CueEditor;

internal sealed class AudioSettingsDialog : Form
{
    private const string HelpText =
        "ffprobe 仅作为 TagLib# 无法读取音频元数据时的可选回退。" +
        "如不需要，可留空。配置后可在“文件 > 音频设置”中再次修改。";

    private readonly TextBox pathTextBox;
    private readonly TextBox helpTextBox;
    private readonly Button browseButton;
    private readonly Button clearButton;
    private readonly Button okButton;
    private readonly Button cancelButton;

    public string FFprobePath { get; private set; }

    public AudioSettingsDialog(string currentPath)
    {
        FFprobePath = currentPath ?? string.Empty;

        Text = "音频设置";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        KeyPreview = true;
        AcceptButton = null; // set after buttons exist
        CancelButton = null;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 5,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
            TabStop = false
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var pathLabel = new Label
        {
            Text = "ffprobe 路径（可选）(&P)",
            AccessibleName = "ffprobe 路径",
            AutoSize = true,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 0
        };

        pathTextBox = new TextBox
        {
            AccessibleName = "ffprobe 路径",
            AccessibleDescription = "可选的 ffprobe 可执行文件路径，留空表示不使用回退。",
            Text = FFprobePath,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 1
        };

        browseButton = new Button
        {
            Text = "浏览...(&B)",
            AccessibleName = "浏览",
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 2
        };
        browseButton.Click += (_, _) => BrowseForFFprobe();

        clearButton = new Button
        {
            Text = "清除(&C)",
            AccessibleName = "清除 ffprobe 路径",
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 3
        };
        clearButton.Click += (_, _) =>
        {
            pathTextBox.Text = string.Empty;
            pathTextBox.Focus();
        };

        helpTextBox = new TextBox
        {
            AccessibleName = "ffprobe 帮助",
            Text = HelpText,
            ReadOnly = true,
            Multiline = true,
            BackColor = System.Drawing.SystemColors.Window,
            ForeColor = System.Drawing.SystemColors.ControlText,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 4,
            TabStop = true,
            Height = 60
        };

        okButton = new Button
        {
            Text = "确定",
            AccessibleName = "确定",
            AutoSize = true,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 5
        };
        okButton.Click += (_, _) =>
        {
            FFprobePath = pathTextBox.Text;
            DialogResult = DialogResult.OK;
            Close();
        };

        cancelButton = new Button
        {
            Text = "取消",
            AccessibleName = "取消",
            AutoSize = true,
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 6
        };

        AcceptButton = okButton;
        CancelButton = cancelButton;

        layout.Controls.Add(pathLabel, 0, 0);
        layout.Controls.Add(pathTextBox, 1, 0);
        layout.Controls.Add(browseButton, 2, 0);
        layout.Controls.Add(clearButton, 1, 1);
        layout.Controls.Add(helpTextBox, 0, 2);
        layout.SetColumnSpan(helpTextBox, 3);
        layout.Controls.Add(okButton, 1, 3);
        layout.Controls.Add(cancelButton, 2, 3);

        Controls.Add(layout);

        pathTextBox.Select(pathTextBox.TextLength, 0);
    }

    private void BrowseForFFprobe()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 ffprobe 可执行文件",
            Filter = "ffprobe 可执行文件|ffprobe.exe|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            pathTextBox.Text = dialog.FileName;
            pathTextBox.Focus();
        }
    }
}