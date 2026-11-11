using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Desktop.UI.Security;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using Desktop.ApiClient;
using Desktop.Models;
using Desktop.UI.Presentation;
using Desktop.UI.Settings;
using TaskStatus = Desktop.Models.TaskStatus;
using Timer = System.Windows.Forms.Timer;

namespace Desktop.UI.Forms
{
    internal sealed class MainForm : Form, IMainView
    {
        private readonly AppSettingsStore _settingsStore;
        private readonly TableLayoutPanel _layout;
        private readonly TextBox _baseUrl;
        private readonly TextBox _token;
        private readonly Button _connect;
        private readonly TextBox _keyword;
        private readonly CheckedListBox _sources;
        private readonly Button _search;
        private readonly Button _cancelSearch;
        private readonly ListView _sourceProgress;
        private readonly ListView _searchResults;
        private readonly Button _add;
        private readonly ListView _queue;
        private readonly Button _cancel;
        private readonly Button _retry;
        private readonly Button _openFolder;
        private readonly Button _refresh;
        private readonly Label _status;
        private readonly Timer _queueTimer;
        private readonly Timer _searchTimer;
        private readonly MenuStrip _mainMenu;
        private readonly ToolStripMenuItem _searchViewMenu;
        private readonly ToolStripMenuItem _queueViewMenu;
        private readonly ToolStripMenuItem _focusKeywordMenu;
        private readonly ToolStripMenuItem _searchMenu;
        private readonly ToolStripMenuItem _addMenu;
        private readonly ToolStripMenuItem _refreshMenu;
        private readonly ToolStripMenuItem _cancelMenu;
        private readonly ToolStripMenuItem _cancelSearchMenu;
        private readonly ToolStripMenuItem _retryMenu;
        private readonly ToolStripMenuItem _upstreamCheckMenu;
        private readonly ToolStripMenuItem _diagnosticsMenu;
        private readonly ToolStripMenuItem _sourceCookiesMenu;
        private readonly ToolStripMenuItem _proxySettingsMenu;

        private MainPresenter _presenter;
        private readonly Action<string> _launchFolder;
        private AppSettings _settings;
        private IReadOnlyList<string> _initialSourceIds = new List<string>();
        private IReadOnlyList<string> _selectedSongIds = new List<string>();
        private readonly List<SourceInfo> _sourceItems = new List<SourceInfo>();
        private Control _focusedBeforeBusy;
        private bool _isBusy;
        private int _pollSequence;
        private int _searchPollSequence;
        private int _activeSearchPollSequence;
        private int _activePollSequence;
        private int _statusNotificationAttempts;
        private int _pollStatusNotificationAttempts;
        private string _lastAnnouncedStatus;
        private bool _suppressBusyFocusRestore;

        public event EventHandler FocusKeywordRequested;
        public event EventHandler SearchRequested;
        public event EventHandler CancelSearchRequested;
        public event EventHandler AddSelectedRequested;
        public event EventHandler RefreshQueueRequested;
        public event EventHandler CancelRequested;
        public event EventHandler RetryRequested;

        public event EventHandler OpenFolderRequested;
        public event EventHandler UpstreamCheckRequested;
        public event EventHandler DiagnosticsRequested;

        public MainForm()
            : this(new EngineClient("http://127.0.0.1:8765", string.Empty), new AppSettings(), new AppSettingsStore())
        {
        }

        public MainForm(IEngineClient engineClient, AppSettings settings, AppSettingsStore settingsStore)
            : this(engineClient, settings, settingsStore, null)
        {
        }

        internal MainForm(
            IEngineClient engineClient,
            AppSettings settings,
            AppSettingsStore settingsStore,
            Action<string> launchFolder)
        {
            if (engineClient == null)
            {
                throw new ArgumentNullException(nameof(engineClient));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (settingsStore == null)
            {
                throw new ArgumentNullException(nameof(settingsStore));
            }

            _settings = settings;
            _settingsStore = settingsStore;
            _launchFolder = launchFolder ?? ExplorerFolderLauncher.OpenFolderAndSelectFile;
            _initialSourceIds = new List<string>(settings.SelectedSourceIds ?? new List<string>());

            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "MusicDLAccessible";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(880, 600);
            Size = new Size(settings.WindowWidth, settings.WindowHeight);

            _mainMenu = CreateMenu(
                out _searchViewMenu,
                out _queueViewMenu,
                out _focusKeywordMenu,
                out _searchMenu,
                out _cancelSearchMenu,
                out _addMenu,
                out _refreshMenu,
                out _cancelMenu,
                out _retryMenu,
                out _upstreamCheckMenu,
                out _diagnosticsMenu,
                out _sourceCookiesMenu,
                out _proxySettingsMenu);
            Controls.Add(_mainMenu);
            MainMenuStrip = _mainMenu;

            _layout = CreateLayout();
            Controls.Add(_layout);

            _baseUrl = CreateTextBox("BaseUrl", "引擎地址", 0);
            _token = CreateTextBox("Token", "访问令牌", 1);
            _token.UseSystemPasswordChar = true;
            _token.AccessibleDescription = "用于引擎身份验证，不会完整显示";
            _connect = CreateButton("Connect", "连接测试", 2, ConnectClicked);
            _keyword = CreateTextBox("Keyword", "关键词", 3);
            _sources = CreateSourcesList();
            _search = CreateButton("Search", "搜索", 5, SearchClicked);
            _cancelSearch = CreateButton("CancelSearch", "取消搜索", 6, CancelSearchClicked);
            _sourceProgress = CreateListView("SourceProgress", "音源进度", 7, SourceProgressColumns());
            _sourceProgress.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _sourceProgress.AllowColumnReorder = false;
            _searchResults = CreateListView("SearchResults", "搜索结果", 8, SearchColumns());
            _searchResults.ItemSelectionChanged += (sender, arguments) => UpdateSelectedSongIds();
            _add = CreateButton("Add", "添加到下载队列", 9, AddClicked);
            _queue = CreateListView("Queue", "下载队列", 10, QueueColumns());
            _queue.ItemSelectionChanged += (sender, arguments) => UpdateActionMenuState();
            _cancel = CreateButton("Cancel", "取消任务", 11, CancelClicked);
            _retry = CreateButton("Retry", "重试任务", 12, RetryClicked);
            _refresh = CreateButton("Refresh", "刷新队列", 13, RefreshClicked);
            _openFolder = CreateButton("OpenFolder", "打开所在文件夹", 14, OpenFolderClicked);
            _status = CreateStatus();
            _status.TabIndex = 15;

            Label baseUrlLabel = CreateLabel("引擎地址");
            Label tokenLabel = CreateLabel("访问令牌");
            Label keywordLabel = CreateLabel("关键词");
            Label sourcesLabel = CreateLabel("音源");

            AddRow(_layout, baseUrlLabel, 0, 3);
            AddRow(_layout, _baseUrl, 1, 3);
            AddRow(_layout, tokenLabel, 2, 3);
            AddRow(_layout, _token, 3, 3);
            AddRow(_layout, _connect, 4, 3);
            AddRow(_layout, keywordLabel, 5, 3);
            AddRow(_layout, _keyword, 6, 3);
            AddRow(_layout, sourcesLabel, 7, 3);
            AddRow(_layout, _sources, 8, 3, 140);
            _layout.Controls.Add(_search, 0, 9);
            _layout.Controls.Add(_cancelSearch, 1, 9);
            AddRow(_layout, _sourceProgress, 10, 3, 110);
            AddRow(_layout, _searchResults, 11, 3, 220);
            AddRow(_layout, _add, 12, 3);
            AddRow(_layout, _queue, 13, 3, 220);
            _layout.Controls.Add(_cancel, 0, 14);
            _layout.Controls.Add(_retry, 1, 14);
            _layout.Controls.Add(_refresh, 2, 14);
            _layout.Controls.Add(_openFolder, 0, 15);
            AddRow(_layout, _status, 16, 3);

            ShowSearchView();

            _queueTimer = new Timer
            {
                Interval = 1000,
                Enabled = false
            };
            _queueTimer.Tick += QueueTimerTick;

            _searchTimer = new Timer
            {
                Interval = 1000,
                Enabled = false
            };
            _searchTimer.Tick += SearchTimerTick;

            EngineClientFactoryForTests = (baseUrl, token) => new EngineClient(baseUrl, token);
            _presenter = new MainPresenter(
                engineClient,
                this,
                _settings.DownloadDirectory,
                _launchFolder);
            _presenter.SearchLimitPerSource = settings.LimitPerSource;
            SearchRequested += PresenterSearch;
            CancelSearchRequested += PresenterCancelSearch;
            AddSelectedRequested += PresenterAdd;
            RefreshQueueRequested += PresenterRefresh;
            CancelRequested += PresenterCancel;
            RetryRequested += PresenterRetry;
            OpenFolderRequested += PresenterOpenFolder;
            UpstreamCheckRequested += PresenterUpstreamCheck;
            DiagnosticsRequested += PresenterDiagnostics;
            Load += async (sender, arguments) =>
            {
                ApplySettings(_settings);
                await RunPresenterOperation(() => _presenter.InitializeAsync()).ConfigureAwait(true);
                bool initializedSuccessfully = !IsDisposed
                    && !Disposing
                    && string.IsNullOrEmpty(ErrorTextValue)
                    && _status.Text == "Connected";
                if (initializedSuccessfully)
                {
                    await SendPersistedRuntimeSettingsAsync(_presenter).ConfigureAwait(true);
                }

                if (initializedSuccessfully && string.IsNullOrEmpty(ErrorTextValue))
                {
                    _queueTimer.Start();
                }
            };
        }

        internal MenuStrip MainMenuForTests
        {
            get { return _mainMenu; }
        }

        internal MenuStrip ShortcutMenuForTests
        {
            get { return _mainMenu; }
        }

        internal Func<string, string, IEngineClient> EngineClientFactoryForTests { get; set; }

        internal Timer QueueTimerForTests
        {
            get { return _queueTimer; }
        }

        internal Timer SearchTimerForTests
        {
            get { return _searchTimer; }
        }

        internal Task PollSearchTimerForTestsAsync()
        {
            return PollSearchTimerAsync();
        }

        internal int StatusNotificationAttemptsForTests
        {
            get { return _statusNotificationAttempts; }
        }

        internal int PollStatusNotificationAttemptsForTests
        {
            get { return _pollStatusNotificationAttempts; }
        }

        internal string StatusTextForTests
        {
            get { return _status.Text; }
        }

        internal Task PollQueueForTestsAsync()
        {
            return PollQueueAsync();
        }

        public string Keyword
        {
            get { return _keyword.Text; }
            set { _keyword.Text = value ?? string.Empty; }
        }

        public string StatusText
        {
            set { SetStatus(value, Color.FromKnownColor(KnownColor.ControlText)); }
        }

        public string ErrorText
        {
            set { SetStatus(value, Color.Firebrick); }
        }

        public bool IsBusy
        {
            set { SetBusy(value); }
        }

        public void CompleteOperationWithoutFocus()
        {
            bool previousSuppression = _suppressBusyFocusRestore;
            _suppressBusyFocusRestore = true;
            try
            {
                SetBusy(false);
            }
            finally
            {
                _suppressBusyFocusRestore = previousSuppression;
            }
        }

        public bool QueueVisible
        {
            get { return _queue.Visible; }
        }

        public void SetSources(IReadOnlyList<SourceInfo> sources)
        {
            IReadOnlyList<string> selectedIds = GetSelectedSourceIds();
            if (selectedIds.Count == 0)
            {
                selectedIds = _initialSourceIds;
            }

            _sources.BeginUpdate();
            try
            {
                _sources.Items.Clear();
                _sourceItems.Clear();
                if (sources != null)
                {
                    foreach (SourceInfo source in sources)
                    {
                        if (source != null)
                        {
                            _sources.Items.Add(source.DisplayName ?? source.Id ?? string.Empty, false);
                            _sourceItems.Add(source);
                        }
                    }

                    for (int index = 0; index < _sources.Items.Count; index++)
                    {
                        SourceInfo source = index >= 0 && index < _sourceItems.Count ? _sourceItems[index] : null;
                        if (source != null && selectedIds.Contains(source.Id))
                        {
                            _sources.SetItemChecked(index, true);
                        }
                    }
                }
            }
            finally
            {
                _sources.EndUpdate();
            }
        }

        public void SetSourceProgress(IReadOnlyList<SourceProgressItem> progress)
        {
            HashSet<string> selectedSourceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (ListViewItem item in _sourceProgress.SelectedItems)
            {
                if (item != null && !string.IsNullOrEmpty(item.Name))
                {
                    selectedSourceIds.Add(item.Name);
                }
            }

            _sourceProgress.BeginUpdate();
            try
            {
                _sourceProgress.Items.Clear();
                if (progress != null)
                {
                    for (int index = 0; index < progress.Count; index++)
                    {
                        SourceProgressItem source = progress[index];
                        if (source == null)
                        {
                            continue;
                        }

                        var item = new ListViewItem(source.DisplayName ?? string.Empty);
                        item.SubItems.Add(source.Status ?? string.Empty);
                        item.SubItems.Add(source.ResultCount.ToString(CultureInfo.InvariantCulture));
                        item.SubItems.Add(source.Description ?? string.Empty);
                        item.Name = source.SourceId ?? string.Empty;
                        item.Tag = source;
                        item.Selected = selectedSourceIds.Contains(item.Name);
                        _sourceProgress.Items.Add(item);
                    }
                }
            }
            finally
            {
                _sourceProgress.EndUpdate();
            }
        }

        public void SetSearchResults(IReadOnlyList<Song> songs)
        {
            _searchResults.BeginUpdate();
            try
            {
                _searchResults.SelectedItems.Clear();
                _searchResults.Items.Clear();
                if (songs != null)
                {
                    foreach (Song song in songs)
                    {
                        if (song == null)
                        {
                            continue;
                        }

                        ListViewItem item = new ListViewItem(song.Title ?? string.Empty);
                        item.SubItems.Add(JoinArtists(song.Artists));
                        item.SubItems.Add(song.Album ?? string.Empty);
                        item.SubItems.Add(song.Source ?? string.Empty);
                        item.SubItems.Add(song.Ext ?? string.Empty);
                        item.SubItems.Add(FormatDuration(song.DurationSeconds));
                        item.Tag = song;
                        _searchResults.Items.Add(item);
                    }
                }
            }
            finally
            {
                _searchResults.EndUpdate();
            }

            _selectedSongIds = new List<string>();
        }


        public void AppendSearchResults(IReadOnlyList<Song> songs)
        {
            var existingSongIds = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < _searchResults.Items.Count; index++)
            {
                Song existingSong = _searchResults.Items[index].Tag as Song;
                if (existingSong != null && !string.IsNullOrEmpty(existingSong.SongId))
                {
                    existingSongIds.Add(existingSong.SongId);
                }
            }

            _searchResults.BeginUpdate();
            try
            {
                if (songs != null)
                {
                    for (int index = 0; index < songs.Count; index++)
                    {
                        Song song = songs[index];
                        if (song == null || string.IsNullOrEmpty(song.SongId) || existingSongIds.Contains(song.SongId))
                        {
                            continue;
                        }

                        existingSongIds.Add(song.SongId);

                        ListViewItem item = new ListViewItem(song.Title ?? string.Empty);
                        item.SubItems.Add(JoinArtists(song.Artists));
                        item.SubItems.Add(song.Album ?? string.Empty);
                        item.SubItems.Add(song.Source ?? string.Empty);
                        item.SubItems.Add(song.Ext ?? string.Empty);
                        item.SubItems.Add(FormatDuration(song.DurationSeconds));
                        item.Tag = song;
                        _searchResults.Items.Add(item);
                    }
                }
            }
            finally
            {
                _searchResults.EndUpdate();
            }
        }

        internal void SyncSearchSelectionForTests()
        {
            UpdateSelectedSongIds();
        }

        private void UpdateSelectedSongIds()
        {
            List<string> ids = new List<string>();
            foreach (ListViewItem item in _searchResults.SelectedItems)
            {
                Song song = item.Tag as Song;
                if (song != null && !string.IsNullOrEmpty(song.SongId) && !ids.Contains(song.SongId))
                {
                    ids.Add(song.SongId);
                }
            }

            _selectedSongIds = ids;
        }

        public void ShowDiagnostics(DiagnosticsInfo diagnostics)
        {
            if (diagnostics == null || IsDisposed || Disposing)
            {
                return;
            }

            Func<DiagnosticsInfo, DialogResult> showDialog = ShowDiagnosticsDialogForTests;
            if (showDialog != null)
            {
                showDialog(diagnostics);
                return;
            }

            using (DiagnosticsForm dialog = new DiagnosticsForm(diagnostics))
            {
                dialog.ShowDialog(this);
            }
        }

        public void SetTasks(IReadOnlyList<DownloadTask> tasks)
        {
            List<string> selectedTaskIds = GetSelectedTaskIds();
            _queue.BeginUpdate();
            try
            {
                _queue.Items.Clear();
                if (tasks != null)
                {
                    foreach (DownloadTask task in tasks)
                    {
                        if (task == null || string.IsNullOrEmpty(task.TaskId))
                        {
                            continue;
                        }

                        ListViewItem item = new ListViewItem(task.Title ?? string.Empty);
                        item.SubItems.Add(task.Source ?? string.Empty);
                        item.SubItems.Add(task.Status.ToString());
                        item.SubItems.Add(FormatProgress(task));
                        item.SubItems.Add(FormatMegabytes(task.DownloadedBytes));
                        item.SubItems.Add(FormatQueuePath(task));
                        item.SubItems.Add(FormatQueueError(task));
                        item.Name = task.TaskId;
                        item.Tag = task;
                        _queue.Items.Add(item);
                    }

                    foreach (ListViewItem item in _queue.Items)
                    {
                        if (item != null && selectedTaskIds.Contains(item.Name))
                        {
                            item.Selected = true;
                        }
                    }
                }
            }
            finally
            {
                _queue.EndUpdate();
            }

            UpdateActionMenuState();
        }

        public IReadOnlyList<string> GetSelectedSourceIds()
        {
            List<string> ids = new List<string>();
            foreach (int index in _sources.CheckedIndices)
            {
                SourceInfo source = index >= 0 && index < _sourceItems.Count ? _sourceItems[index] : null;
                if (source != null && !string.IsNullOrEmpty(source.Id) && !ids.Contains(source.Id))
                {
                    ids.Add(source.Id);
                }
            }

            return ids;
        }

        public IReadOnlyList<string> GetSelectedSongIds()
        {
            return new List<string>(_selectedSongIds);
        }
        private List<string> GetSelectedTaskIds()
        {
            List<string> ids = new List<string>();
            foreach (ListViewItem item in _queue.SelectedItems)
            {
                if (item != null && !string.IsNullOrEmpty(item.Name) && !ids.Contains(item.Name))
                {
                    ids.Add(item.Name);
                }
            }

            return ids;
        }

        public DownloadTask GetSelectedDownloadTask()
        {
            if (_queue.SelectedItems.Count == 0)
            {
                return null;
            }

            return _queue.SelectedItems[0].Tag as DownloadTask;
        }

        public string GetSelectedTaskId()
        {
            if (_queue.SelectedItems.Count == 0)
            {
                return null;
            }

            DownloadTask task = _queue.SelectedItems[0].Tag as DownloadTask;
            return task == null ? _queue.SelectedItems[0].Name : task.TaskId;
        }

        protected override void OnFormClosing(FormClosingEventArgs arguments)
        {
            _queueTimer.Stop();
            _searchTimer.Stop();
            base.OnFormClosing(arguments);
        }

        protected override void OnFormClosed(FormClosedEventArgs arguments)
        {
            _queueTimer.Dispose();
            _searchTimer.Stop();
            _searchTimer.Dispose();
            SearchRequested -= PresenterSearch;
            CancelSearchRequested -= PresenterCancelSearch;
            AddSelectedRequested -= PresenterAdd;
            RefreshQueueRequested -= PresenterRefresh;
            CancelRequested -= PresenterCancel;
            RetryRequested -= PresenterRetry;
            OpenFolderRequested -= PresenterOpenFolder;
            UpstreamCheckRequested -= PresenterUpstreamCheck;
            base.OnFormClosed(arguments);
        }

        private static TableLayoutPanel CreateLayout()
        {
            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Name = "Layout";
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 3;
            layout.RowCount = 17;
            layout.Padding = new Padding(12);
            layout.TabStop = false;
            layout.TabIndex = 100;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            for (int index = 1; index < layout.RowCount; index++)
            {
                layout.RowStyles.Add(index == 8 || index == 10 || index == 12
                    ? new RowStyle(SizeType.Absolute, index == 8 ? 150F : index == 10 ? 110F : 230F)
                    : new RowStyle(SizeType.AutoSize));
            }

            return layout;
        }

        private static Label CreateLabel(string text)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.TabStop = false;
            label.Margin = new Padding(3, 12, 3, 3);
            return label;
        }

        private static TextBox CreateTextBox(string name, string accessibleName, int tabIndex)
        {
            TextBox textBox = new TextBox();
            textBox.Name = name;
            textBox.AccessibleName = accessibleName;
            textBox.TabIndex = tabIndex;
            textBox.Dock = DockStyle.Fill;
            textBox.Margin = new Padding(3);
            return textBox;
        }

        private static Button CreateButton(string name, string accessibleName, int tabIndex, EventHandler clicked)
        {
            Button button = new Button();
            button.Name = name;
            button.AccessibleName = accessibleName;
            button.TabIndex = tabIndex;
            button.Text = accessibleName;
            button.AutoSize = true;
            button.MinimumSize = new Size(110, 32);
            button.Margin = new Padding(3, 10, 3, 10);
            button.Click += clicked;
            return button;
        }

        private CheckedListBox CreateSourcesList()
        {
            CheckedListBox list = new CheckedListBox();
            list.Name = "Sources";
            list.AccessibleName = "音源";
            list.TabIndex = 4;
            list.CheckOnClick = true;
            list.Dock = DockStyle.Fill;
            list.SelectionMode = SelectionMode.One;
            return list;
        }

        private static ListView CreateListView(
            string name,
            string accessibleName,
            int tabIndex,
            params string[] columns)
        {
            ListView list = new ListView();
            list.Name = name;
            list.AccessibleName = accessibleName;
            list.TabIndex = tabIndex;
            list.View = View.Details;
            list.FullRowSelect = true;
            list.MultiSelect = true;
            list.HideSelection = false;
            list.Dock = DockStyle.Fill;
            list.Margin = new Padding(3, 10, 3, 10);
            foreach (string column in columns)
            {
                list.Columns.Add(column, 130);
            }

            list.Columns[0].Width = 210;
            list.Columns[list.Columns.Count - 1].Width = 180;
            return list;
        }

        private Label CreateStatus()
        {
            Label status = new Label();
            status.Name = "Status";
            status.AccessibleName = "状态";
            status.Text = "就绪";
            status.AutoSize = false;
            status.AutoEllipsis = false;
            status.Height = 58;
            status.TextAlign = ContentAlignment.TopLeft;
            status.TabStop = false;
            status.TabIndex = 12;
            status.Dock = DockStyle.Fill;
            return status;
        }

        private static string[] SourceProgressColumns()
        {
            return new[] { "音源", "状态", "结果数", "说明" };
        }

        private static string[] SearchColumns()
        {
            return new[] { "标题", "歌手", "专辑", "音源", "音质", "时长" };
        }

        private static string[] QueueColumns()
        {
            return new[] { "标题", "音源", "状态", "进度", "已下载", "保存路径", "失败原因" };
        }

        private static void AddRow(TableLayoutPanel layout, Control control, int row, int columnSpan, int? height = null)
        {
            layout.Controls.Add(control, 0, row);
            if (columnSpan > 1)
            {
                layout.SetColumnSpan(control, columnSpan);
            }

            if (height.HasValue)
            {
                control.Height = height.Value;
            }
        }

        private MenuStrip CreateMenu(
            out ToolStripMenuItem searchView,
            out ToolStripMenuItem queueView,
            out ToolStripMenuItem focusKeyword,
            out ToolStripMenuItem search,
            out ToolStripMenuItem cancelSearch,
            out ToolStripMenuItem add,
            out ToolStripMenuItem refresh,
            out ToolStripMenuItem cancel,
            out ToolStripMenuItem retry,
            out ToolStripMenuItem upstreamCheck,
            out ToolStripMenuItem diagnostics,
            out ToolStripMenuItem sourceCookies,
            out ToolStripMenuItem proxySettings)
        {
            MenuStrip menu = new MenuStrip();
            menu.Name = "主菜单";
            menu.TabStop = false;
            menu.TabIndex = 0;

            ToolStripMenuItem fileMenu = new ToolStripMenuItem("文件(&F)");
            ToolStripMenuItem settingsMenu = CreateMenuItem(
                "Settings",
                "设置",
                null,
                SettingsClicked);
            settingsMenu.AccessibleName = "设置";
            ToolStripMenuItem exitMenu = new ToolStripMenuItem(
                "退出",
                null,
                (sender, arguments) => Close());
            exitMenu.Name = "Exit";
            exitMenu.AccessibleName = "退出";
            fileMenu.DropDownItems.Add(settingsMenu);
            fileMenu.DropDownItems.Add(exitMenu);

            focusKeyword = CreateMenuItem(
                "FocusKeyword",
                "聚焦关键词",
                Keys.Control | Keys.L,
                (sender, arguments) => FocusKeyword());
            search = CreateMenuItem("Search", "搜索", Keys.Control | Keys.Enter, SearchClicked);
            cancelSearch = CreateMenuItem(
                "CancelSearch",
                "取消搜索",
                Keys.Control | Keys.Shift | Keys.C,
                CancelSearchClicked);
            add = CreateMenuItem("Add", "添加到下载队列", Keys.Control | Keys.D, AddClicked);
            refresh = CreateMenuItem("Refresh", "刷新队列", Keys.F5, RefreshClicked);
            cancel = CreateMenuItem("Cancel", "取消任务", Keys.Control | Keys.Delete, CancelClicked);
            retry = CreateMenuItem("Retry", "重试任务", Keys.Control | Keys.R, RetryClicked);
            ToolStripMenuItem actionMenu = new ToolStripMenuItem("操作(&O)");
            actionMenu.DropDownItems.Add(focusKeyword);
            actionMenu.DropDownItems.Add(search);
            actionMenu.DropDownItems.Add(cancelSearch);
            actionMenu.DropDownItems.Add(add);
            actionMenu.DropDownItems.Add(new ToolStripSeparator());
            actionMenu.DropDownItems.Add(refresh);
            actionMenu.DropDownItems.Add(cancel);
            actionMenu.DropDownItems.Add(retry);

            searchView = CreateMenuItem("SearchView", "搜索", null, (sender, arguments) => ShowSearchView());
            searchView.CheckOnClick = true;
            queueView = CreateMenuItem("QueueView", "下载队列", null, (sender, arguments) => ShowQueueView());
            queueView.CheckOnClick = true;
            ToolStripMenuItem viewMenu = new ToolStripMenuItem("视图(&V)");
            viewMenu.DropDownItems.Add(searchView);
            viewMenu.DropDownItems.Add(queueView);

            ToolStripMenuItem upstreamMenuItem = CreateMenuItem(
                "CheckUpstream",
                "检查上游更新",
                null,
                UpstreamCheckClicked);
            upstreamMenuItem.AccessibleName = "检查上游更新";
            ToolStripMenuItem toolsMenu = new ToolStripMenuItem("工具(&T)");
            toolsMenu.DropDownItems.Add(upstreamMenuItem);
            ToolStripMenuItem diagnosticsMenuItem = CreateMenuItem(
                "Diagnostics",
                "引擎诊断",
                null,
                DiagnosticsClicked);
            diagnosticsMenuItem.AccessibleName = "引擎诊断";
            ToolStripMenuItem sourceCookiesMenuItem = CreateMenuItem(
                "SourceCookies",
                "Cookie 设置",
                null,
                SourceCookieClicked);
            sourceCookiesMenuItem.AccessibleName = "Cookie 设置";
            toolsMenu.DropDownItems.Add(sourceCookiesMenuItem);
            ToolStripMenuItem proxySettingsMenuItem = CreateMenuItem(
                "ProxySettings",
                "\u4ee3\u7406\u8bbe\u7f6e",
                null,
                ProxySettingsClicked);
            proxySettingsMenuItem.AccessibleName = "\u4ee3\u7406\u8bbe\u7f6e";
            toolsMenu.DropDownItems.Add(proxySettingsMenuItem);
            toolsMenu.DropDownItems.Add(diagnosticsMenuItem);
            ToolStripMenuItem helpMenu = new ToolStripMenuItem("帮助(&H)");
            helpMenu.DropDownItems.Add(new ToolStripMenuItem(
                "键盘说明",
                null,
                (sender, arguments) => StatusText = "Ctrl+L 聚焦关键词，Ctrl+Enter 搜索，Ctrl+Shift+C 取消搜索，Ctrl+D 添加，F5 刷新队列，Ctrl+Delete 取消任务，Ctrl+R 重试任务。"));

            menu.Items.Add(fileMenu);
            menu.Items.Add(actionMenu);
            menu.Items.Add(viewMenu);
            menu.Items.Add(toolsMenu);
            menu.Items.Add(helpMenu);
            upstreamCheck = upstreamMenuItem;
            diagnostics = diagnosticsMenuItem;
            sourceCookies = sourceCookiesMenuItem;
            proxySettings = proxySettingsMenuItem;
            return menu;
        }

        private static ToolStripMenuItem CreateMenuItem(
            string name,
            string text,
            Keys? shortcutKeys,
            EventHandler clicked)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text, null, clicked);
            item.Name = name;
            if (shortcutKeys.HasValue)
            {
                item.ShortcutKeys = shortcutKeys.Value;
            }

            return item;
        }

        internal void ApplySettingsDialogResult(DialogResult result)
        {
            if (result == DialogResult.OK)
            {
                _presenter.SearchLimitPerSource = _settings.LimitPerSource;
                StatusText = "设置已保存。下载目录将在下次启动引擎时生效。";
            }
            else
            {
                StatusText = "已取消设置。";
            }
        }

        private void SettingsClicked(object sender, EventArgs arguments)
        {
            DialogResult result;
            using (SettingsForm dialog = new SettingsForm(_settings, _settingsStore))
            {
                result = dialog.ShowDialog(this);
            }

            ApplySettingsDialogResult(result);
        }

        private void FocusKeyword()
        {
            if (_keyword.Visible && _keyword.Enabled && _keyword.CanFocus)
            {
                _keyword.Focus();
            }

            FocusKeywordRequested?.Invoke(this, EventArgs.Empty);
        }

        private void ShowSearchView()
        {
            _baseUrl.Visible = true;
            _token.Visible = true;
            _connect.Visible = true;
            _keyword.Visible = true;
            _sources.Visible = true;
            _search.Visible = true;
            _cancelSearch.Visible = true;
            _sourceProgress.Visible = true;
            _searchResults.Visible = true;
            _queue.Visible = false;
            _add.Visible = true;
            _cancel.Visible = false;
            _retry.Visible = false;
            _openFolder.Visible = false;
            _refresh.Visible = false;
            _searchViewMenu.Checked = true;
            _queueViewMenu.Checked = false;
            UpdateActionMenuState();
        }

        private void ShowQueueView()
        {
            _baseUrl.Visible = false;
            _token.Visible = false;
            _connect.Visible = false;
            _keyword.Visible = false;
            _sources.Visible = false;
            _search.Visible = false;
            _cancelSearch.Visible = false;
            _sourceProgress.Visible = false;
            _searchResults.Visible = false;
            _queue.Visible = true;
            _add.Visible = false;
            _cancel.Visible = true;
            _retry.Visible = true;
            _refresh.Visible = true;
            _openFolder.Visible = true;
            _searchViewMenu.Checked = false;
            _queueViewMenu.Checked = true;
            UpdateActionMenuState();
        }

        private void UpstreamCheckClicked(object sender, EventArgs arguments)
        {
            UpstreamCheckRequested?.Invoke(sender, arguments);
        }

        private void SourceCookieClicked(object sender, EventArgs arguments)
        {
            using (SourceCookieForm dialog = new SourceCookieForm(
                _settings,
                _settingsStore,
                new ProtectedSettings(),
                cookies => _presenter.UpdateSourceCookiesAsync(cookies)))
            {
                dialog.ShowDialog(this);
                if (!string.IsNullOrEmpty(dialog.ResultMessage))
                {
                    StatusText = dialog.ResultMessage;
                }
            }
        }

        private void ProxySettingsClicked(object sender, EventArgs arguments)
        {
            using (ProxySettingsForm dialog = new ProxySettingsForm(
                _settings,
                _settingsStore,
                new ProtectedSettings(),
                proxy => _presenter.UpdateProxyAsync(proxy)))
            {
                dialog.ShowDialog(this);
                if (!string.IsNullOrEmpty(dialog.ResultMessage))
                {
                    StatusText = dialog.ResultMessage;
                }
            }
        }

        private void DiagnosticsClicked(object sender, EventArgs arguments)
        {
            DiagnosticsRequested?.Invoke(sender, arguments);
        }

        private void SearchClicked(object sender, EventArgs arguments)
        {
            SearchRequested?.Invoke(sender, arguments);
        }

        private void CancelSearchClicked(object sender, EventArgs arguments)
        {
            CancelSearchRequested?.Invoke(sender, arguments);
        }

        private async void PresenterSearch(object sender, EventArgs arguments)
        {
            bool started = await RunPresenterOperationForResult(() => _presenter.StartSearchAsync())
                .ConfigureAwait(true);
            UpdateActionMenuState();
            if (started && !IsDisposed && !Disposing)
            {
                _searchTimer.Start();
            }
        }

        private async void PresenterCancelSearch(object sender, EventArgs arguments)
        {
            if (_presenter == null || IsDisposed || Disposing)
            {
                return;
            }

            _cancelSearch.Enabled = false;
            _cancelSearchMenu.Enabled = false;
            try
            {
                await _presenter.CancelSearchAsync().ConfigureAwait(true);
            }
            finally
            {
                if (!IsDisposed && !Disposing)
                {
                    UpdateActionMenuState();
                    if (!_presenter.IsSearchRunning)
                    {
                        StopSearchTimer();
                    }
                }
            }
        }

        private async void ConnectClicked(object sender, EventArgs arguments)
        {
            await TestConnectionAsync().ConfigureAwait(true);
        }

        private void AddClicked(object sender, EventArgs arguments)
        {
            AddSelectedRequested?.Invoke(sender, arguments);
        }

        private async void PresenterAdd(object sender, EventArgs arguments)
        {
            await RunPresenterOperation(() => _presenter.AddSelectedAsync()).ConfigureAwait(true);
        }

        private void RefreshClicked(object sender, EventArgs arguments)
        {
            RefreshQueueRequested?.Invoke(sender, arguments);
        }

        private async void PresenterRefresh(object sender, EventArgs arguments)
        {
            await RunPresenterOperation(() => _presenter.RefreshQueueAsync()).ConfigureAwait(true);
        }

        private async void QueueTimerTick(object sender, EventArgs arguments)
        {
            await PollQueueAsync().ConfigureAwait(true);
        }

        private async void SearchTimerTick(object sender, EventArgs arguments)
        {
            await PollSearchTimerAsync().ConfigureAwait(true);
        }

        private async Task PollSearchTimerAsync()
        {
            if (_presenter == null || IsDisposed || Disposing)
            {
                StopSearchTimer();
                return;
            }

            int sequence = Interlocked.Increment(ref _searchPollSequence);
            if (Interlocked.CompareExchange(ref _activeSearchPollSequence, sequence, 0) != 0)
            {
                // Search ticks must not overlap while the previous async poll is outstanding.
                return;
            }

            try
            {
                await _presenter.PollSearchAsync().ConfigureAwait(true);
                UpdateActionMenuState();
            }
            finally
            {
                Interlocked.CompareExchange(ref _activeSearchPollSequence, 0, sequence);
            }

            if (IsDisposed || Disposing || _presenter == null || !_presenter.IsSearchRunning)
            {
                StopSearchTimer();
            }
            else
            {
                _searchTimer.Start();
            }
        }

        private void StopSearchTimer()
        {
            if (_searchTimer != null && !IsDisposed && !Disposing)
            {
                _searchTimer.Stop();
            }
        }

        private async Task PollQueueAsync()
        {
            if (_presenter == null || IsDisposed || Disposing)
            {
                return;
            }

            int sequence = Interlocked.Increment(ref _pollSequence);
            if (Interlocked.CompareExchange(ref _activePollSequence, sequence, 0) != 0)
            {
                // An overlapping tick must never invalidate the active poll's status ownership.
                return;
            }

            try
            {
                await RunPresenterOperation(() => _presenter.PollTickAsync()).ConfigureAwait(true);
            }
            finally
            {
                Interlocked.CompareExchange(ref _activePollSequence, 0, sequence);
            }
        }

        private void CancelClicked(object sender, EventArgs arguments)
        {
            CancelRequested?.Invoke(sender, arguments);
        }

        private async void PresenterCancel(object sender, EventArgs arguments)
        {
            await RunPresenterOperation(() => _presenter.CancelSelectedAsync()).ConfigureAwait(true);
        }

        private void OpenFolderClicked(object sender, EventArgs arguments)
        {
            OpenFolderRequested?.Invoke(sender, arguments);
        }

        private void PresenterOpenFolder(object sender, EventArgs arguments)
        {
            if (_presenter != null)
            {
                _presenter.OpenSelectedFolder();
            }
        }

        private void RetryClicked(object sender, EventArgs arguments)
        {
            RetryRequested?.Invoke(sender, arguments);
        }

        private async void PresenterRetry(object sender, EventArgs arguments)
        {
            await RunPresenterOperation(() => _presenter.RetrySelectedAsync()).ConfigureAwait(true);
        }

        private async void PresenterUpstreamCheck(object sender, EventArgs arguments)
        {
            await RunPresenterOperation(() => _presenter.CheckUpstreamAsync()).ConfigureAwait(true);
        }

        private async void PresenterDiagnostics(object sender, EventArgs arguments)
        {
            await RunPresenterOperation(() => _presenter.LoadDiagnosticsAsync()).ConfigureAwait(true);
        }

        internal Func<DiagnosticsInfo, DialogResult> ShowDiagnosticsDialogForTests { get; set; }

        internal Task ConnectionTestForTestsAsync()
        {
            return TestConnectionAsync();
        }

        private async Task TestConnectionAsync()
        {
            if (_isBusy)
            {
                return;
            }

            SetBusy(true);
            try
            {
                await TestConnectionCoreAsync().ConfigureAwait(true);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task TestConnectionCoreAsync()
        {
            string baseUrl = _baseUrl.Text.Trim();
            string token = _token.Text;
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri parsedUrl)
                || (parsedUrl.Scheme != Uri.UriSchemeHttp && parsedUrl.Scheme != Uri.UriSchemeHttps))
            {
                ErrorText = "请输入有效的引擎地址";
                return;
            }

            if (string.IsNullOrEmpty(token))
            {
                ErrorText = "请输入访问令牌";
                return;
            }

            MainPresenter candidate = null;
            try
            {
                candidate = new MainPresenter(
                    EngineClientFactoryForTests(baseUrl, token),
                    this,
                    _settings.DownloadDirectory,
                    _launchFolder);
                candidate.SearchLimitPerSource = _presenter.SearchLimitPerSource;
                await candidate.InitializeAsync().ConfigureAwait(true);
                bool initializedSuccessfully = string.IsNullOrEmpty(ErrorTextValue)
                    && _status.Text == "Connected";
                if (initializedSuccessfully)
                {
                    await SendPersistedRuntimeSettingsAsync(candidate).ConfigureAwait(true);
                }

                if (initializedSuccessfully && string.IsNullOrEmpty(ErrorTextValue))
                {
                    _presenter = candidate;
                    _settings = ReadCurrentSettings();
                    _settingsStore.Save(_settings);
                    StatusText = "连接成功";
                }
            }
            catch (Exception exception)
            {
                ErrorText = "Unexpected error: " + exception.GetType().Name;
            }
        }

        private string ErrorTextValue
        {
            get { return _status.ForeColor == Color.Firebrick ? _status.Text : string.Empty; }
        }

        private async Task SendPersistedRuntimeSettingsAsync(MainPresenter presenter)
        {
            await SendPersistedSourceCookiesAsync(presenter).ConfigureAwait(true);
            if (!string.IsNullOrEmpty(ErrorTextValue))
            {
                return;
            }

            await SendPersistedProxyAsync(presenter).ConfigureAwait(true);
        }

        private async Task SendPersistedProxyAsync(MainPresenter presenter)
        {
            if (presenter == null || string.IsNullOrWhiteSpace(_settings.EncryptedProxyConfiguration))
            {
                return;
            }

            ProxyConfiguration proxy = new ProtectedSettings()
                .UnprotectProxyConfiguration(_settings.EncryptedProxyConfiguration);
            await presenter.UpdateProxyAsync(proxy, false).ConfigureAwait(true);
        }

        private async Task SendPersistedSourceCookiesAsync(MainPresenter presenter)
        {
            if (presenter == null || string.IsNullOrWhiteSpace(_settings.EncryptedSourceCookies))
            {
                return;
            }

            IReadOnlyDictionary<string, string> cookies = new ProtectedSettings()
                .Unprotect(_settings.EncryptedSourceCookies);
            if (cookies.Count > 0)
            {
                await presenter.UpdateSourceCookiesAsync(cookies, false).ConfigureAwait(true);
            }
        }

        private AppSettings ReadCurrentSettings()
        {
            return new AppSettings
            {
                BaseUrl = _baseUrl.Text.Trim(),
                Token = _token.Text,
                SelectedSourceIds = new List<string>(GetSelectedSourceIds()),
                DownloadDirectory = _settings.DownloadDirectory,
                LimitPerSource = _presenter.SearchLimitPerSource,
                EncryptedSourceCookies = _settings.EncryptedSourceCookies,
                EncryptedProxyConfiguration = _settings.EncryptedProxyConfiguration,
                WindowWidth = Width,
                WindowHeight = Height
            };
        }

        private void ApplySettings(AppSettings settings)
        {
            _baseUrl.Text = settings.BaseUrl ?? "http://127.0.0.1:8765";
            _token.Text = settings.Token ?? string.Empty;
            _initialSourceIds = new List<string>(settings.SelectedSourceIds ?? new List<string>());
        }

        private async Task RunPresenterOperation(Func<Task> operation)
        {
            if (operation == null)
            {
                return;
            }

            try
            {
                await operation().ConfigureAwait(true);
            }
            catch (Exception exception)
            {
                ErrorText = "Unexpected error: " + exception.GetType().Name;
            }
        }

        private async Task<bool> RunPresenterOperationForResult(Func<Task<bool>> operation)
        {
            if (operation == null)
            {
                return false;
            }

            try
            {
                return await operation().ConfigureAwait(true);
            }
            catch (Exception exception)
            {
                ErrorText = "Unexpected error: " + exception.GetType().Name;
                return false;
            }
        }

        private void UpdateActionMenuState()
        {
            bool searchActionsEnabled = !_isBusy && _search.Visible;
            bool queueActionsEnabled = !_isBusy && _refresh.Visible;
            _upstreamCheckMenu.Enabled = !_isBusy;
            _diagnosticsMenu.Enabled = !_isBusy;
            _sourceCookiesMenu.Enabled = !_isBusy;
            _proxySettingsMenu.Enabled = !_isBusy;
            bool searchCancellationEnabled = _presenter != null
                && _presenter.CanCancelSearch
                && _search.Visible;
            _cancelSearchMenu.Enabled = searchCancellationEnabled;
            _cancelSearch.Enabled = searchCancellationEnabled;
            _focusKeywordMenu.Enabled = searchActionsEnabled;
            _searchMenu.Enabled = searchActionsEnabled;
            _addMenu.Enabled = searchActionsEnabled;
            _refreshMenu.Enabled = queueActionsEnabled;
            _cancelMenu.Enabled = queueActionsEnabled;
            _retryMenu.Enabled = queueActionsEnabled;
            _openFolder.Enabled = queueActionsEnabled && IsSelectedCompletedDownload();
        }

        private void SetStatus(string text, Color color)
        {
            string message = text ?? string.Empty;
            _status.Text = message;
            _status.ForeColor = color;
            bool isQueuePollStatusUpdate = _activePollSequence != 0;
            bool isSearchPollStatusUpdate = _activeSearchPollSequence != 0;
            bool isPollStatusUpdate = isQueuePollStatusUpdate || isSearchPollStatusUpdate;
            bool shouldAnnounce = message.Length > 0
                && (!isPollStatusUpdate
                    || !string.Equals(message, _lastAnnouncedStatus, StringComparison.Ordinal));
            if (shouldAnnounce)
            {
                _statusNotificationAttempts++;
                if (isPollStatusUpdate)
                {
                    _pollStatusNotificationAttempts++;
                }

                try
                {
                    _status.AccessibilityObject.RaiseAutomationNotification(
                        AutomationNotificationKind.Other,
                        AutomationNotificationProcessing.ImportantMostRecent,
                        message);
                    _lastAnnouncedStatus = message;
                }
                catch (Exception)
                {
                    // The visible label remains the fallback when UIA notification is unavailable.
                }
            }
        }

        private void SetBusy(bool isBusy)
        {
            if (isBusy == _isBusy)
            {
                return;
            }

            _isBusy = isBusy;
            UpdateActionMenuState();
            _connect.Enabled = !isBusy;
            _search.Enabled = !isBusy;
            _add.Enabled = !isBusy;
            _cancel.Enabled = !isBusy;
            _retry.Enabled = !isBusy;
            _refresh.Enabled = !isBusy;
            if (isBusy)
            {
                _focusedBeforeBusy = ActiveControl;
                return;
            }

            Control focused = _focusedBeforeBusy;
            _focusedBeforeBusy = null;
            if (!_suppressBusyFocusRestore && focused != null && focused.Visible && focused.Enabled && focused.CanFocus)
            {
                focused.Focus();
            }
        }

        private bool IsSelectedCompletedDownload()
        {
            DownloadTask task = GetSelectedDownloadTask();
            return task != null
                && task.Status == TaskStatus.Completed
                && task.FileAvailable
                && !string.IsNullOrWhiteSpace(task.FilePath);
        }

        private static string FormatQueueError(DownloadTask task)
        {
            if (task == null || string.IsNullOrWhiteSpace(task.ErrorCode))
            {
                return string.Empty;
            }

            return ErrorCatalog.Normalize(task.ErrorCode).Message;
        }

        private static string FormatQueuePath(DownloadTask task)
        {
            if (task == null
                || task.Status != TaskStatus.Completed
                || !task.FileAvailable
                || string.IsNullOrWhiteSpace(task.FilePath))
            {
                return "—";
            }

            return task.FilePath;
        }

        private static string FormatProgress(DownloadTask task)
        {
            if (task == null
                || !task.TotalBytes.HasValue
                || task.TotalBytes.Value <= 0
                || !task.SpeedBytesPerSecond.HasValue)
            {
                return "进度未知";
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}% | {1} / {2} | {3}/s",
                task.Progress.ToString(CultureInfo.InvariantCulture),
                FormatMegabytes(task.DownloadedBytes),
                FormatMegabytes(task.TotalBytes.Value),
                FormatMegabytes(task.SpeedBytesPerSecond.Value));
        }

        private static string FormatMegabytes(long byteCount)
        {
            return (byteCount / 1048576D)
                .ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        private static string JoinArtists(string[] artists)
        {
            if (artists == null || artists.Length == 0)
            {
                return string.Empty;
            }

            return string.Join("、", artists.Where(artist => !string.IsNullOrEmpty(artist)));
        }

        private static string FormatDuration(int? durationSeconds)
        {
            if (!durationSeconds.HasValue || durationSeconds.Value < 0)
            {
                return string.Empty;
            }

            TimeSpan duration = TimeSpan.FromSeconds(durationSeconds.Value);
            return duration.Hours > 0
                ? duration.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
                : duration.ToString(@"m\:ss", CultureInfo.InvariantCulture);
        }
    }
}
