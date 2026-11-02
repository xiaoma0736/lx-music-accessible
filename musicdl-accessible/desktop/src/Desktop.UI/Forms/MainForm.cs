using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using Desktop.ApiClient;
using Desktop.Models;
using Desktop.UI.Presentation;
using Desktop.UI.Settings;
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
        private readonly ListView _searchResults;
        private readonly Button _add;
        private readonly ListView _queue;
        private readonly Button _cancel;
        private readonly Button _retry;
        private readonly Button _refresh;
        private readonly Label _status;
        private readonly Timer _queueTimer;
        private readonly MainMenu _mainMenu;
        private readonly MenuItem _searchViewMenu;
        private readonly MenuItem _queueViewMenu;

        private MainPresenter _presenter;
        private AppSettings _settings;
        private IReadOnlyList<string> _initialSourceIds = new List<string>();
        private IReadOnlyList<string> _selectedSongIds = new List<string>();
        private readonly List<SourceInfo> _sourceItems = new List<SourceInfo>();
        private Control _focusedBeforeBusy;
        private bool _isBusy;
        private int _pollSequence;
        private int _activePollSequence;
        private int _statusNotificationAttempts;
        private int _pollStatusNotificationAttempts;
        private string _lastAnnouncedStatus;

        public event EventHandler SearchRequested;
        public event EventHandler AddSelectedRequested;
        public event EventHandler RefreshQueueRequested;
        public event EventHandler CancelRequested;
        public event EventHandler RetryRequested;

        public MainForm()
            : this(new EngineClient("http://127.0.0.1:8765", string.Empty), new AppSettings(), new AppSettingsStore())
        {
        }

        public MainForm(IEngineClient engineClient, AppSettings settings, AppSettingsStore settingsStore)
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
            _initialSourceIds = new List<string>(settings.SelectedSourceIds ?? new List<string>());

            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "MusicDLAccessible";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(880, 600);
            Size = new Size(settings.WindowWidth, settings.WindowHeight);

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
            _searchResults = CreateListView("SearchResults", "搜索结果", 6, SearchColumns());
            _searchResults.ItemSelectionChanged += (sender, arguments) => UpdateSelectedSongIds();
            _add = CreateButton("Add", "添加到下载队列", 7, AddClicked);
            _queue = CreateListView("Queue", "下载队列", 8, QueueColumns());
            _cancel = CreateButton("Cancel", "取消任务", 9, CancelClicked);
            _retry = CreateButton("Retry", "重试任务", 10, RetryClicked);
            _refresh = CreateButton("Refresh", "刷新队列", 11, RefreshClicked);
            _status = CreateStatus();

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
            AddRow(_layout, _search, 9, 3);
            AddRow(_layout, _searchResults, 10, 3, 220);
            AddRow(_layout, _add, 11, 3);
            AddRow(_layout, _queue, 12, 3, 220);
            _layout.Controls.Add(_cancel, 0, 13);
            _layout.Controls.Add(_retry, 1, 13);
            _layout.Controls.Add(_refresh, 2, 13);
            AddRow(_layout, _status, 14, 3);

            _mainMenu = CreateMenu(out _searchViewMenu, out _queueViewMenu);
            Menu = _mainMenu;
            ShowSearchView();

            _queueTimer = new Timer
            {
                Interval = 1000,
                Enabled = false
            };
            _queueTimer.Tick += QueueTimerTick;

            _presenter = new MainPresenter(engineClient, this);
            SearchRequested += PresenterSearch;
            AddSelectedRequested += PresenterAdd;
            RefreshQueueRequested += PresenterRefresh;
            CancelRequested += PresenterCancel;
            RetryRequested += PresenterRetry;
            Load += async (sender, arguments) =>
            {
                ApplySettings(_settings);
                await RunPresenterOperation(() => _presenter.InitializeAsync()).ConfigureAwait(true);
                if (!IsDisposed
                    && !Disposing
                    && string.IsNullOrEmpty(ErrorTextValue)
                    && _status.Text == "Connected")
                {
                    _queueTimer.Start();
                }
            };
        }

        internal MainMenu MainMenuForTests
        {
            get { return _mainMenu; }
        }

        internal Timer QueueTimerForTests
        {
            get { return _queueTimer; }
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
                        item.SubItems.Add(task.ErrorMessage ?? task.ErrorCode ?? string.Empty);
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
            base.OnFormClosing(arguments);
        }

        protected override void OnFormClosed(FormClosedEventArgs arguments)
        {
            _queueTimer.Dispose();
            SearchRequested -= PresenterSearch;
            AddSelectedRequested -= PresenterAdd;
            RefreshQueueRequested -= PresenterRefresh;
            CancelRequested -= PresenterCancel;
            RetryRequested -= PresenterRetry;
            base.OnFormClosed(arguments);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.D) && !_queue.Visible)
            {
                AddSelectedRequested?.Invoke(this, EventArgs.Empty);
                return true;
            }

            return base.ProcessCmdKey(ref message, keyData);
        }

        private static TableLayoutPanel CreateLayout()
        {
            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 3;
            layout.RowCount = 15;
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
                    ? new RowStyle(SizeType.Absolute, index == 8 ? 150F : 230F)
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

        private static string[] SearchColumns()
        {
            return new[] { "标题", "歌手", "专辑", "音源", "音质", "时长" };
        }

        private static string[] QueueColumns()
        {
            return new[] { "标题", "音源", "状态", "进度", "已下载", "失败原因" };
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

        private MainMenu CreateMenu(out MenuItem searchView, out MenuItem queueView)
        {
            MainMenu menu = new MainMenu();
            menu.Name = "主菜单";

            MenuItem fileMenu = new MenuItem("文件");
            MenuItem exitMenu = new MenuItem("退出", (sender, arguments) => Close());
            fileMenu.MenuItems.Add(exitMenu);

            MenuItem viewMenu = new MenuItem("视图");
            searchView = new MenuItem("搜索", (sender, arguments) => ShowSearchView());
            queueView = new MenuItem("下载队列", (sender, arguments) => ShowQueueView());
            searchView.Checked = true;
            viewMenu.MenuItems.Add(searchView);
            viewMenu.MenuItems.Add(queueView);

            MenuItem helpMenu = new MenuItem("帮助");
            MenuItem keyboardMenu = new MenuItem(
                "键盘说明",
                (sender, arguments) => StatusText = "Tab 切换，Enter 执行，空格勾选音源，Ctrl+D 添加选中歌曲，视图菜单切换结果和队列。");
            helpMenu.MenuItems.Add(keyboardMenu);

            menu.MenuItems.Add(fileMenu);
            menu.MenuItems.Add(viewMenu);
            menu.MenuItems.Add(helpMenu);
            return menu;
        }

        private void ShowSearchView()
        {
            _baseUrl.Visible = true;
            _token.Visible = true;
            _connect.Visible = true;
            _keyword.Visible = true;
            _sources.Visible = true;
            _search.Visible = true;
            _searchResults.Visible = true;
            _queue.Visible = false;
            _add.Visible = true;
            _cancel.Visible = false;
            _retry.Visible = false;
            _refresh.Visible = false;
            _searchViewMenu.Checked = true;
            _queueViewMenu.Checked = false;
        }

        private void ShowQueueView()
        {
            _baseUrl.Visible = false;
            _token.Visible = false;
            _connect.Visible = false;
            _keyword.Visible = false;
            _sources.Visible = false;
            _search.Visible = false;
            _searchResults.Visible = false;
            _queue.Visible = true;
            _add.Visible = false;
            _cancel.Visible = true;
            _retry.Visible = true;
            _refresh.Visible = true;
            _searchViewMenu.Checked = false;
            _queueViewMenu.Checked = true;
        }

        private void SearchClicked(object sender, EventArgs arguments)
        {
            SearchRequested?.Invoke(sender, arguments);
        }

        private async void PresenterSearch(object sender, EventArgs arguments)
        {
            await RunPresenterOperation(() => _presenter.SearchAsync()).ConfigureAwait(true);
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

        private void RetryClicked(object sender, EventArgs arguments)
        {
            RetryRequested?.Invoke(sender, arguments);
        }

        private async void PresenterRetry(object sender, EventArgs arguments)
        {
            await RunPresenterOperation(() => _presenter.RetrySelectedAsync()).ConfigureAwait(true);
        }

        private async Task TestConnectionAsync()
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
                candidate = new MainPresenter(new EngineClient(baseUrl, token), this);
                await candidate.InitializeAsync().ConfigureAwait(true);
                if (string.IsNullOrEmpty(ErrorTextValue) && _status.Text == "Connected")
                {
                    _presenter = candidate;
                    _settings = ReadCurrentSettings();
                    _settingsStore.Save(_settings);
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

        private AppSettings ReadCurrentSettings()
        {
            return new AppSettings
            {
                BaseUrl = _baseUrl.Text.Trim(),
                Token = _token.Text,
                SelectedSourceIds = new List<string>(GetSelectedSourceIds()),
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

        private void SetStatus(string text, Color color)
        {
            string message = text ?? string.Empty;
            _status.Text = message;
            _status.ForeColor = color;
            bool isPollStatusUpdate = _activePollSequence != 0;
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
            if (isBusy)
            {
                _focusedBeforeBusy = ActiveControl;
                _connect.Enabled = false;
                _search.Enabled = false;
                _add.Enabled = false;
                _cancel.Enabled = false;
                _retry.Enabled = false;
                _refresh.Enabled = false;
                return;
            }

            _connect.Enabled = true;
            _search.Enabled = true;
            _add.Enabled = true;
            _cancel.Enabled = true;
            _retry.Enabled = true;
            _refresh.Enabled = true;
            Control focused = _focusedBeforeBusy;
            _focusedBeforeBusy = null;
            if (focused != null && focused.Visible && focused.Enabled && focused.CanFocus)
            {
                focused.Focus();
            }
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
