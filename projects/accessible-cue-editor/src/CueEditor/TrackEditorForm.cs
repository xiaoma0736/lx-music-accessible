using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CueEditor.Core;

namespace CueEditor;

internal sealed class TrackEditorForm : Form
{
    private const string TimeExample = "mm:ss:ff";

    private static readonly string[] TrackTypes =
    {
        "AUDIO",
        "MODE1/2352",
        "MODE2/2352"
    };

    private readonly NumericUpDown trackNumberText;
    private readonly ComboBox trackTypeText;
    private readonly TextBox titleText;
    private readonly TextBox performerText;
    private readonly TextBox songwriterText;
    private readonly TextBox index00Text;
    private readonly TextBox index01Text;

    public CueTrackEdit EditedTrack { get; private set; } = null!;

    public TrackEditorForm(CueTrackEdit trackEdit)
    {
        if (trackEdit == null)
        {
            throw new ArgumentNullException(nameof(trackEdit));
        }

        Text = "曲目编辑器";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var layout = new TableLayoutPanel
        {
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
            TabStop = false
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var trackNumberLabel = CreateLabel("曲目编号(&N)");
        trackNumberText = new NumericUpDown
        {
            AccessibleName = "曲目编号",
            Minimum = 1,
            Maximum = 99,
            Hexadecimal = false,
            TextAlign = HorizontalAlignment.Left,
            Value = ConstrainTrackNumber(trackEdit.TrackNumber),
            Width = 100,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 1
        };

        var trackTypeLabel = CreateLabel("曲目类型(&T)");
        trackTypeText = new ComboBox
        {
            AccessibleName = "曲目类型",
            DropDownStyle = ComboBoxStyle.DropDownList,
            FormattingEnabled = true,
            Width = 180,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 3
        };
        trackTypeText.Items.AddRange(TrackTypes);
        trackTypeText.SelectedItem = TrackTypes.FirstOrDefault(type =>
            string.Equals(type, trackEdit.TrackType, StringComparison.OrdinalIgnoreCase))
            ?? TrackTypes[0];

        var titleLabel = CreateLabel("标题(&I)");
        titleText = CreateText("标题", trackEdit.Title, 5, 320);

        var performerLabel = CreateLabel("表演者(&P)");
        performerText = CreateText("表演者", trackEdit.Performer, 7, 320);

        var songwriterLabel = CreateLabel("词曲作者(&W)");
        songwriterText = CreateText("词曲作者", trackEdit.Songwriter, 9, 320);

        var index00Label = CreateLabel("INDEX &00");
        index00Text = CreateText("INDEX 00", trackEdit.Index00, 11, 140);

        var index01Label = CreateLabel("INDEX &01");
        index01Text = CreateText("INDEX 01", trackEdit.Index01, 13, 140);

        var okButton = new Button
        {
            Text = "确定",
            AccessibleName = "确定",
            AutoSize = true,
            DialogResult = DialogResult.None,
            TabIndex = 14
        };
        okButton.Click += (_, _) => AcceptTrack();

        var cancelButton = new Button
        {
            Text = "取消",
            AccessibleName = "取消",
            AutoSize = true,
            DialogResult = DialogResult.Cancel,
            TabIndex = 15
        };

        var buttonPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Margin = new Padding(3, 10, 3, 0),
            TabStop = false
        };
        buttonPanel.Controls.Add(cancelButton);
        buttonPanel.Controls.Add(okButton);
        layout.SetColumnSpan(buttonPanel, 2);

        layout.Controls.Add(trackNumberLabel, 0, 0);
        layout.Controls.Add(trackNumberText, 1, 0);
        layout.Controls.Add(trackTypeLabel, 0, 1);
        layout.Controls.Add(trackTypeText, 1, 1);
        layout.Controls.Add(titleLabel, 0, 2);
        layout.Controls.Add(titleText, 1, 2);
        layout.Controls.Add(performerLabel, 0, 3);
        layout.Controls.Add(performerText, 1, 3);
        layout.Controls.Add(songwriterLabel, 0, 4);
        layout.Controls.Add(songwriterText, 1, 4);
        layout.Controls.Add(index00Label, 0, 5);
        layout.Controls.Add(index00Text, 1, 5);
        layout.Controls.Add(index01Label, 0, 6);
        layout.Controls.Add(index01Text, 1, 6);
        layout.Controls.Add(buttonPanel, 0, 7);

        Controls.Add(layout);
        AcceptButton = okButton;
        CancelButton = cancelButton;
    }

    private void AcceptTrack()
    {
        var trackNumber = (int)decimal.Truncate(trackNumberText.Value);
        if (trackNumber < 1 || trackNumber > 99)
        {
            ShowValidationError(trackNumberText, "曲目编号必须在 1 到 99 之间。");
            return;
        }

        if (!TryGetTime(index00Text, allowBlank: true, out var index00))
        {
            return;
        }

        if (!TryGetTime(index01Text, allowBlank: false, out var index01))
        {
            return;
        }

        EditedTrack = new CueTrackEdit
        {
            TrackNumber = trackNumber,
            TrackType = (string?)trackTypeText.SelectedItem ?? TrackTypes[0],
            Title = titleText.Text,
            Performer = performerText.Text,
            Songwriter = songwriterText.Text,
            Index00 = index00,
            Index01 = index01
        };

        DialogResult = DialogResult.OK;
    }

    private bool TryGetTime(TextBox timeText, bool allowBlank, out string time)
    {
        time = string.Empty;
        var value = timeText.Text.Trim();

        if (value.Length == 0)
        {
            if (allowBlank)
            {
                return true;
            }

            ShowValidationError(timeText, "必须填写 INDEX 01。");
            return false;
        }

        if (!CueTime.TryParse(value, out var parsedTime))
        {
            ShowValidationError(timeText, $"{timeText.AccessibleName} 必须使用 {TimeExample} 格式。");
            return false;
        }

        time = parsedTime.ToString();
        return true;
    }

    private static int ConstrainTrackNumber(int trackNumber)
    {
        return Math.Max(1, Math.Min(99, trackNumber));
    }

    private static void ShowValidationError(Control invalidControl, string message)
    {
        _ = MessageBox.Show(
            invalidControl.FindForm(),
            message,
            "曲目无效",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error,
            MessageBoxDefaultButton.Button1);

        if (invalidControl.CanFocus)
        {
            invalidControl.Focus();
        }
    }

    private static Label CreateLabel(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Margin = new Padding(3, 9, 3, 3),
            TabStop = false
        };
    }

    private static TextBox CreateText(string accessibleName, string value, int tabIndex, int width)
    {
        return new TextBox
        {
            AccessibleName = accessibleName,
            Text = value,
            Width = width,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = tabIndex
        };
    }
}
