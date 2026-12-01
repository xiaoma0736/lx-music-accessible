using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CueEditor.Core;
using CueEditor.Core.Repairs;

namespace CueEditor;

internal sealed class CueRepairPreviewDialog : Form
{
    public IReadOnlyList<CueRepairProposal> Proposals { get; }

    public CueRepairPreviewDialog(IReadOnlyList<CueRepairProposal> proposals, IReadOnlyList<CueIssue> unrepairableIssues)
    {
        Proposals = proposals ?? throw new ArgumentNullException(nameof(proposals));
        _ = unrepairableIssues ?? throw new ArgumentNullException(nameof(unrepairableIssues));

        Text = "一键修复预览（实验性）";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(980, 540);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(12),
            TabStop = false
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var summaryText = new TextBox
        {
            AccessibleName = "修复摘要",
            ReadOnly = true,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.ControlText,
            Dock = DockStyle.Fill,
            Height = 58,
            TabIndex = 0,
            Text = CreateSummary(proposals, unrepairableIssues)
        };

        var repairList = new ListView
        {
            AccessibleName = "修复预览",
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            Dock = DockStyle.Fill,
            UseCompatibleStateImageBehavior = false,
            TabIndex = 1
        };
        repairList.Columns.Add("行号", 80, HorizontalAlignment.Left);
        repairList.Columns.Add("类别", 140, HorizontalAlignment.Left);
        repairList.Columns.Add("原内容", 300, HorizontalAlignment.Left);
        repairList.Columns.Add("修复后", 300, HorizontalAlignment.Left);
        repairList.Columns.Add("说明", 300, HorizontalAlignment.Left);

        foreach (var proposal in proposals)
        {
            var item = new ListViewItem(proposal.LineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture))
            {
                SubItems =
                {
                    proposal.Category,
                    proposal.OriginalText,
                    proposal.RepairedText,
                    proposal.Reason
                }
            };
            repairList.Items.Add(item);
        }

        var applyButton = new Button
        {
            Text = "应用修复(&A)",
            AccessibleName = "应用修复",
            AutoSize = true,
            DialogResult = DialogResult.None,
            TabIndex = 2
        };
        applyButton.Click += (_, _) => DialogResult = DialogResult.OK;

        var cancelButton = new Button
        {
            Text = "取消(&C)",
            AccessibleName = "取消",
            AutoSize = true,
            DialogResult = DialogResult.Cancel,
            TabIndex = 3
        };

        var buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 10, 0, 0),
            TabStop = false
        };
        buttonPanel.Controls.Add(cancelButton);
        buttonPanel.Controls.Add(applyButton);

        layout.Controls.Add(summaryText, 0, 0);
        layout.Controls.Add(repairList, 0, 1);
        layout.Controls.Add(buttonPanel, 0, 2);
        Controls.Add(layout);

        AcceptButton = cancelButton;
        CancelButton = cancelButton;
        ActiveControl = cancelButton;
    }

    private static string CreateSummary(
        IReadOnlyList<CueRepairProposal> proposals,
        IReadOnlyList<CueIssue> unrepairableIssues)
    {
        var summary = $"将修改 {proposals.Count} 行；确认后不会自动保存。请检查每项原内容和修复后内容。";
        if (unrepairableIssues.Count > 0)
        {
            summary += $" 另有 {unrepairableIssues.Count} 个问题无法自动修复，仍会保留在诊断信息中。";
        }

        return summary;
    }
}
