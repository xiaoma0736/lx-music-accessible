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
    private AccessibleMenuItem audioSettingsMenu = null!;
    private AccessibleMenuItem importAudioMenu = null!;
    private AccessibleMenuItem batchImportMenu = null!;
    private AccessibleMenuItem importSongTextMenu = null!;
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
    private Button repairButton = null!;
    private TextBox statusText = null!;
    private TextBox audioFileText = null!;
    private TextBox audioDurationText = null!;

    private void InitializeComponent()
    {
        AutoValidate = AutoValidate.Disable;
        Text = "无障碍 CUE 编辑器";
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
            RowCount = 18,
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
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.Percent, 44F);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.Percent, 32F);
        AddRowStyle(mainLayout, SizeType.AutoSize);
        AddRowStyle(mainLayout, SizeType.AutoSize);

        var currentCueLabel = CreateLabel("当前 CUE 文件", 0);
        currentCueText = CreateReadOnlyText("当前 CUE 文件", 0);
        var currentEncodingLabel = CreateLabel("当前编码", 1);
        currentEncodingText = CreateReadOnlyText("当前编码", 1);

        var audioFileLabel = CreateLabel("音频文件", 4);
        audioFileText = CreateReadOnlyText("音频文件", 4);
        var audioDurationLabel = CreateLabel("音频时长", 5);
        audioDurationText = CreateReadOnlyText("音频时长", 5);

        var albumTitleLabel = CreateLabel("专辑标题", 2);
        albumTitleText = new TextBox
        {
            AccessibleName = "专辑标题",
            Dock = DockStyle.Fill,
            TabIndex = 6
        };

        var albumPerformerLabel = CreateLabel("专辑表演者", 3);
        albumPerformerText = new TextBox
        {
            AccessibleName = "专辑表演者",
            Dock = DockStyle.Fill,
            TabIndex = 7
        };

        applyAlbumInfoButton = new Button
        {
            Text = "应用专辑信息",
            AccessibleName = "应用专辑信息",
            Dock = DockStyle.Fill,
            TabIndex = 8,
            Enabled = false
        };
        applyAlbumInfoButton.Click += (_, _) => ApplyAlbumInfo();

        trackList = new ListView
        {
            AccessibleName = "曲目",
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            Dock = DockStyle.Fill,
            UseCompatibleStateImageBehavior = false,
            TabIndex = 9
        };
        trackList.Columns.Add("曲目", 80, HorizontalAlignment.Left);
        trackList.Columns.Add("标题", 220, HorizontalAlignment.Left);
        trackList.Columns.Add("表演者", 180, HorizontalAlignment.Left);
        trackList.Columns.Add("开始时间", 110, HorizontalAlignment.Left);
        trackList.Columns.Add("音频文件", 220, HorizontalAlignment.Left);
        trackList.Columns.Add("状态", 120, HorizontalAlignment.Left);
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
        editTrackButton = CreateTrackButton("编辑", "编辑", 10, EditSelectedTrack);
        addTrackButton = CreateTrackButton("新增", "新增", 11, AddTrack);
        deleteTrackButton = CreateTrackButton("删除", "删除", 12, DeleteSelectedTrack);
        moveTrackUpButton = CreateTrackButton("上移", "上移", 13, () => MoveSelectedTrack(-1));
        moveTrackDownButton = CreateTrackButton("下移", "下移", 14, () => MoveSelectedTrack(1));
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
            AccessibleName = "诊断信息",
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            Dock = DockStyle.Fill,
            UseCompatibleStateImageBehavior = false,
            TabIndex = 15
        };
        diagnosticsList.Columns.Add("严重级别", 100, HorizontalAlignment.Left);
        diagnosticsList.Columns.Add("代码", 100, HorizontalAlignment.Left);
        diagnosticsList.Columns.Add("行号", 80, HorizontalAlignment.Left);
        diagnosticsList.Columns.Add("消息", 500, HorizontalAlignment.Left);
        diagnosticsList.SelectedIndexChanged += (_, _) => UpdateEnabledState();

        repairButton = new Button
        {
            Text = "一键修复（实验性）(&R)",
            AccessibleName = "一键修复",
            AccessibleDescription = "查看并确认实验性曲目编号修复建议。",
            Dock = DockStyle.Fill,
            TabIndex = 16,
            Enabled = false
        };
        repairButton.Click += (_, _) => RepairDocument();

        statusText = new TextBox
        {
            AccessibleName = "操作状态",
            Text = "就绪。请打开一个 CUE 文件。",
            ReadOnly = true,
            BackColor = System.Drawing.SystemColors.Window,
            ForeColor = System.Drawing.SystemColors.ControlText,
            Dock = DockStyle.Fill,
            TabIndex = 17,
            TabStop = true
        };

        mainLayout.Controls.Add(currentCueLabel, 0, 0);
        mainLayout.Controls.Add(currentCueText, 0, 1);
        mainLayout.Controls.Add(currentEncodingLabel, 0, 2);
        mainLayout.Controls.Add(currentEncodingText, 0, 3);
        mainLayout.Controls.Add(audioFileLabel, 0, 4);
        mainLayout.Controls.Add(audioFileText, 0, 5);
        mainLayout.Controls.Add(audioDurationLabel, 0, 6);
        mainLayout.Controls.Add(audioDurationText, 0, 7);
        mainLayout.Controls.Add(albumTitleLabel, 0, 8);
        mainLayout.Controls.Add(albumTitleText, 0, 9);
        mainLayout.Controls.Add(albumPerformerLabel, 0, 10);
        mainLayout.Controls.Add(albumPerformerText, 0, 11);
        mainLayout.Controls.Add(applyAlbumInfoButton, 0, 12);
        mainLayout.Controls.Add(trackList, 0, 13);
        mainLayout.Controls.Add(trackButtons, 0, 14);
        mainLayout.Controls.Add(diagnosticsList, 0, 15);
        mainLayout.Controls.Add(repairButton, 0, 16);
        mainLayout.Controls.Add(statusText, 0, 17);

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
            Text = "打开(&O)",
            AccessibleName = "打开",
            Shortcut = Shortcut.CtrlO,
            Enabled = true
        };
        openMenu.Click += (_, _) => OpenDocument();

        saveMenu = new AccessibleMenuItem
        {
            Text = "保存(&S)",
            AccessibleName = "保存",
            Shortcut = Shortcut.CtrlS,
            Enabled = false
        };
        saveMenu.Click += (_, _) => SaveDocument();

        saveAsMenu = new AccessibleMenuItem
        {
            Text = "另存为(&A)",
            AccessibleName = "另存为",
            Shortcut = Shortcut.CtrlShiftS,
            Enabled = false
        };
        saveAsMenu.Click += (_, _) => SaveDocumentAs();

        importSongTextMenu = new AccessibleMenuItem
        {
            Text = "导入歌曲说明(&I)",
            AccessibleName = "导入歌曲说明",
            Shortcut = Shortcut.CtrlI,
            Enabled = true
        };
        importSongTextMenu.Click += (_, _) => ImportSongText();

        importAudioMenu = new AccessibleMenuItem
        {
            Text = "从音频新建(&N)",
            AccessibleName = "从音频新建",
            Shortcut = Shortcut.CtrlN,
            Enabled = true
        };
        importAudioMenu.Click += (_, _) => ImportAudio();

        batchImportMenu = new AccessibleMenuItem
        {
            Text = "批量导入文件夹(&F)",
            AccessibleName = "批量导入文件夹",
            Shortcut = Shortcut.CtrlShiftO,
            Enabled = true
        };
        batchImportMenu.Click += (_, _) => BatchImportFolders();

        audioSettingsMenu = new AccessibleMenuItem
        {
            Text = "音频设置(&P)",
            AccessibleName = "音频设置",
            Enabled = true
        };
        audioSettingsMenu.Click += (_, _) => OpenAudioSettings();

        exitMenu = new AccessibleMenuItem
        {
            Text = "退出(&X)",
            AccessibleName = "退出",
            Enabled = true
        };
        exitMenu.Click += (_, _) => Close();

        fileMenu = new AccessibleMenuItem
        {
            Text = "文件(&F)",
            AccessibleName = "文件"
        };
        _ = fileMenu.MenuItems.Add(openMenu);
        _ = fileMenu.MenuItems.Add(saveMenu);
        _ = fileMenu.MenuItems.Add(saveAsMenu);
        _ = fileMenu.MenuItems.Add(importSongTextMenu);
        _ = fileMenu.MenuItems.Add(importAudioMenu);
        _ = fileMenu.MenuItems.Add(batchImportMenu);
        _ = fileMenu.MenuItems.Add(new AccessibleMenuItem { Text = "-" });
        _ = fileMenu.MenuItems.Add(audioSettingsMenu);
        _ = fileMenu.MenuItems.Add(exitMenu);
        _ = mainMenu.MenuItems.Add(fileMenu);
    }

    private void CreateTrackMenu()
    {
        editSelectedMenu = new AccessibleMenuItem
        {
            Text = "编辑选中曲目(&E)",
            AccessibleName = "编辑选中曲目",
            Enabled = false
        };
        editSelectedMenu.Click += (_, _) => EditSelectedTrack();

        addTrackMenu = new AccessibleMenuItem
        {
            Text = "新增曲目(&N)",
            AccessibleName = "新增曲目",
            Enabled = false
        };
        addTrackMenu.Click += (_, _) => AddTrack();

        deleteSelectedMenu = new AccessibleMenuItem
        {
            Text = "删除选中曲目(&D)",
            AccessibleName = "删除选中曲目",
            Enabled = false
        };
        deleteSelectedMenu.Click += (_, _) => DeleteSelectedTrack();

        moveUpMenu = new AccessibleMenuItem
        {
            Text = "上移(&U)",
            AccessibleName = "上移",
            Shortcut = Shortcut.AltUpArrow,
            Enabled = false
        };
        moveUpMenu.Click += (_, _) => MoveSelectedTrack(-1);

        moveDownMenu = new AccessibleMenuItem
        {
            Text = "下移(&D)",
            AccessibleName = "下移",
            Shortcut = Shortcut.AltDownArrow,
            Enabled = false
        };
        moveDownMenu.Click += (_, _) => MoveSelectedTrack(1);

        trackMenu = new AccessibleMenuItem
        {
            Text = "曲目(&T)",
            AccessibleName = "曲目",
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
            Text = "验证文档(&V)",
            AccessibleName = "验证文档",
            Enabled = false
        };
        validateMenu.Click += (_, _) => ValidateDocument();

        diagnosticsMenu = new AccessibleMenuItem
        {
            Text = "诊断(&G)",
            AccessibleName = "诊断信息",
            Enabled = false
        };
        _ = diagnosticsMenu.MenuItems.Add(validateMenu);
        _ = mainMenu.MenuItems.Add(diagnosticsMenu);
    }

    private void CreateHelpMenu()
    {
        keyboardHelpMenu = new AccessibleMenuItem
        {
            Text = "键盘帮助(&K)",
            AccessibleName = "键盘帮助",
            Shortcut = Shortcut.F1,
            Enabled = true
        };
        keyboardHelpMenu.Click += (_, _) => ShowKeyboardHelp();

        var helpMenu = new AccessibleMenuItem
        {
            Text = "帮助(&H)",
            AccessibleName = "帮助"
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