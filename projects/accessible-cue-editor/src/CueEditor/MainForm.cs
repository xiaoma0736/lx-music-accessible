using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using CueEditor.Core;

namespace CueEditor;

public partial class MainForm : Form
{
    private CueWorkspace? workspace;
    private int selectedTrackIndex = -1;

    public MainForm()
    {
        InitializeComponent();
        RefreshAll();
    }

    private void OpenDocument()
    {
        RunAction("Open", () =>
        {
            if (!ConfirmDiscardChanges())
            {
                return;
            }

            using var dialog = new OpenFileDialog
            {
                Title = "Open CUE Document",
                Filter = "CUE files (*.cue)|*.cue|All files (*.*)|*.*",
                CheckFileExists = true
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("Open canceled.");
                return;
            }

            workspace = CueWorkspace.Load(dialog.FileName);
            RefreshAll();
            SetStatus($"Opened {Path.GetFileName(dialog.FileName)}.");
        });
    }

    private void SaveDocument()
    {
        RunAction("Save", () =>
        {
            RequireWorkspace().Save();
            RefreshAll();
            SetStatus($"Saved {Path.GetFileName(workspace!.FilePath)}.");
        });
    }

    private void SaveDocumentAs()
    {
        RunAction("Save As", () =>
        {
            var current = RequireWorkspace();
            using var dialog = new SaveFileDialog
            {
                Title = "Save CUE Document As",
                Filter = "CUE files (*.cue)|*.cue|All files (*.*)|*.*",
                FileName = string.IsNullOrEmpty(current.FilePath)
                    ? "Untitled.cue"
                    : Path.GetFileName(current.FilePath)
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("Save As canceled.");
                return;
            }

            current.SaveAs(dialog.FileName, current.Encoding, current.CreateBackup);
            RefreshAll();
            SetStatus($"Saved {Path.GetFileName(dialog.FileName)}.");
        });
    }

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

    private CueWorkspace RequireWorkspace()
    {
        return workspace ?? throw new InvalidOperationException("Open a CUE document first.");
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

    private bool ConfirmDiscardChanges()
    {
        if (workspace == null || !workspace.IsDirty)
        {
            return true;
        }

        var confirmation = MessageBox.Show(
            this,
            "The document has unsaved changes. Save them before continuing?",
            "Unsaved Changes",
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button3);

        return confirmation switch
        {
            DialogResult.Yes => SaveAndReport(),
            DialogResult.No => true,
            _ => false
        };

        bool SaveAndReport()
        {
            try
            {
                workspace.Save();
                RefreshAll();
                SetStatus("Changes saved.");
                return true;
            }
            catch (Exception error)
            {
                ShowError("Save", error);
                SetStatus("Save failed.", isError: true);
                return false;
            }
        }
    }

    private void RefreshTrackList(int selectedIndex = -1)
    {
        trackList.BeginUpdate();
        trackList.Items.Clear();

        if (workspace != null)
        {
            foreach (var row in workspace.TrackRows)
            {
                var item = new ListViewItem(row.TrackNumber.ToString("00", System.Globalization.CultureInfo.InvariantCulture))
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

    private void UpdateEnabledState()
    {
        var hasDocument = workspace != null;
        var hasSelection = hasDocument && selectedTrackIndex >= 0;

        openMenu.Enabled = true;
        saveMenu.Enabled = hasDocument;
        saveAsMenu.Enabled = hasDocument;
        exitMenu.Enabled = true;

        trackMenu.Enabled = hasDocument;
        editSelectedMenu.Enabled = hasSelection;
        addTrackMenu.Enabled = hasDocument;
        deleteSelectedMenu.Enabled = hasSelection;
        moveUpMenu.Enabled = hasSelection;
        moveDownMenu.Enabled = hasSelection;

        diagnosticsMenu.Enabled = hasDocument;
        validateMenu.Enabled = hasDocument;
        keyboardHelpMenu.Enabled = true;

        applyAlbumInfoButton.Enabled = hasDocument;
        editTrackButton.Enabled = hasSelection;
        addTrackButton.Enabled = hasDocument;
        deleteTrackButton.Enabled = hasSelection;
        moveTrackUpButton.Enabled = hasSelection;
        moveTrackDownButton.Enabled = hasSelection;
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
            : workspace.Encoding.Name + (workspace.Encoding.HasBom ? " with BOM" : " without BOM");
        albumTitleText.Text = workspace?.AlbumTitle ?? string.Empty;
        albumPerformerText.Text = workspace?.AlbumPerformer ?? string.Empty;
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
                        issue.LineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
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

    private void SetStatus(string status, bool isError = false)
    {
        statusText.Text = isError ? "Error: " + status : status;
        statusText.ForeColor = System.Drawing.SystemColors.ControlText;
        statusText.BackColor = System.Drawing.SystemColors.Window;
    }

    private void RunAction(string operation, Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            ShowError(operation, error);
            SetStatus($"{operation} failed.", isError: true);
        }
    }

    private void ShowError(string operation, Exception error)
    {
        MessageBox.Show(
            this,
            error.Message,
            $"{operation} Error",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
