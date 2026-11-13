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

        RunAction("Edit Track", () =>
        {
            var current = RequireWorkspace();
            var originalTrack = CueDocumentEditor.GetTrackEdit(current.Document, index);

            using var dialog = new TrackEditorForm(originalTrack);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("Edit canceled.");
                RestoreFocusAfterTrackAction();
                return;
            }

            current.UpdateTrack(index, dialog.EditedTrack);
            RefreshAll(index);
            SetStatus($"Edited track {current.TrackRows[index].TrackNumber:00}.");
            RestoreFocusAfterTrackAction();
        });
    }

    private void AddTrack()
    {
        if (!CanAddTrack())
        {
            SetStatus("Add Track needs a real FILE section. Check diagnostics, then add or select a track under a FILE.");
            RestoreFocusAfterTrackAction();
            return;
        }

        RunAction("Add Track", () =>
        {
            var current = RequireWorkspace();
            var newTrack = CreateNewTrackEdit(current);
            using var dialog = new TrackEditorForm(newTrack);

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("Add canceled.");
                RestoreFocusAfterTrackAction();
                return;
            }

            var targetAudioFilePath = GetSelectedAudioTarget(current);
            current.AddTrack(dialog.EditedTrack, targetAudioFilePath);
            var newIndex = current.TrackRows.Count - 1;
            RefreshAll(newIndex);
            SetStatus($"Added track {dialog.EditedTrack.TrackNumber:00}.");
            RestoreFocusAfterTrackAction();
        });
    }

    private void DeleteSelectedTrack()
    {
        if (!RequireSelectedTrack(out var index))
        {
            return;
        }

        var trackNumber = workspace!.TrackRows[index].TrackNumber;
        var confirmation = MessageBox.Show(
            this,
            $"Delete track {trackNumber:00}? This action cannot be undone until the document is saved.",
            "Confirm Delete",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (confirmation != DialogResult.Yes)
        {
            SetStatus("Delete canceled.");
            RestoreFocusAfterTrackAction();
            return;
        }

        RunAction("Delete", () =>
        {
            var current = RequireWorkspace();
            current.DeleteTrack(index);
            RefreshAll(Math.Min(index, current.TrackRows.Count - 1));
            SetStatus($"Deleted track {trackNumber:00}.");
            RestoreFocusAfterTrackAction();
        });
    }

    private void MoveSelectedTrack(int offset)
    {
        if (!RequireSelectedTrack(out var index))
        {
            return;
        }

        if (!CanMoveSelectedTrack(offset))
        {
            SetStatus(
                offset < 0
                    ? $"Track {workspace!.TrackRows[index].TrackNumber:00} cannot move up."
                    : $"Track {workspace!.TrackRows[index].TrackNumber:00} cannot move down.",
                isError: true);
            RestoreFocusAfterTrackAction();
            return;
        }

        var trackNumber = workspace!.TrackRows[index].TrackNumber;
        RunAction(offset < 0 ? "Move Up" : "Move Down", () =>
        {
            var current = RequireWorkspace();
            current.MoveTrack(index, offset);
            RefreshAll(index + offset);
            SetStatus($"Moved track {trackNumber:00} {GetNameForOffset(offset)}.");
            RestoreFocusAfterTrackAction(offset < 0 ? moveTrackUpButton : moveTrackDownButton);
        });

        static string GetNameForOffset(int moveOffset) => moveOffset < 0 ? "up" : "down";
    }

    private void ValidateDocument()
    {
        RunAction("Validate", () =>
        {
            var current = RequireWorkspace();
            current.Refresh();
            RefreshAll(selectedTrackIndex);
            var errors = current.Issues.Count(issue => issue.Severity == CueIssueSeverity.Error);
            var warnings = current.Issues.Count(issue => issue.Severity == CueIssueSeverity.Warning);
            SetStatus($"Validation complete: {errors} errors, {warnings} warnings.", appendEmptyDiagnostics: false);
        });
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if ((keyData & Keys.Modifiers) == 0
            && IsTrackListKeyboardScope()
            && (keyData == Keys.Insert || keyData == Keys.Delete))
        {
            if (keyData == Keys.Insert)
            {
                AddTrack();
            }
            else
            {
                DeleteSelectedTrack();
            }

            return true;
        }

        return base.ProcessCmdKey(ref message, keyData);
    }

    private bool IsTrackListKeyboardScope()
    {
        return trackList.ContainsFocus
            || ReferenceEquals(ActiveControl, trackList)
            || trackList.Contains(ActiveControl);
    }

    private void ShowKeyboardHelp()
    {
        MessageBox.Show(
            this,
            "Shortcut: menu command" + Environment.NewLine +
            "Ctrl+O: File > Open" + Environment.NewLine +
            "Ctrl+S: File > Save" + Environment.NewLine +
            "Ctrl+Shift+S: File > Save As" + Environment.NewLine +
            "Insert/Delete: track commands when Tracks has focus" + Environment.NewLine +
            "Alt+Up: Track > Move Up" + Environment.NewLine +
            "Alt+Down: Track > Move Down" + Environment.NewLine +
            "F1: Help > Keyboard Help" + Environment.NewLine +
            "Alt+F: File menu" + Environment.NewLine +
            "Alt+T: Track menu" + Environment.NewLine +
            "Alt+D: Diagnostics menu" + Environment.NewLine +
            "Alt+H: Help menu" + Environment.NewLine +
            "Alt or F10: activate the menu bar" + Environment.NewLine +
            "Arrow keys: move among menus and commands" + Environment.NewLine +
            "Tab: move between controls",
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

    private CueTrackEdit CreateNewTrackEdit(CueWorkspace current)
    {
        var trackNumber = current.TrackRows.Count == 0
            ? 1
            : Math.Min(99, current.TrackRows.Max(row => row.TrackNumber) + 1);

        return new CueTrackEdit
        {
            TrackNumber = trackNumber,
            TrackType = "AUDIO",
            Index01 = "00:00:00"
        };
    }

    private string? GetSelectedAudioTarget(CueWorkspace current)
    {
        if (!RequireSelectedTrackCore(out var index))
        {
            return null;
        }

        var tracks = CueDocumentEditor.GetTracks(current.Document);
        var track = tracks[index];
        var owner = CueDocumentEditor.GetFiles(current.Document)
            .FirstOrDefault(file => file.Tracks.Contains(track));

        return owner?.FilePath;
    }

    private bool CanMoveSelectedTrack(int offset)
    {
        if (workspace == null || (offset != -1 && offset != 1))
        {
            return false;
        }

        var index = selectedTrackIndex;
        var tracks = CueDocumentEditor.GetTracks(workspace.Document);
        if (index < 0 || index >= tracks.Count)
        {
            return false;
        }

        var track = tracks[index];
        var owner = workspace.Document.Files.FirstOrDefault(file => file.Tracks.Contains(track));
        if (owner == null)
        {
            return false;
        }

        var localIndex = owner.Tracks.IndexOf(track);
        var targetIndex = localIndex + offset;

        return targetIndex >= 0 && targetIndex < owner.Tracks.Count;
    }

    private bool RequireSelectedTrackCore(out int index)
    {
        index = selectedTrackIndex;
        return workspace != null && index >= 0 && index < workspace.TrackRows.Count;
    }

    private void RestoreFocusAfterTrackAction(Control? preferredActionControl = null)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (preferredActionControl != null
            && preferredActionControl.Enabled
            && preferredActionControl.CanFocus)
        {
            preferredActionControl.Focus();
            return;
        }

        if (trackList.CanFocus)
        {
            trackList.Focus();
            return;
        }

        RestoreFocusAfterDialog();
    }

    private void ApplyAlbumInfo()
    {
        RunAction("Apply album info", () =>
        {
            var current = RequireWorkspace();
            current.SetAlbumInfo(albumTitleText.Text, albumPerformerText.Text);
            RefreshAll(selectedTrackIndex);
            SetStatus("Album info applied.");
            RestoreFocusAfterTrackAction(applyAlbumInfoButton);
        });
    }
}
