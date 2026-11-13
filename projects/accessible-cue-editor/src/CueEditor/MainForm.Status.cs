using System;
using System.Collections.Generic;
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
        diagnosticsList.AccessibleDescription = workspace == null
            ? "Open a CUE document to see diagnostics."
            : diagnosticsList.Items.Count == 0
                ? "No diagnostics."
                : diagnosticsList.Items.Count.ToString(CultureInfo.InvariantCulture)
                    + (diagnosticsList.Items.Count == 1 ? " diagnostic." : " diagnostics.");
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

        var hasAddTarget = CanAddTrack();

        trackMenu.Enabled = hasDocument;
        editSelectedMenu.Enabled = hasSelection;
        addTrackMenu.Enabled = hasAddTarget;
        addTrackMenu.Text = hasAddTarget
            ? "&Add Track"
            : "&Add Track (needs FILE)";
        deleteSelectedMenu.Enabled = hasSelection;
        moveUpMenu.Enabled = hasSelection && CanMoveSelectedTrack(-1);
        moveDownMenu.Enabled = hasSelection && CanMoveSelectedTrack(1);

        diagnosticsMenu.Enabled = hasDocument;
        validateMenu.Enabled = hasDocument;
        keyboardHelpMenu.Enabled = true;

        applyAlbumInfoButton.Enabled = hasDocument;
        editTrackButton.Enabled = hasSelection;
        addTrackButton.Enabled = hasAddTarget;
        addTrackButton.Text = hasAddTarget
            ? "Add"
            : "Add (needs FILE)";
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
            && status.IndexOf("Diagnostics:", StringComparison.OrdinalIgnoreCase) < 0
            ? " No diagnostics."
            : string.Empty;

        statusText.Text = (isError ? "Error: " + status : status) + emptyDiagnostics;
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
        SetStatus($"{operation} failed. {nextAction}", isError: true);
        RestoreFocusAfterDialog(returnFocus);
    }

    private string GetTrackStatus(CueWorkspace current, int trackIndex)
    {
        var tracks = CueDocumentEditor.GetTracks(current.Document);
        if (trackIndex < 0 || trackIndex >= tracks.Count)
        {
            return "OK";
        }

        var track = tracks[trackIndex];
        var owner = current.Document.Files.FirstOrDefault(file => file.Tracks.Contains(track));
        var relevantLines = new HashSet<int>
        {
            track.Command.LineNumber
        };
        if (owner != null)
        {
            _ = relevantLines.Add(owner.Command.LineNumber);
        }

        var issues = current.Issues
            .Where(issue => relevantLines.Contains(issue.LineNumber))
            .ToArray();
        var errors = issues.Count(issue => issue.Severity == CueIssueSeverity.Error);
        var warnings = issues.Count(issue => issue.Severity == CueIssueSeverity.Warning);

        return FormatStatusSummary(errors, warnings);
    }

    private static string FormatStatusSummary(int errors, int warnings)
    {
        if (errors == 0 && warnings == 0)
        {
            return "OK";
        }

        var parts = new List<string>();
        if (errors > 0)
        {
            parts.Add(errors.ToString(CultureInfo.InvariantCulture) + (errors == 1 ? " error" : " errors"));
        }

        if (warnings > 0)
        {
            parts.Add(warnings.ToString(CultureInfo.InvariantCulture) + (warnings == 1 ? " warning" : " warnings"));
        }

        return string.Join(", ", parts);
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
