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
    private TableLayoutPanel mainLayout = null!;
    private TextBox currentCueText = null!;
    private TextBox currentEncodingText = null!;
    private TextBox albumTitleText = null!;
    private TextBox albumPerformerText = null!;
    private Button applyAlbumInfoButton = null!;
    private ListView trackList = null!;
    private Button editTrackButton = null!;
    private Button addTrackButton = null!;
    private Button deleteTrackButton = null!;
    private Button moveTrackUpButton = null!;
    private Button moveTrackDownButton = null!;
    private ListView diagnosticsList = null!;
    private TextBox statusText = null!;

    private void InitializeComponent()
    {
        AutoValidate = AutoValidate.Disable;
        Text = "Accessible CUE Editor";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        Size = new System.Drawing.Size(960, 720);
        MinimumSize = new System.Drawing.Size(760, 560);

        mainMenu = new MainMenu();
        CreateFileMenu();
        CreateTrackMenu();
        CreateDiagnosticsMenu();
        CreateHelpMenu();
        Menu = mainMenu;

        mainLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 13,
            TabStop = false
        };
        mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.Percent, 44F);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.Percent, 32F);
        AddRowStyle(mainLayout, SizeType.AutoSize);

        var currentCueLabel = CreateLabel("Current CUE", 0);
        currentCueText = CreateReadOnlyText("Current CUE", 0);
        var currentEncodingLabel = CreateLabel("Current encoding", 1);
        currentEncodingText = CreateReadOnlyText("Current encoding", 1);

        var albumTitleLabel = CreateLabel("Album title", 2);
        albumTitleText = new TextBox
        {
            AccessibleName = "Album title",
            Dock = DockStyle.Fill,
            TabIndex = 2
        };

        var albumPerformerLabel = CreateLabel("Album performer", 3);
        albumPerformerText = new TextBox
        {
            AccessibleName = "Album performer",
            Dock = DockStyle.Fill,
            TabIndex = 3
        };

        applyAlbumInfoButton = new Button
        {
            Text = "Apply album info",
            AccessibleName = "Apply album info",
            Dock = DockStyle.Fill,
            TabIndex = 4,
            Enabled = false
        };
        applyAlbumInfoButton.Click += (_, _) => ApplyAlbumInfo();

        trackList = new ListView
        {
            AccessibleName = "Tracks",
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            Dock = DockStyle.Fill,
            UseCompatibleStateImageBehavior = false,
            TabIndex = 5
        };
        trackList.Columns.Add("Track", 80, HorizontalAlignment.Left);
        trackList.Columns.Add("Title", 220, HorizontalAlignment.Left);
        trackList.Columns.Add("Performer", 180, HorizontalAlignment.Left);
        trackList.Columns.Add("Start", 110, HorizontalAlignment.Left);
        trackList.Columns.Add("Audio", 220, HorizontalAlignment.Left);
        trackList.Columns.Add("Status", 120, HorizontalAlignment.Left);
        trackList.DoubleClick += (_, _) => EditSelectedTrack();

        trackList.SelectedIndexChanged += (_, _) =>
        {
            selectedTrackIndex = trackList.SelectedIndices.Count > 0
                ? trackList.SelectedIndices[0]
                : -1;
            UpdateEnabledState();
        };

        var trackButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            TabStop = false
        };
        editTrackButton = CreateTrackButton("Edit", "Edit", 6, EditSelectedTrack);
        addTrackButton = CreateTrackButton("Add", "Add", 7, AddTrack);
        deleteTrackButton = CreateTrackButton("Delete", "Delete", 8, DeleteSelectedTrack);
        moveTrackUpButton = CreateTrackButton("Move Up", "Move Up", 9, () => MoveSelectedTrack(-1));
        moveTrackDownButton = CreateTrackButton("Move Down", "Move Down", 10, () => MoveSelectedTrack(1));
        trackButtons.Controls.AddRange(new Control[]
        {
            editTrackButton,
            addTrackButton,
            deleteTrackButton,
            moveTrackUpButton,
            moveTrackDownButton
        });

        diagnosticsList = new ListView
        {
            AccessibleName = "Diagnostics",
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            Dock = DockStyle.Fill,
            UseCompatibleStateImageBehavior = false,
            TabIndex = 11
        };
        diagnosticsList.Columns.Add("Severity", 100, HorizontalAlignment.Left);
        diagnosticsList.Columns.Add("Code", 100, HorizontalAlignment.Left);
        diagnosticsList.Columns.Add("Line", 80, HorizontalAlignment.Left);
        diagnosticsList.Columns.Add("Message", 500, HorizontalAlignment.Left);
        diagnosticsList.SelectedIndexChanged += (_, _) => UpdateEnabledState();

        statusText = new TextBox
        {
            AccessibleName = "Operation status",
            Text = "Ready. Open a CUE document.",
            ReadOnly = true,
            BackColor = System.Drawing.SystemColors.Window,
            ForeColor = System.Drawing.SystemColors.ControlText,
            Dock = DockStyle.Fill,
            TabIndex = 12,
            TabStop = true
        };

        mainLayout.Controls.Add(currentCueLabel, 0, 0);
        mainLayout.Controls.Add(currentCueText, 0, 1);
        mainLayout.Controls.Add(currentEncodingLabel, 0, 2);
        mainLayout.Controls.Add(currentEncodingText, 0, 3);
        mainLayout.Controls.Add(albumTitleLabel, 0, 4);
        mainLayout.Controls.Add(albumTitleText, 0, 5);
        mainLayout.Controls.Add(albumPerformerLabel, 0, 6);
        mainLayout.Controls.Add(albumPerformerText, 0, 7);
        mainLayout.Controls.Add(applyAlbumInfoButton, 0, 8);
        mainLayout.Controls.Add(trackList, 0, 9);
        mainLayout.Controls.Add(trackButtons, 0, 10);
        mainLayout.Controls.Add(diagnosticsList, 0, 11);
        mainLayout.Controls.Add(statusText, 0, 12);

        Controls.Add(mainLayout);
    }

    private static void AddRowStyle(TableLayoutPanel layout, SizeType sizeType, float percent = 0F)
    {
        layout.RowStyles.Add(sizeType == SizeType.AutoSize
            ? new RowStyle(SizeType.AutoSize)
            : new RowStyle(SizeType.Percent, percent));
    }

    private static Label CreateLabel(string text, int tabIndex)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Dock = DockStyle.Fill,
            TabIndex = tabIndex,
            TabStop = false
        };
    }

    private static TextBox CreateReadOnlyText(string accessibleName, int tabIndex)
    {
        return new TextBox
        {
            AccessibleName = accessibleName,
            ReadOnly = true,
            BackColor = System.Drawing.SystemColors.Window,
            ForeColor = System.Drawing.SystemColors.ControlText,
            Dock = DockStyle.Fill,
            TabIndex = tabIndex,
            TabStop = true
        };
    }

    private static Button CreateTrackButton(string text, string accessibleName, int tabIndex, Action action)
    {
        var button = new Button
        {
            Text = text,
            AccessibleName = accessibleName,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            TabIndex = tabIndex,
            Enabled = false
        };
        button.Click += (_, _) => action();
        return button;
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
