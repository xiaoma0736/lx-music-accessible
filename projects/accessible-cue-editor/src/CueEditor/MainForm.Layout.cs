using System;
using System.Windows.Forms;

namespace CueEditor;

public partial class MainForm : Form
{
    private MainMenu mainMenu = null!;
    private AccessibleMenuItem fileMenu = null!;
    private AccessibleMenuItem openMenu = null!;
    private AccessibleMenuItem saveMenu = null!;
    private AccessibleMenuItem saveAsMenu = null!;
    private AccessibleMenuItem exitMenu = null!;
    private AccessibleMenuItem trackMenu = null!;
    private AccessibleMenuItem editSelectedMenu = null!;
    private AccessibleMenuItem addTrackMenu = null!;
    private AccessibleMenuItem deleteSelectedMenu = null!;
    private AccessibleMenuItem moveUpMenu = null!;
    private AccessibleMenuItem moveDownMenu = null!;
    private AccessibleMenuItem diagnosticsMenu = null!;
    private AccessibleMenuItem validateMenu = null!;
    private AccessibleMenuItem keyboardHelpMenu = null!;
    private ListView trackList = null!;
    private Label statusLabel = null!;

    private void InitializeComponent()
    {
        AutoValidate = AutoValidate.Disable;
        Text = "Accessible CUE Editor";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new System.Drawing.Size(900, 600);
        MinimumSize = new System.Drawing.Size(720, 480);

        mainMenu = new MainMenu();
        CreateFileMenu();
        CreateTrackMenu();
        CreateDiagnosticsMenu();
        CreateHelpMenu();
        Menu = mainMenu;

        trackList = new ListView
        {
            AccessibleName = "Tracks",
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            Dock = DockStyle.Fill,
            UseCompatibleStateImageBehavior = false,
            TabIndex = 0
        };
        trackList.Columns.Add("Number", 90, HorizontalAlignment.Left);
        trackList.Columns.Add("Title", 220, HorizontalAlignment.Left);
        trackList.Columns.Add("Performer", 180, HorizontalAlignment.Left);
        trackList.Columns.Add("Start", 110, HorizontalAlignment.Left);
        trackList.Columns.Add("Audio", 180, HorizontalAlignment.Left);
        trackList.Columns.Add("Status", 110, HorizontalAlignment.Left);
        trackList.SelectedIndexChanged += (_, _) =>
        {
            selectedTrackIndex = trackList.SelectedIndices.Count > 0
                ? trackList.SelectedIndices[0]
                : -1;
            UpdateEnabledState();
        };

        statusLabel = new Label
        {
            AccessibleName = "Status",
            Text = "Ready.",
            AutoSize = false,
            Height = 28,
            Dock = DockStyle.Bottom,
            Padding = new Padding(8, 6, 8, 0),
            TabStop = false
        };

        Controls.Add(trackList);
        Controls.Add(statusLabel);
    }

    private void CreateFileMenu()
    {
        openMenu = new AccessibleMenuItem
        {
            Text = "&Open",
            AccessibleName = "Open",
            Shortcut = Shortcut.CtrlO,
            Enabled = true
        };
        openMenu.Click += (_, _) => OpenDocument();

        saveMenu = new AccessibleMenuItem
        {
            Text = "&Save",
            AccessibleName = "Save",
            Shortcut = Shortcut.CtrlS,
            Enabled = false
        };
        saveMenu.Click += (_, _) => SaveDocument();

        saveAsMenu = new AccessibleMenuItem
        {
            Text = "Save &As",
            AccessibleName = "Save As",
            Shortcut = Shortcut.CtrlShiftS,
            Enabled = false
        };
        saveAsMenu.Click += (_, _) => SaveDocumentAs();

        exitMenu = new AccessibleMenuItem
        {
            Text = "E&xit",
            AccessibleName = "Exit",
            Enabled = true
        };
        exitMenu.Click += (_, _) => Close();

        fileMenu = new AccessibleMenuItem
        {
            Text = "&File",
            AccessibleName = "File"
        };
        _ = fileMenu.MenuItems.Add(openMenu);
        _ = fileMenu.MenuItems.Add(saveMenu);
        _ = fileMenu.MenuItems.Add(saveAsMenu);
        _ = fileMenu.MenuItems.Add(exitMenu);
        _ = mainMenu.MenuItems.Add(fileMenu);
    }

    private void CreateTrackMenu()
    {
        editSelectedMenu = new AccessibleMenuItem
        {
            Text = "&Edit Selected",
            AccessibleName = "Edit Selected",
            Enabled = false
        };
        editSelectedMenu.Click += (_, _) => EditSelectedTrack();

        addTrackMenu = new AccessibleMenuItem
        {
            Text = "&Add Track",
            AccessibleName = "Add Track",
            Shortcut = Shortcut.Ins,
            Enabled = false
        };
        addTrackMenu.Click += (_, _) => AddTrack();

        deleteSelectedMenu = new AccessibleMenuItem
        {
            Text = "&Delete Selected",
            AccessibleName = "Delete Selected",
            Shortcut = Shortcut.Del,
            Enabled = false
        };
        deleteSelectedMenu.Click += (_, _) => DeleteSelectedTrack();

        moveUpMenu = new AccessibleMenuItem
        {
            Text = "Move &Up",
            AccessibleName = "Move Up",
            Shortcut = Shortcut.AltUpArrow,
            Enabled = false
        };
        moveUpMenu.Click += (_, _) => MoveSelectedTrack(-1);

        moveDownMenu = new AccessibleMenuItem
        {
            Text = "Move &Down",
            AccessibleName = "Move Down",
            Shortcut = Shortcut.AltDownArrow,
            Enabled = false
        };
        moveDownMenu.Click += (_, _) => MoveSelectedTrack(1);

        trackMenu = new AccessibleMenuItem
        {
            Text = "&Track",
            AccessibleName = "Track",
            Enabled = false
        };
        _ = trackMenu.MenuItems.Add(editSelectedMenu);
        _ = trackMenu.MenuItems.Add(addTrackMenu);
        _ = trackMenu.MenuItems.Add(deleteSelectedMenu);
        _ = trackMenu.MenuItems.Add(moveUpMenu);
        _ = trackMenu.MenuItems.Add(moveDownMenu);
        _ = mainMenu.MenuItems.Add(trackMenu);
    }

    private void CreateDiagnosticsMenu()
    {
        validateMenu = new AccessibleMenuItem
        {
            Text = "&Validate Document",
            AccessibleName = "Validate Document",
            Enabled = false
        };
        validateMenu.Click += (_, _) => ValidateDocument();

        diagnosticsMenu = new AccessibleMenuItem
        {
            Text = "&Diagnostics",
            AccessibleName = "Diagnostics",
            Enabled = false
        };
        _ = diagnosticsMenu.MenuItems.Add(validateMenu);
        _ = mainMenu.MenuItems.Add(diagnosticsMenu);
    }

    private void CreateHelpMenu()
    {
        keyboardHelpMenu = new AccessibleMenuItem
        {
            Text = "&Keyboard Help",
            AccessibleName = "Keyboard Help",
            Shortcut = Shortcut.F1,
            Enabled = true
        };
        keyboardHelpMenu.Click += (_, _) => ShowKeyboardHelp();

        var helpMenu = new AccessibleMenuItem
        {
            Text = "&Help",
            AccessibleName = "Help"
        };
        _ = helpMenu.MenuItems.Add(keyboardHelpMenu);
        _ = mainMenu.MenuItems.Add(helpMenu);
    }
}


public sealed class AccessibleMenuItem : MenuItem
{
    public string AccessibleName { get; set; } = string.Empty;

    public override MenuItem CloneMenu()
    {
        var clone = base.CloneMenu();
        if (clone is AccessibleMenuItem accessibleClone)
        {
            accessibleClone.AccessibleName = AccessibleName;
        }

        return clone;
    }
}






