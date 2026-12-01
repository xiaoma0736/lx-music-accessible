using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using CueEditor.Core;

namespace CueEditor;

public partial class MainForm : Form
{
    private void RefreshAll(int selectedIndex = -1)
    {
        RefreshDocumentInfo();
        RefreshTrackList(selectedIndex);
        RefreshDiagnostics();
        UpdateEnabledState();
    }

    private void RefreshDocumentInfo()
    {
        currentCueText.Text = workspace == null
            ? "尚未打开 CUE 文件。"
            : string.IsNullOrEmpty(workspace.FilePath)
                ? "未命名 CUE 文件。"
                : workspace.FilePath;
        currentEncodingText.Text = workspace == null
            ? "尚未选择编码。"
            : workspace.Encoding.Name + (workspace.Encoding.HasBom
                ? "（含 BOM）"
                : "（不含 BOM）");
        albumTitleText.Text = workspace?.AlbumTitle ?? string.Empty;
        albumPerformerText.Text = workspace?.AlbumPerformer ?? string.Empty;
        if (workspace != null && workspace.AudioInfo != null)
        {
            var audio = workspace.AudioInfo;
            audioFileText.Text = audio.FilePath;
            audioDurationText.Text = FormatDuration(audio.Duration);
        }
        else
        {
            audioFileText.Text = "未读取音频。";
            audioDurationText.Text = "未读取音频。";
        }
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return "未知时长";
        }

        return string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "{0:00}:{1:00}:{2:00}",
            (int)duration.TotalHours,
            duration.Minutes,
            duration.Seconds);
    }

    private void RefreshTrackList(int selectedIndex = -1)
    {
        trackList.BeginUpdate();
        trackList.Items.Clear();

        if (workspace != null)
        {
            for (var index = 0; index < workspace.TrackRows.Count; index++)
            {
                var row = workspace.TrackRows[index];
                var item = new ListViewItem(
                    row.TrackNumber.ToString("00", CultureInfo.InvariantCulture))
                {
                    SubItems =
                    {
                        row.Title,
                        row.Performer,
                        row.StartTime,
                        row.AudioFilePath,
                        GetTrackStatus(workspace, index)
                    }
                };
                trackList.Items.Add(item);
            }
        }

        trackList.EndUpdate();
        trackList.AccessibleDescription = trackList.Items.Count == 0
            ? "无曲目。"
            : null;

        if (selectedIndex >= 0 && selectedIndex < trackList.Items.Count)
        {
            trackList.Items[selectedIndex].Selected = true;
            trackList.Items[selectedIndex].Focused = true;
        }
        else
        {
            selectedTrackIndex = -1;
        }

        UpdateEnabledState();
    }

    private void RefreshDiagnostics()
    {
        diagnosticsList.BeginUpdate();
        diagnosticsList.Items.Clear();

        if (workspace != null)
        {
            foreach (var issue in workspace.Issues)
            {
                var severity = issue.Severity switch
                {
                    CueIssueSeverity.Error => "错误",
                    CueIssueSeverity.Warning => "警告",
                    _ => "信息"
                };
                var item = new ListViewItem(severity)
                {
                    SubItems =
                    {
                        issue.Code,
                        issue.LineNumber.ToString(CultureInfo.InvariantCulture),
                        issue.Message
                    }
                };
                diagnosticsList.Items.Add(item);
            }
        }

        diagnosticsList.EndUpdate();
        diagnosticsList.AccessibleDescription = workspace == null
            ? "请打开 CUE 文件以查看诊断信息。"
            : diagnosticsList.Items.Count == 0
                ? "无诊断信息。"
                : diagnosticsList.Items.Count.ToString(CultureInfo.InvariantCulture)
                    + " 条诊断信息。";
    }

    private void UpdateEnabledState()
    {
        var hasDocument = workspace != null;
        var hasSelection = hasDocument && selectedTrackIndex >= 0;

        openMenu.Enabled = true;
        audioSettingsMenu.Enabled = true;
        importSongTextMenu.Enabled = true;
        importAudioMenu.Enabled = true;
        batchImportMenu.Enabled = true;
        saveMenu.Enabled = hasDocument;
        saveAsMenu.Enabled = hasDocument;
        exitMenu.Enabled = true;

        if (createBackupCheckBox != null)
        {
            createBackupCheckBox.Enabled = hasDocument;
        }

        var hasAddTarget = CanAddTrack();
        var hasMaximumTrack = hasDocument
            && workspace!.TrackRows.Count > 0
            && workspace.TrackRows.Max(row => row.TrackNumber) >= 99;
        var addDisabledReason = hasMaximumTrack
            ? "曲目编号已达上限"
            : "缺少 FILE 段";

        trackMenu.Enabled = hasDocument;
        editSelectedMenu.Enabled = hasSelection;
        addTrackMenu.Enabled = hasAddTarget;
        addTrackMenu.Text = hasAddTarget
            ? "新增曲目(&N)"
            : $"新增曲目（{addDisabledReason}）";
        deleteSelectedMenu.Enabled = hasSelection;
        moveUpMenu.Enabled = hasSelection && CanMoveSelectedTrack(-1);
        moveDownMenu.Enabled = hasSelection && CanMoveSelectedTrack(1);

        diagnosticsMenu.Enabled = hasDocument;
        validateMenu.Enabled = hasDocument;
        repairButton.Enabled = hasDocument;
        keyboardHelpMenu.Enabled = true;

        applyAlbumInfoButton.Enabled = hasDocument;
        editTrackButton.Enabled = hasSelection;
        addTrackButton.Enabled = hasAddTarget;
        addTrackButton.Text = hasAddTarget
            ? "新增"
            : $"新增（{addDisabledReason}）";
        deleteTrackButton.Enabled = hasSelection;
        moveTrackUpButton.Enabled = hasSelection && CanMoveSelectedTrack(-1);
        moveTrackDownButton.Enabled = hasSelection && CanMoveSelectedTrack(1);
    }

    private void SetStatus(
        string status,
        bool isError = false,
        bool appendEmptyDiagnostics = true)
    {
        var emptyDiagnostics = !isError
            && appendEmptyDiagnostics
            && workspace != null
            && workspace.Issues.Count == 0
            && status.IndexOf("诊断信息：", StringComparison.OrdinalIgnoreCase) < 0
            ? " 无诊断信息。"
            : string.Empty;

        statusText.Text = (isError ? "错误：" + status : status) + emptyDiagnostics;
        statusText.ForeColor = SystemColors.ControlText;
        statusText.BackColor = SystemColors.Window;
    }

    private void RunAction(string operation, Action action)
    {
        RunAction(operation, null, action);
    }

    private void RunAction(string operation, Control? invokingControl, Action action)
    {
        var returnFocus = invokingControl ?? ActiveControl;
        try
        {
            action();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            ReportError(operation, error, returnFocus);
        }
    }

    private void ReportError(string operation, Exception error, Control? returnFocus = null)
    {
        var nextAction = GetNextAction(error);
        ShowError(operation, error, nextAction);
        SetStatus($"执行{operation}时失败。{nextAction}", isError: true);
        RestoreFocusAfterDialog(returnFocus);
    }

    private string GetTrackStatus(CueWorkspace current, int trackIndex)
    {
        return CueTrackStatus.GetSummary(current.Document, trackIndex, current.Issues);
    }

    private bool CanAddTrack()
    {
        if (workspace == null)
        {
            return false;
        }

        var nextTrackNumber = workspace.TrackRows.Count == 0
            ? 1
            : workspace.TrackRows.Max(row => row.TrackNumber) + 1;
        if (nextTrackNumber > 99)
        {
            return false;
        }

        if (RequireSelectedTrackCore(out var index))
        {
            var track = CueDocumentEditor.GetTracks(workspace.Document)[index];
            var owner = workspace.Document.Files.FirstOrDefault(file => file.Tracks.Contains(track));
            return owner is { IsSynthetic: false };
        }

        return workspace.Document.Files.Any(file => !file.IsSynthetic);
    }

    private void ShowError(string operation, Exception error, string nextAction)
    {
        MessageBox.Show(
            owner: this,
            text: error.Message + Environment.NewLine + Environment.NewLine + nextAction,
            caption: $"执行{operation}时发生错误",
            buttons: MessageBoxButtons.OK,
            icon: MessageBoxIcon.Error,
            defaultButton: MessageBoxDefaultButton.Button1);
    }

    private static string GetNextAction(Exception error)
    {
        return error switch
        {
            DecoderFallbackException =>
                "请选择 UTF-8 BOM、UTF-8、GB18030 或 Windows ANSI，然后重试。",
            EncoderFallbackException =>
                "请选择支持所有 CUE 字符的编码，然后重新保存。",
            InvalidDataException =>
                "请更正报告的 CUE 语法，然后重新打开文件。",
            UnauthorizedAccessException =>
                "请选择具有写权限的位置，或获取当前文件访问权限，然后重试。",
            IOException =>
                "请先在其他程序中关闭该文件，或选择可写入的位置，然后重试。",
            ArgumentException =>
                "请检查文件路径和输入值，然后重试。",
            InvalidOperationException =>
                "请完成所需步骤，然后重试。",
            _ =>
                "请查看错误详细信息，解决问题后重试。"
        };
    }

    private void RestoreFocusAfterDialog(Control? preferredControl = null)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        _ = BeginInvoke((MethodInvoker)(() =>
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            var target = preferredControl;
            if (!IsUsableFocusTarget(target))
            {
                target = ActiveControl;
            }

            if (!IsUsableFocusTarget(target))
            {
                target = trackList;
            }

            if (!IsUsableFocusTarget(target))
            {
                target = statusText;
            }

            if (IsUsableFocusTarget(target))
            {
                target!.Focus();
            }
        }));
    }

    private bool IsUsableFocusTarget(Control? control)
    {
        return control != null
            && !control.IsDisposed
            && control.Enabled
            && control.CanFocus
            && control.Visible;
    }
}