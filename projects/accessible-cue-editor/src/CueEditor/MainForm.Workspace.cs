using System;
using System.IO;
using System.Windows.Forms;
using CueEditor.Core;

namespace CueEditor;

public partial class MainForm : Form
{
    private CueWorkspace? workspace;
    private int selectedTrackIndex = -1;
    private CheckBox createBackupCheckBox = null!;

    public MainForm()
    {
        InitializeComponent();
        RefreshAll();
        InitializeBackupSetting();
    }

    private void InitializeBackupSetting()
    {
        createBackupCheckBox = new CheckBox
        {
            Text = "Create &backup on save",
            AccessibleName = "Create backup on save",
            AccessibleDescription = "Choose whether saving replaces a previous backup file with the current document.",
            AutoSize = true,
            Checked = true,
            Dock = DockStyle.Top,
            Padding = new Padding(2, 6, 2, 6),
            TabIndex = 0,
            UseVisualStyleBackColor = true
        };
        createBackupCheckBox.CheckedChanged += (_, _) =>
        {
            if (workspace != null)
            {
                workspace.CreateBackup = createBackupCheckBox.Checked;
            }
        };

        Controls.Add(createBackupCheckBox);
        createBackupCheckBox.BringToFront();
        UpdateEnabledState();
    }

    private void OpenDocument()
    {
        RunAction("Open", () =>
        {
            if (!ConfirmDiscardChanges())
            {
                SetStatus("Open canceled. The existing document remains open.", isError: false);
                RestoreFocusAfterDialog();
                return;
            }

            using var dialog = new OpenFileDialog
            {
                Title = "Open CUE Document",
                Filter = "CUE files (*.cue)|*.cue|All files (*.*)|*.*",
                DefaultExt = "cue",
                AddExtension = true,
                CheckFileExists = true,
                ReadOnlyChecked = false
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("Open canceled. Choose File > Open to try again.");
                RestoreFocusAfterDialog();
                return;
            }

            var loaded = CueWorkspace.Load(dialog.FileName);
            workspace = loaded;
            workspace.CreateBackup = createBackupCheckBox.Checked;
            selectedTrackIndex = -1;
            RefreshAll();
            SetStatus($"Opened {Path.GetFileName(workspace.FilePath)}.");
            RestoreFocusAfterDialog();
        });
    }

    private void SaveDocument()
    {
        RunAction("Save", () =>
        {
            var current = RequireWorkspace();
            if (string.IsNullOrEmpty(current.FilePath))
            {
                if (!TrySaveAsCore())
                {
                    SetStatus("Save canceled. Choose a file and encoding to save the document.", isError: true);
                }

                return;
            }

            current.Save();
            RefreshAll(selectedTrackIndex);
            SetStatus($"Saved {Path.GetFileName(current.FilePath)}.");
            RestoreFocusAfterDialog();
        });
    }

    private void SaveDocumentAs()
    {
        RunAction("Save As", () =>
        {
            if (!TrySaveAsCore())
            {
                SetStatus("Save As canceled. The document keeps its current name and encoding.");
            }
        });
    }

    private bool TrySaveAsCore()
    {
        var current = RequireWorkspace();
        var originalPath = current.FilePath;

        using var saveDialog = new SaveFileDialog
        {
            Title = "Save CUE Document As",
            Filter = "CUE files (*.cue)|*.cue|All files (*.*)|*.*",
            FileName = string.IsNullOrEmpty(originalPath)
                ? "Untitled.cue"
                : Path.GetFileName(originalPath),
            InitialDirectory = string.IsNullOrEmpty(originalPath)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(originalPath) ?? string.Empty,
            DefaultExt = "cue",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (saveDialog.ShowDialog(this) != DialogResult.OK)
        {
            SetStatus("Save As canceled before choosing a file.");
            RestoreFocusAfterDialog();
            return false;
        }

        using var encodingDialog = new EncodingDialog(current.Encoding);
        if (encodingDialog.ShowDialog(this) != DialogResult.OK)
        {
            SetStatus("Save As canceled before choosing an encoding. The original file was not changed.");
            RestoreFocusAfterDialog();
            return false;
        }

        current.SaveAs(saveDialog.FileName, encodingDialog.SelectedEncoding, createBackupCheckBox.Checked);
        RefreshAll(selectedTrackIndex);
        SetStatus($"Saved as {Path.GetFileName(current.FilePath)} using {current.Encoding.Name}.");
        RestoreFocusAfterDialog();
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
            DialogResult.Yes => SaveBeforeContinuing(),
            DialogResult.No => true,
            _ => false
        };
    }

    private bool SaveBeforeContinuing()
    {
        try
        {
            var current = RequireWorkspace();
            if (string.IsNullOrEmpty(current.FilePath))
            {
                return TrySaveAsCore();
            }

            current.Save();
            RefreshAll(selectedTrackIndex);
            SetStatus($"Saved {Path.GetFileName(current.FilePath)}.");
            RestoreFocusAfterDialog();
            return true;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            ReportError("Save", error);
            return false;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason != CloseReason.WindowsShutDown && workspace is { IsDirty: true })
        {
            if (!ConfirmDiscardChanges())
            {
                e.Cancel = true;
                SetStatus("Close canceled. Save or discard the unsaved changes first.");
                RestoreFocusAfterDialog();
                return;
            }
        }

        base.OnFormClosing(e);
    }

    private CueWorkspace RequireWorkspace()
    {
        return workspace ?? throw new InvalidOperationException(
            "Open a CUE document first. Choose File > Open to select a CUE file.");
    }
}
