using System;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using CueEditor.Core;

namespace CueEditor;

internal sealed class EncodingDialog : Form
{
    private const string HelpText =
        "UTF-8 BOM adds a byte order mark. UTF-8 does not add a mark. " +
        "GB18030 supports Chinese text. Windows ANSI uses the system default code page.";

    private readonly ComboBox encodingComboBox;
    private readonly TextBox helpTextBox;

    public CueEncodingInfo SelectedEncoding { get; private set; }

    public EncodingDialog(CueEncodingInfo workspaceEncoding)
    {
        if (workspaceEncoding == null)
        {
            throw new ArgumentNullException(nameof(workspaceEncoding));
        }

        Text = "Select CUE Encoding";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
            TabStop = false
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var encodingLabel = new Label
        {
            Text = "&Encoding",
            AccessibleName = "Encoding",
            AutoSize = true,
            Margin = new Padding(3, 9, 3, 3),
            TabIndex = 0
        };

        encodingComboBox = new ComboBox
        {
            AccessibleName = "Encoding",
            AccessibleDescription = HelpText,
            DropDownStyle = ComboBoxStyle.DropDownList,
            FormattingEnabled = true,
            Width = 240,
            Margin = new Padding(3, 6, 3, 3),
            TabIndex = 1
        };

        var choices = new[]
        {
            new EncodingChoice(CueEncodingInfo.Utf8WithBom),
            new EncodingChoice(CueEncodingInfo.Utf8WithoutBom),
            new EncodingChoice(CueEncodingInfo.Gb18030),
            new EncodingChoice(CueEncodingInfo.Ansi)
        };

        encodingComboBox.DisplayMember = nameof(EncodingChoice.DisplayName);
        encodingComboBox.Items.AddRange(choices);

        var initialChoice = choices.FirstOrDefault(choice =>
            choice.Encoding.Name == workspaceEncoding.Name
            && choice.Encoding.HasBom == workspaceEncoding.HasBom
            && choice.Encoding.Encoding.CodePage == workspaceEncoding.Encoding.CodePage)
            ?? choices[0];
        encodingComboBox.SelectedItem = initialChoice;

        var currentLabel = new Label
        {
            Text = $"Current workspace encoding: {workspaceEncoding.Name}" +
                (workspaceEncoding.HasBom ? " with BOM" : " without BOM"),
            AutoSize = true,
            Margin = new Padding(3, 3, 3, 3),
            TabIndex = 2
        };

        helpTextBox = new TextBox
        {
            AccessibleName = "Encoding help",
            Multiline = true,
            ReadOnly = true,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.ControlText,
            ScrollBars = ScrollBars.Vertical,
            Text = HelpText,
            Width = 320,
            Height = 64,
            Margin = new Padding(3, 3, 3, 6),
            TabIndex = 3
        };

        var okButton = new Button
        {
            Text = "OK",
            AccessibleName = "OK",
            DialogResult = DialogResult.OK,
            AutoSize = true,
            TabIndex = 4
        };
        var cancelButton = new Button
        {
            Text = "Cancel",
            AccessibleName = "Cancel",
            DialogResult = DialogResult.Cancel,
            AutoSize = true,
            TabIndex = 5
        };

        var buttonPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Margin = new Padding(3, 8, 3, 0),
            TabStop = false
        };
        buttonPanel.Controls.Add(cancelButton);
        buttonPanel.Controls.Add(okButton);
        layout.SetColumnSpan(buttonPanel, 2);

        layout.Controls.Add(encodingLabel, 0, 0);
        layout.Controls.Add(encodingComboBox, 1, 0);
        layout.Controls.Add(currentLabel, 0, 1);
        layout.SetColumnSpan(currentLabel, 2);
        layout.Controls.Add(helpTextBox, 0, 2);
        layout.SetColumnSpan(helpTextBox, 2);
        layout.Controls.Add(buttonPanel, 0, 3);

        Controls.Add(layout);
        AcceptButton = okButton;
        CancelButton = cancelButton;
        ActiveControl = encodingComboBox;

        SelectedEncoding = initialChoice.Encoding;
        encodingComboBox.SelectedIndexChanged += (_, _) =>
        {
            if (encodingComboBox.SelectedItem is EncodingChoice choice)
            {
                SelectedEncoding = choice.Encoding;
            }
        };
    }

    private sealed class EncodingChoice
    {
        public EncodingChoice(CueEncodingInfo encoding)
        {
            Encoding = encoding;
        }

        public CueEncodingInfo Encoding { get; }
        public string DisplayName => Encoding.Name;
    }
}
