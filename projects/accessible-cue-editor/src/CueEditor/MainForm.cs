using System;
using System.Linq;
using System.Windows.Forms;
using CueEditor.Core;

namespace CueEditor;

public partial class MainForm : Form
{
    private void EditSelectedTrack()
    {
        if (!RequireSelectedTrack(out var index))
        {
            return;
        }

        SetStatus($"Track editing is not implemented yet. Selected track {index + 1}.");
    }

    private void AddTrack()
    {
        RunAction("Add Track", () =>
        {
            var current = RequireWorkspace();
            var trackNumber = current.TrackRows.Count == 0
                ? 1
                : current.TrackRows.Max(row => row.TrackNumber) + 1;
            current.AddTrack(new CueTrackEdit
            {
                TrackNumber = trackNumber
            });
            RefreshTrackList(current.TrackRows.Count - 1);
            SetStatus($"Added track {trackNumber}.");
        });
    }

    private void DeleteSelectedTrack()
    {
        if (!RequireSelectedTrack(out var index))
        {
            return;
        }

        var confirmation = MessageBox.Show(
            this,
            $"Delete track {index + 1}? This action cannot be undone until the document is saved.",
            "Confirm Delete",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (confirmation != DialogResult.Yes)
        {
            SetStatus("Delete canceled.");
            return;
        }

        RunAction("Delete", () =>
        {
            RequireWorkspace().DeleteTrack(index);
            RefreshTrackList(Math.Min(index, workspace!.TrackRows.Count - 1));
            SetStatus($"Deleted track {index + 1}.");
        });
    }

    private void MoveSelectedTrack(int offset)
    {
        if (!RequireSelectedTrack(out var index))
        {
            return;
        }

        RunAction(offset < 0 ? "Move Up" : "Move Down", () =>
        {
            RequireWorkspace().MoveTrack(index, offset);
            RefreshTrackList(index + offset);
            SetStatus($"Moved track {index + 1} {GetNameForOffset(offset)}.");
        });

        static string GetNameForOffset(int moveOffset) => moveOffset < 0 ? "up" : "down";
    }

    private void ValidateDocument()
    {
        RunAction("Validate", () =>
        {
            var current = RequireWorkspace();
            current.Refresh();
            RefreshAll();
            var errors = current.Issues.Count(issue => issue.Severity == CueIssueSeverity.Error);
            var warnings = current.Issues.Count(issue => issue.Severity == CueIssueSeverity.Warning);
            SetStatus($"Validation complete: {errors} errors, {warnings} warnings.");
        });
    }

    private void ShowKeyboardHelp()
    {
        MessageBox.Show(
            this,
            "Keyboard shortcuts:" + Environment.NewLine +
            "Ctrl+O: Open" + Environment.NewLine +
            "Ctrl+S: Save" + Environment.NewLine +
            "Ctrl+Shift+S: Save As" + Environment.NewLine +
            "Insert: Add Track" + Environment.NewLine +
            "Delete: Delete Selected" + Environment.NewLine +
            "Alt+Up: Move Up" + Environment.NewLine +
            "Alt+Down: Move Down" + Environment.NewLine +
            "F1: Keyboard Help",
            "Keyboard Help",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private bool RequireSelectedTrack(out int index)
    {
        index = selectedTrackIndex;
        if (workspace == null || index < 0 || index >= workspace.TrackRows.Count)
        {
            SetStatus("Select a track first.", isError: true);
            return false;
        }

        return true;
    }

    private void ApplyAlbumInfo()
    {
        RunAction("Apply album info", () =>
        {
            var current = RequireWorkspace();
            current.SetAlbumInfo(albumTitleText.Text, albumPerformerText.Text);
            RefreshAll();
            SetStatus("Album info applied.");
        });
    }
}
