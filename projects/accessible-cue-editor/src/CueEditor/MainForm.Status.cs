using System;
using System.Drawing;
using System.Globalization;
using System.IO;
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
            ? "No CUE document open."
            : string.IsNullOrEmpty(workspace.FilePath)
                ? "Untitled CUE document."
                : workspace.FilePath;
        currentEncodingText.Text = workspace == null
            ? "No encoding selected."
            : workspace.Encoding.Name + (workspace.Encoding.HasBom
                ? " with BOM"
                : " without BOM");
        albumTitleText.Text = workspace?.AlbumTitle ?? string.Empty;
        albumPerformerText.Text = workspace?.AlbumPerformer ?? string.Empty;
    }

    private void RefreshTrackList(int selectedIndex = -1)
    {
        trackList.BeginUpdate();
        trackList.Items.Clear();

        if (workspace != null)
        {
            foreach (var row in workspace.TrackRows)
            {
                var item = new ListViewItem(
                    row.TrackNumber.ToString("00", CultureInfo.InvariantCulture))
                {
                    SubItems =
                    {
                        row.Title,
                        row.Performer,
                        row.StartTime,
                        row.AudioFilePath,
                        row.Status
                    }
                };
                trackList.Items.Add(item);
            }
        }

        trackList.EndUpdate();
        trackList.AccessibleDescription = trackList.Items.Count == 0
            ? "No tracks."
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
                    CueIssueSeverity.Error => "Error",
                    CueIssueSeverity.Warning => "Warning",
                    _ => "Information"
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
        diagnosticsList.AccessibleDescription = diagnosticsList.Items.Count == 0
            ? "No diagnostics."
            : null;
    }

    private void UpdateEnabledState()
    {
        var hasDocument = workspace != null;
        var hasSelection = hasDocument && selectedTrackIndex >= 0;

        openMenu.Enabled = true;
        saveMenu.Enabled = hasDocument;
        saveAsMenu.Enabled = hasDocument;
        exitMenu.Enabled = true;

        if (createBackupCheckBox != null)
        {
            createBackupCheckBox.Enabled = hasDocument;
        }

        trackMenu.Enabled = hasDocument;
        editSelectedMenu.Enabled = hasSelection;
        addTrackMenu.Enabled = hasDocument;
        deleteSelectedMenu.Enabled = hasSelection;
        moveUpMenu.Enabled = hasSelection && CanMoveSelectedTrack(-1);
        moveDownMenu.Enabled = hasSelection && CanMoveSelectedTrack(1);

        diagnosticsMenu.Enabled = hasDocument;
        validateMenu.Enabled = hasDocument;
        keyboardHelpMenu.Enabled = true;

        applyAlbumInfoButton.Enabled = hasDocument;
        editTrackButton.Enabled = hasSelection;
        addTrackButton.Enabled = hasDocument;
        deleteTrackButton.Enabled = hasSelection;
        moveTrackUpButton.Enabled = hasSelection && CanMoveSelectedTrack(-1);
        moveTrackDownButton.Enabled = hasSelection && CanMoveSelectedTrack(1);
    }

    private void SetStatus(string status, bool isError = false)
    {
        statusText.Text = isError ? "Error: " + status : status;
        statusText.ForeColor = SystemColors.ControlText;
        statusText.BackColor = SystemColors.Window;
    }

    private void RunAction(string operation, Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            ReportError(operation, error);
        }
    }

    private void ReportError(string operation, Exception error)
    {
        var nextAction = GetNextAction(error);
        ShowError(operation, error, nextAction);
        SetStatus($"{operation} failed. {nextAction}", isError: true);
        RestoreFocusAfterDialog();
    }

    private void ShowError(string operation, Exception error, string nextAction)
    {
        MessageBox.Show(
            owner: this,
            text: error.Message + Environment.NewLine + Environment.NewLine + nextAction,
            caption: $"{operation} Error",
            buttons: MessageBoxButtons.OK,
            icon: MessageBoxIcon.Error,
            defaultButton: MessageBoxDefaultButton.Button1);
    }

    private static string GetNextAction(Exception error)
    {
        return error switch
        {
            DecoderFallbackException =>
                "Choose UTF-8 BOM, UTF-8, GB18030, or Windows ANSI, then try again.",
            EncoderFallbackException =>
                "Choose an encoding that supports every CUE character, then save again.",
            InvalidDataException =>
                "Correct the reported CUE syntax, then open the file again.",
            UnauthorizedAccessException =>
                "Choose a location with write permission, or get access to the current file, then try again.",
            IOException =>
                "Close the file in another program or choose a writable location, then try again.",
            ArgumentException =>
                "Check the file path and input values, then try again.",
            InvalidOperationException =>
                "Complete the required step, then try again.",
            _ =>
                "Review the error details, address the problem, then try again."
        };
    }

    private void RestoreFocusAfterDialog()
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

            Activate();
            if (statusText.CanFocus)
            {
                statusText.Focus();
            }
        }));
    }
}
