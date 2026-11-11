using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Desktop.ApiClient;
using Desktop.Models;
using TaskStatus = Desktop.Models.TaskStatus;
using Desktop.UI.Forms;
using Desktop.UI.Security;
using Desktop.UI.Settings;
using Desktop.UI.Presentation;
using Xunit;

namespace Desktop.Presentation.Tests
{
    public sealed class MainFormTests
    {
        [Fact]
        public void Main_form_uses_accessible_control_contract()
        {
            MainForm form = CreateForm();
            try
            {
                Assert.Equal(System.Drawing.SystemFonts.MessageBoxFont, form.Font);
                Assert.Equal(AutoScaleMode.Dpi, form.AutoScaleMode);

                TextBox baseUrl = Find<TextBox>(form, "BaseUrl");
                TextBox token = Find<TextBox>(form, "Token");
                Button connect = Find<Button>(form, "Connect");

                TextBox keyword = Find<TextBox>(form, "Keyword");
                CheckedListBox sources = Find<CheckedListBox>(form, "Sources");
                Button search = Find<Button>(form, "Search");
                Button cancelSearch = Find<Button>(form, "CancelSearch");
                ListView sourceProgress = Find<ListView>(form, "SourceProgress");
                ListView results = Find<ListView>(form, "SearchResults");
                Button add = Find<Button>(form, "Add");
                ListView queue = Find<ListView>(form, "Queue");
                Button cancel = Find<Button>(form, "Cancel");
                Button retry = Find<Button>(form, "Retry");
                Button refresh = Find<Button>(form, "Refresh");
                Button openFolder = Find<Button>(form, "OpenFolder");
                Label status = Find<Label>(form, "Status");

                Assert.Equal("引擎地址", baseUrl.AccessibleName);
                Assert.Equal("访问令牌", token.AccessibleName);
                Assert.Equal("连接测试", connect.AccessibleName);
                Assert.Equal("关键词", keyword.AccessibleName);
                Assert.Equal("音源", sources.AccessibleName);
                Assert.Equal("搜索", search.AccessibleName);
                Assert.Equal("取消搜索", cancelSearch.AccessibleName);
                Assert.Equal("音源进度", sourceProgress.AccessibleName);
                Assert.Equal("搜索结果", results.AccessibleName);
                Assert.Equal("添加到下载队列", add.AccessibleName);
                Assert.Equal("下载队列", queue.AccessibleName);
                Assert.Equal("取消任务", cancel.AccessibleName);
                Assert.Equal("重试任务", retry.AccessibleName);
                Assert.Equal("刷新队列", refresh.AccessibleName);
                Assert.Equal("打开所在文件夹", openFolder.AccessibleName);
                Assert.Equal("状态", status.AccessibleName);

                Assert.Equal(0, baseUrl.TabIndex);
                Assert.Equal(1, token.TabIndex);
                Assert.Equal(2, connect.TabIndex);
                Assert.Equal(3, keyword.TabIndex);
                Assert.Equal(4, sources.TabIndex);
                Assert.Equal(5, search.TabIndex);
                Assert.Equal(6, cancelSearch.TabIndex);
                Assert.Equal(7, sourceProgress.TabIndex);
                Assert.Equal(8, results.TabIndex);
                Assert.Equal(9, add.TabIndex);
                Assert.Equal(10, queue.TabIndex);
                Assert.Equal(11, cancel.TabIndex);
                Assert.Equal(12, retry.TabIndex);
                Assert.Equal(13, refresh.TabIndex);
                Assert.Equal(14, openFolder.TabIndex);
                Assert.Equal(15, status.TabIndex);

                Assert.True(token.TabStop);
                Assert.True(token.UseSystemPasswordChar);
                Assert.Equal("用于引擎身份验证，不会完整显示", token.AccessibleDescription);
                Assert.True(sourceProgress.TabStop);
                Assert.True(results.TabStop);
                Assert.True(queue.TabStop);
                Assert.False(status.TabStop);

                Assert.Equal(
                    new[] { "音源", "状态", "结果数", "说明" },
                    ColumnNames(sourceProgress));
                Assert.Equal(
                    new[] { "标题", "歌手", "专辑", "音源", "音质", "时长" },
                    ColumnNames(results));
                Assert.Equal(
                    new[] { "标题", "音源", "状态", "进度", "已下载", "保存路径", "失败原因" },
                    ColumnNames(queue));
                Assert.Equal(View.Details, sourceProgress.View);
                Assert.True(sourceProgress.FullRowSelect);
                Assert.True(sourceProgress.MultiSelect);
                Assert.False(sourceProgress.HideSelection);
                Assert.Equal(View.Details, results.View);
                Assert.True(results.FullRowSelect);
                Assert.True(results.MultiSelect);
                Assert.False(results.HideSelection);
                Assert.Equal(View.Details, queue.View);
                Assert.True(queue.FullRowSelect);
                Assert.True(queue.MultiSelect);
                Assert.False(queue.HideSelection);

                MenuStrip menu = form.MainMenuForTests;
                Assert.Equal("主菜单", menu.Name);
                Assert.Equal(
                    new[] { "文件(&F)", "操作(&O)", "视图(&V)", "工具(&T)", "帮助(&H)" },
                    menu.Items.OfType<ToolStripMenuItem>().Select(item => item.Text).ToArray());
                ToolStripMenuItem toolsMenu = menu.Items.OfType<ToolStripMenuItem>()
                    .First(item => item.Text == "工具(&T)");
                ToolStripMenuItem[] toolsItems = toolsMenu.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
                Assert.Equal(
                    new[] { "CheckUpstream", "SourceCookies", "ProxySettings", "Diagnostics" },
                    toolsItems.Select(item => item.Name).ToArray());
                Assert.Equal(
                    new[] { "检查上游更新", "Cookie 设置", "代理设置", "引擎诊断" },
                    toolsItems.Select(item => item.Text).ToArray());
                Assert.Equal(
                    toolsItems.Select(item => item.Text).ToArray(),
                    toolsItems.Select(item => item.AccessibleName).ToArray());
                Assert.All(toolsItems, item => Assert.Equal(Keys.None, item.ShortcutKeys));
                Assert.All(toolsItems, item => Assert.True(item.Enabled));
                Assert.Equal(
                    new[] { "搜索", "下载队列" },
                    menu.Items.OfType<ToolStripMenuItem>().First(item => item.Text.StartsWith("视图"))
                        .DropDownItems.OfType<ToolStripMenuItem>().Select(item => item.Text).ToArray());
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Main_form_renders_data_and_selection_does_not_call_engine()
        {
            var client = new FakeEngineClient();
            MainForm form = CreateForm(client);
            try
            {
                form.SetSources(new[]
                {
                    new SourceInfo { Id = "netease", DisplayName = "网易云音乐", Enabled = true },
                    new SourceInfo { Id = "qq", DisplayName = "QQ 音乐", Enabled = true }
                });
                Find<CheckedListBox>(form, "Sources").SetItemChecked(1, true);
                Assert.Equal(new[] { "qq" }, form.GetSelectedSourceIds().ToArray());

                var song = new Song
                {
                    SongId = "song-1",
                    Title = "测试歌曲",
                    Artists = new[] { "歌手" },
                    Album = "专辑",
                    Source = "qq",
                    Ext = "mp3",
                    DurationSeconds = 185
                };
                form.SetSearchResults(new[] { song });
                ListView results = Find<ListView>(form, "SearchResults");
                IntPtr _ = results.Handle;
                results.SelectedIndices.Add(0);
                form.SyncSearchSelectionForTests();
                Assert.Equal("song-1", ((Song)results.Items[0].Tag).SongId);
                Assert.Equal(new[] { "song-1" }, form.GetSelectedSongIds().ToArray());

                var task = new DownloadTask
                {
                    TaskId = "task-1",
                    Title = "测试歌曲",
                    Source = "qq",
                    Status = TaskStatus.Downloading
                };
                form.SetTasks(new[] { task });
                ListView queue = Find<ListView>(form, "Queue");
                Assert.Equal("task-1", queue.Items[0].Name);
                Assert.Same(task, queue.Items[0].Tag);

                Assert.Equal(0, client.HealthCalls);
                Assert.Equal(0, client.SourcesCalls);
                Assert.Empty(client.SearchRequests);
                Assert.Equal(0, client.ListTasksCalls);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async Task Queue_rendering_maps_known_failure_codes_and_hides_raw_engine_error_text()
        {
            var client = new FakeEngineClient
            {
                TasksResult = new[]
                {
                    new DownloadTask
                    {
                        TaskId = "task-unavailable",
                        Title = "缺失文件",
                        Status = TaskStatus.Failed,
                        ErrorCode = "file_not_available",
                        ErrorMessage = "Download reported success but file is unavailable."
                    },
                    new DownloadTask
                    {
                        TaskId = "task-poll",
                        Title = "轮询失败",
                        Status = TaskStatus.Failed,
                        ErrorCode = "unknown",
                        ErrorMessage = "RuntimeError: poll failed token=audit-token-secret Cookie: audit-cookie-secret"
                    }
                }
            };
            using (MainForm form = CreateForm(client))
            {
                form.Show();
                SwitchToQueueView(form);

                await GetPresenter(form).PollTickAsync();

                ListView queue = Find<ListView>(form, "Queue");
                string unavailableText = queue.Items[0].SubItems[6].Text;
                string pollText = queue.Items[1].SubItems[6].Text;
                string renderedText = unavailableText + pollText;

                Assert.Equal("下载文件不存在或不可访问。请重试下载；如果持续失败，请检查下载目录。", unavailableText);
                Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", pollText);
                Assert.DoesNotContain("Download reported success but file is unavailable.", renderedText);
                Assert.DoesNotContain("RuntimeError", renderedText);
                Assert.DoesNotContain("audit-token-secret", renderedText);
                Assert.DoesNotContain("audit-cookie-secret", renderedText);
            }
        }

        [Fact]
        public void Main_form_shows_add_button_in_search_view()
        {
            MainForm form = CreateForm();
            form.Show();
            try
            {
                Button add = Find<Button>(form, "Add");

                Assert.True(add.Visible);
                Assert.True(add.TabStop);
                Assert.Equal(9, add.TabIndex);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Main_form_preserves_search_and_queue_selection_across_set_tasks()
        {
            MainForm form = CreateForm();
            try
            {
                var songs = new[]
                {
                    new Song { SongId = "song-1", Title = "歌曲一" },
                    new Song { SongId = "song-2", Title = "歌曲二" }
                };
                form.SetSearchResults(songs);
                ListView results = Find<ListView>(form, "SearchResults");
                IntPtr _ = results.Handle;
                results.SelectedIndices.Add(0);
                results.SelectedIndices.Add(1);
                form.SyncSearchSelectionForTests();

                var originalTasks = new[]
                {
                    new DownloadTask { TaskId = "task-1", Title = "任务一" },
                    new DownloadTask { TaskId = "task-2", Title = "任务二" },
                    new DownloadTask { TaskId = "task-3", Title = "任务三" }
                };
                form.SetTasks(originalTasks);
                ListView queue = Find<ListView>(form, "Queue");
                IntPtr __ = queue.Handle;
                queue.SelectedIndices.Add(0);
                queue.SelectedIndices.Add(2);

                var refreshedTasks = new[]
                {
                    new DownloadTask { TaskId = "task-2", Title = "任务二" },
                    new DownloadTask { TaskId = "task-3", Title = "任务三" },
                    new DownloadTask { TaskId = "task-4", Title = "任务四" }
                };
                form.SetTasks(refreshedTasks);

                Assert.Equal(new[] { "song-1", "song-2" }, form.GetSelectedSongIds().ToArray());
                Assert.Equal(new[] { 0, 1 }, results.SelectedIndices.Cast<int>().ToArray());
                Assert.Equal("task-3", form.GetSelectedTaskId());
                Assert.Equal(new[] { 1 }, queue.SelectedIndices.Cast<int>().ToArray());
            }
            finally
            {
                form.Dispose();
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Main_form_ctrl_d_adds_only_in_search_view(bool queueView)
        {
            MainForm form = CreateForm();
            form.Show();
            try
            {
                int addCalls = 0;
                form.AddSelectedRequested += (sender, arguments) => addCalls++;
                if (queueView)
                {
                    SwitchToQueueView(form);
                }
                else
                {
                    SwitchToQueueView(form);
                    SwitchToSearchView(form);
                }

                ClickMenuItem(form, "Add");

                Assert.Equal(queueView ? 0 : 1, addCalls);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Queue_timer_starts_once_after_successful_initial_source_load()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();

                Assert.Equal(1, client.HealthCalls);
                Assert.Equal(1, client.SourcesCalls);
                Assert.True(form.QueueTimerForTests.Enabled);
                Assert.Equal(1000, form.QueueTimerForTests.Interval);
                Assert.False(form.SearchTimerForTests.Enabled);
                Assert.Equal(1000, form.SearchTimerForTests.Interval);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Startup_transfers_persisted_source_cookies_without_plaintext_surfaces()
        {
            string cookie = "SYNTHETIC-COOKIE-7306";
            string settingsPath = CreateCookieSettingsPath();
            try
            {
                var protection = new ProtectedSettings();
                var client = new FakeEngineClient
                {
                    HealthResult = new EngineInfo { EngineVersion = "1.0" },
                    SourcesResult = new[] { new SourceInfo { Id = "QQMusicClient", Enabled = true } }
                };
                var settings = new AppSettings
                {
                    EncryptedSourceCookies = protection.Protect(
                        new Dictionary<string, string> { ["QQMusicClient"] = cookie })
                };
                using (MainForm form = new MainForm(client, settings, new AppSettingsStore(settingsPath)))
                {
                    form.Show();
                    PumpUntil(() => client.UpdateSourceCookieCalls == 1 && form.QueueTimerForTests.Enabled);

                    var request = Assert.Single(client.SourceCookieRequests);
                    Assert.Equal(cookie, Assert.Single(request).Value);
                    Assert.DoesNotContain(cookie, form.StatusTextForTests, StringComparison.Ordinal);
                    Assert.True(form.QueueTimerForTests.Enabled);
                }
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        [Fact]
        public void Startup_transfers_persisted_proxy_without_announcing_configuration()
        {
            string settingsPath = CreateCookieSettingsPath();
            try
            {
                var protection = new ProtectedSettings();
                var client = new FakeEngineClient
                {
                    HealthResult = new EngineInfo { EngineVersion = "1.0" },
                    SourcesResult = new[] { new SourceInfo { Id = "MiguMusicClient", Enabled = true } }
                };
                var settings = new AppSettings
                {
                    EncryptedProxyConfiguration = protection.ProtectProxyConfiguration(
                        new ProxyConfiguration
                        {
                            Mode = "socks5",
                            Host = "proxy.example.invalid",
                            Port = 1080,
                            Username = "SYNTHETIC-PROXY-USER-7315",
                            Password = "SYNTHETIC-PROXY-PASSWORD-7316"
                        })
                };
                using (MainForm form = new MainForm(client, settings, new AppSettingsStore(settingsPath)))
                {
                    form.Show();
                    PumpUntil(() => client.UpdateProxyCalls == 1 && form.QueueTimerForTests.Enabled);

                    ProxyConfiguration request = Assert.Single(client.ProxyRequests);
                    Assert.Equal("socks5", request.Mode);
                    Assert.Equal("proxy.example.invalid", request.Host);
                    Assert.Equal(1080, request.Port);
                    Assert.Equal("SYNTHETIC-PROXY-USER-7315", request.Username);
                    Assert.Equal("SYNTHETIC-PROXY-PASSWORD-7316", request.Password);
                    Assert.DoesNotContain("proxy.example.invalid", form.StatusTextForTests, StringComparison.Ordinal);
                    Assert.DoesNotContain("SYNTHETIC-PROXY-USER-7315", form.StatusTextForTests, StringComparison.Ordinal);
                    Assert.DoesNotContain("SYNTHETIC-PROXY-PASSWORD-7316", form.StatusTextForTests, StringComparison.Ordinal);
                }
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        [Fact]
        public async Task Proxy_settings_menu_tracks_busy_state_and_restores_predictable_focus()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "MiguMusicClient", Enabled = true } }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                PumpUntil(() => form.QueueTimerForTests.Enabled);
                ToolStripMenuItem proxyMenu = form.MainMenuForTests.Items
                    .OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "工具(&T)")
                    .DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Name == "ProxySettings");
                ToolStripMenuItem cookieMenu = form.MainMenuForTests.Items
                    .OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "工具(&T)")
                    .DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Name == "SourceCookies");
                Find<TextBox>(form, "Token").Text = "engine-token";
                TextBox keyword = Find<TextBox>(form, "Keyword");
                Assert.True(keyword.Focus());
                Assert.Same(keyword, form.ActiveControl);

                form.EngineClientFactoryForTests = (baseUrl, token) => client;
                client.HealthGate = new TaskCompletionSource<EngineInfo>();
                Task operation = form.ConnectionTestForTestsAsync();
                PumpUntil(() => !cookieMenu.Enabled);

                Assert.False(proxyMenu.Enabled);
                Assert.Same(keyword, form.ActiveControl);

                client.HealthGate.SetResult(client.HealthResult);
                PumpUntil(() => proxyMenu.Enabled && cookieMenu.Enabled);
                await operation;

                Assert.True(proxyMenu.Enabled);
                Assert.True(cookieMenu.Enabled);
                Assert.Same(keyword, form.ActiveControl);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async Task Reconnect_preserves_and_transfers_encrypted_proxy()
        {
            string settingsPath = CreateCookieSettingsPath();
            try
            {
                var protection = new ProtectedSettings();
                var settings = new AppSettings
                {
                    EncryptedProxyConfiguration = protection.ProtectProxyConfiguration(
                        new ProxyConfiguration { Mode = "http", Host = "proxy.example.invalid", Port = 8080 })
                };
                var candidate = new FakeEngineClient
                {
                    HealthResult = new EngineInfo { EngineVersion = "1.0" },
                    SourcesResult = new[] { new SourceInfo { Id = "MiguMusicClient", Enabled = true } }
                };
                using (MainForm form = new MainForm(
                    new FakeEngineClient(),
                    settings,
                    new AppSettingsStore(settingsPath)))
                {
                    form.EngineClientFactoryForTests = (baseUrl, token) => candidate;
                    Find<TextBox>(form, "BaseUrl").Text = "http://127.0.0.1:9999/";
                    Find<TextBox>(form, "Token").Text = "engine-token";

                    await form.ConnectionTestForTestsAsync();

                    ProxyConfiguration request = Assert.Single(candidate.ProxyRequests);
                    Assert.Equal("http", request.Mode);
                    Assert.True(File.Exists(settingsPath));
                    string persisted = File.ReadAllText(settingsPath);
                    Assert.Contains("EncryptedProxyConfiguration", persisted, StringComparison.Ordinal);
                    Assert.DoesNotContain("proxy.example.invalid", persisted, StringComparison.Ordinal);
                    Assert.DoesNotContain("proxy.example.invalid", form.StatusTextForTests, StringComparison.Ordinal);
                }
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        [Fact]
        public async Task Reconnect_preserves_and_transfers_encrypted_source_cookies()
        {
            string cookie = "SYNTHETIC-COOKIE-7307";
            string settingsPath = CreateCookieSettingsPath();
            try
            {
                var protection = new ProtectedSettings();
                var settings = new AppSettings
                {
                    EncryptedSourceCookies = protection.Protect(
                        new Dictionary<string, string> { ["QQMusicClient"] = cookie })
                };
                var candidate = new FakeEngineClient
                {
                    HealthResult = new EngineInfo { EngineVersion = "1.0" },
                    SourcesResult = new[] { new SourceInfo { Id = "QQMusicClient", Enabled = true } }
                };
                using (MainForm form = new MainForm(
                    new FakeEngineClient(),
                    settings,
                    new AppSettingsStore(settingsPath)))
                {
                    form.EngineClientFactoryForTests = (baseUrl, token) => candidate;
                    Find<TextBox>(form, "BaseUrl").Text = "http://127.0.0.1:9999/";
                    Find<TextBox>(form, "Token").Text = "engine-token";

                    await form.ConnectionTestForTestsAsync();

                    var request = Assert.Single(candidate.SourceCookieRequests);
                    Assert.Equal(cookie, Assert.Single(request).Value);
                    Assert.True(File.Exists(settingsPath));
                    string persisted = File.ReadAllText(settingsPath);
                    Assert.Contains("EncryptedSourceCookies", persisted, StringComparison.Ordinal);
                    Assert.DoesNotContain(cookie, persisted, StringComparison.Ordinal);
                    Assert.DoesNotContain(cookie, form.StatusTextForTests, StringComparison.Ordinal);
                }
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        [Fact]
        public void Queue_timer_does_not_start_after_initial_source_load_failure()
        {
            var client = new FakeEngineClient
            {
                HealthException = new EngineApiException("denied", "unauthorized", 401)
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();

                Assert.False(form.QueueTimerForTests.Enabled);
                Assert.Equal(0, client.SourcesCalls);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Queue_timer_stops_during_form_close()
        {
            MainForm form = CreateForm();
            form.Show();
            try
            {
                Assert.True(form.QueueTimerForTests.Enabled);
                bool timerEnabledDuringClosing = true;
                form.FormClosing += (sender, arguments) =>
                    timerEnabledDuringClosing = form.QueueTimerForTests.Enabled;
                form.Close();

                Assert.False(timerEnabledDuringClosing);
                Assert.False(form.QueueTimerForTests.Enabled);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Search_timer_starts_after_search_requested_accepts_job()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                form.Keyword = "song";

                TriggerSearchRequested(form);

                Assert.Single(client.StartSearchJobRequests);
                Assert.True(form.SearchTimerForTests.Enabled);
                Assert.Equal(1000, form.SearchTimerForTests.Interval);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Search_timer_does_not_start_when_search_job_is_rejected()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();

                TriggerSearchRequested(form);

                Assert.Equal(0, client.StartSearchJobCalls);
                Assert.False(form.SearchTimerForTests.Enabled);
                Assert.Equal("请输入关键词", form.StatusTextForTests);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async Task Search_timer_polls_incrementally_and_stops_after_completion()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
                SearchJobStatus = new SearchJobStatus
                {
                    SearchJobId = "job-1",
                    State = "running",
                    TotalSourceCount = 1,
                    CompletedSourceCount = 0,
                    ResultCount = 1,
                    Results = new Dictionary<string, Song[]>
                    {
                        ["qq"] = new[] { new Song { SongId = "first" } }
                    }
                },
                GetSearchJobGate = new TaskCompletionSource<SearchJobStatus>()
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                form.Keyword = "song";
                TriggerSearchRequested(form);
                Assert.True(form.SearchTimerForTests.Enabled);

                Task blockedPoll = form.PollSearchTimerForTestsAsync();
                await form.PollSearchTimerForTestsAsync();
                Assert.Equal(1, client.GetSearchJobCalls);


                client.GetSearchJobGate.SetResult(client.SearchJobStatus);
                await blockedPoll;
                ListView results = Find<ListView>(form, "SearchResults");
                Assert.Single(results.Items);
                Assert.True(form.SearchTimerForTests.Enabled);

                client.GetSearchJobGate = null;
                client.SearchJobStatus = new SearchJobStatus
                {
                    SearchJobId = "job-1",
                    State = "completed",
                    TotalSourceCount = 1,
                    CompletedSourceCount = 1,
                    ResultCount = 2,
                    Results = new Dictionary<string, Song[]>
                    {
                        ["qq"] = new[]
                        {
                            new Song { SongId = "first" },
                            new Song { SongId = "second" }
                        }
                    }
                };
                await form.PollSearchTimerForTestsAsync();

                Assert.Equal(2, client.GetSearchJobCalls);
                Assert.Equal(2, results.Items.Count);
                Assert.False(form.SearchTimerForTests.Enabled);
                Assert.Contains("找到 2 条结果", form.StatusTextForTests);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async Task Identical_search_progress_polls_are_announced_once()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                form.QueueTimerForTests.Stop();
                form.Keyword = "song";
                MainPresenter presenter = GetPresenter(form);
                Assert.True(await presenter.StartSearchAsync());
                client.SearchJobStatus = new SearchJobStatus
                {
                    SearchJobId = "job-1",
                    State = "running",
                    TotalSourceCount = 1,
                    CompletedSourceCount = 0,
                    ResultCount = 1,
                    Results = new Dictionary<string, Song[]>
                    {
                        ["qq"] = new[] { new Song { SongId = "first" } }
                    }
                };
                int announcementsBefore = form.StatusNotificationAttemptsForTests;
                int pollAnnouncementsBefore = form.PollStatusNotificationAttemptsForTests;

                await form.PollSearchTimerForTestsAsync();
                await form.PollSearchTimerForTestsAsync();
                await form.PollSearchTimerForTestsAsync();

                Assert.Equal(3, client.GetSearchJobCalls);
                Assert.Equal(announcementsBefore + 1, form.StatusNotificationAttemptsForTests);
                Assert.Equal(pollAnnouncementsBefore + 1, form.PollStatusNotificationAttemptsForTests);
                Assert.Equal("正在搜索：0/1 个音源完成，已找到 1 条结果。", form.StatusTextForTests);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async Task Changed_search_progress_poll_is_announced_again()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                form.QueueTimerForTests.Stop();
                form.Keyword = "song";
                MainPresenter presenter = GetPresenter(form);
                Assert.True(await presenter.StartSearchAsync());
                client.SearchJobStatus = new SearchJobStatus
                {
                    SearchJobId = "job-1",
                    State = "running",
                    TotalSourceCount = 1,
                    CompletedSourceCount = 0,
                    ResultCount = 1,
                    Results = new Dictionary<string, Song[]>
                    {
                        ["qq"] = new[] { new Song { SongId = "first" } }
                    }
                };
                int announcementsBefore = form.StatusNotificationAttemptsForTests;

                await form.PollSearchTimerForTestsAsync();
                await form.PollSearchTimerForTestsAsync();
                Assert.Equal(announcementsBefore + 1, form.StatusNotificationAttemptsForTests);

                client.SearchJobStatus.ResultCount = 2;
                client.SearchJobStatus.Results = new Dictionary<string, Song[]>
                {
                    ["qq"] = new[]
                    {
                        new Song { SongId = "first" },
                        new Song { SongId = "second" }
                    }
                };
                await form.PollSearchTimerForTestsAsync();

                Assert.Equal(announcementsBefore + 2, form.StatusNotificationAttemptsForTests);
                Assert.Equal("正在搜索：0/1 个音源完成，已找到 2 条结果。", form.StatusTextForTests);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Search_timer_stops_during_form_close()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
            };
            MainForm form = CreateForm(client);
            form.Show();
            try
            {
                form.Keyword = "song";
                TriggerSearchRequested(form);
                Assert.True(form.SearchTimerForTests.Enabled);

                bool timerEnabledDuringClosing = true;
                form.FormClosing += (sender, arguments) =>
                    timerEnabledDuringClosing = form.SearchTimerForTests.Enabled;
                form.Close();

                Assert.False(timerEnabledDuringClosing);
                Assert.False(form.SearchTimerForTests.Enabled);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async Task Completed_search_polling_keeps_focus_moved_after_search_startup()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
                SearchJobStatus = new SearchJobStatus
                {
                    SearchJobId = "job-1",
                    State = "completed",
                    TotalSourceCount = 1,
                    CompletedSourceCount = 1,
                    ResultCount = 1,
                    Results = new Dictionary<string, Song[]>
                    {
                        ["qq"] = new[] { new Song { SongId = "first" } }
                    }
                }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                form.Keyword = "song";
                TextBox baseUrl = Find<TextBox>(form, "BaseUrl");
                Assert.Same(baseUrl, form.ActiveControl);
                TriggerSearchRequested(form);
                Assert.True(form.SearchTimerForTests.Enabled);

                TextBox token = Find<TextBox>(form, "Token");
                IntPtr _ = token.Handle;
                token.Focus();
                Assert.Same(token, form.ActiveControl);

                await form.PollSearchTimerForTestsAsync();

                Assert.False(form.SearchTimerForTests.Enabled);
                Assert.Same(token, form.ActiveControl);
                Assert.NotSame(Find<TextBox>(form, "BaseUrl"), form.ActiveControl);
                Assert.Contains("找到 1 条结果", form.StatusTextForTests);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void AppendSearchResults_adds_unique_songs_and_preserves_focus_selection_and_count()
        {
            MainForm form = CreateForm();
            form.Show();
            try
            {
                ListView results = Find<ListView>(form, "SearchResults");
                IntPtr _ = results.Handle;
                results.Focus();
                var selected = new Song { SongId = "selected", Title = "Selected" };
                form.AppendSearchResults(new[] { selected });
                results.Items[0].Selected = true;
                form.SyncSearchSelectionForTests();

                form.AppendSearchResults(new[]
                {
                    new Song { SongId = "selected", Title = "Duplicate" },
                    new Song { SongId = "added", Title = "Added" },
                    null,
                    new Song { SongId = "", Title = "No id" }
                });

                Assert.Equal(2, results.Items.Count);
                Assert.Equal(new[] { "selected" }, form.GetSelectedSongIds());
                Assert.Equal("Selected", results.SelectedItems[0].Text);
                Assert.Same(results, form.ActiveControl);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Queue_renders_progress_text_and_unknown_progress()
        {
            MainForm form = CreateForm();
            try
            {
                var downloading = new DownloadTask
                {
                    TaskId = "downloading",
                    Progress = 45,
                    DownloadedBytes = 12897485,
                    TotalBytes = 28416205,
                    SpeedBytesPerSecond = 2202010
                };
                var unknown = new DownloadTask { TaskId = "unknown" };
                form.SetTasks(new[] { downloading, unknown });
                ListView queue = Find<ListView>(form, "Queue");

                Assert.Equal(
                    "45% | 12.3 MB / 27.1 MB | 2.1 MB/s",
                    queue.Items[0].SubItems[3].Text);
                Assert.Equal("进度未知", queue.Items[1].SubItems[3].Text);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Queue_refresh_does_not_move_keyboard_focus()
        {
            MainForm form = CreateForm();
            form.Show();
            try
            {
                SwitchToQueueView(form);
                ListView queue = Find<ListView>(form, "Queue");
                IntPtr _ = queue.Handle;
                queue.Focus();

                form.SetTasks(new[] { new DownloadTask { TaskId = "task1" } });

                Assert.Same(queue, form.ActiveControl);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async Task Repeated_identical_poll_failures_are_announced_once()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                TasksResult = new[] { new DownloadTask { TaskId = "task1" } }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                SwitchToQueueView(form);
                await form.PollQueueForTestsAsync();

                client.TasksResult = null;
                client.ListTasksException = new EngineApiException("stopped", "engine_unavailable", 503);
                int announcementsBefore = form.StatusNotificationAttemptsForTests;

                await form.PollQueueForTestsAsync();
                await form.PollQueueForTestsAsync();
                await form.PollQueueForTestsAsync();

                Assert.Equal(announcementsBefore + 1, form.StatusNotificationAttemptsForTests);
                Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", form.StatusTextForTests);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async Task Changed_poll_failure_message_is_announced_again()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                TasksResult = new[] { new DownloadTask { TaskId = "task1" } }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                SwitchToQueueView(form);
                await form.PollQueueForTestsAsync();

                client.TasksResult = null;
                client.ListTasksException = new EngineApiException("stopped", "engine_unavailable", 503);
                int announcementsBefore = form.StatusNotificationAttemptsForTests;

                await form.PollQueueForTestsAsync();
                await form.PollQueueForTestsAsync();
                Assert.Equal(announcementsBefore + 1, form.StatusNotificationAttemptsForTests);

                client.ListTasksException = new EngineApiException("timed out", "network_unavailable", 504);
                await form.PollQueueForTestsAsync();

                Assert.Equal(announcementsBefore + 2, form.StatusNotificationAttemptsForTests);
                Assert.Equal("网络连接不可用。请检查网络或代理设置后重试。", form.StatusTextForTests);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async Task Overlapping_poll_preserves_owner_failure_classification_and_deduplication()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                TasksResult = new[] { new DownloadTask { TaskId = "task1" } }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                SwitchToQueueView(form);
                await form.PollQueueForTestsAsync();
                form.QueueTimerForTests.Stop();

                client.TasksResult = null;
                var failure = new EngineApiException("stopped", "engine_unavailable", 503);
                client.ListTasksException = failure;
                client.ListTasksGate = new TaskCompletionSource<IReadOnlyList<DownloadTask>>();

                Task blockedPoll = form.PollQueueForTestsAsync();
                int notificationsBefore = form.StatusNotificationAttemptsForTests;
                int pollNotificationsBefore = form.PollStatusNotificationAttemptsForTests;

                await form.PollQueueForTestsAsync();

                Assert.Equal(2, client.ListTasksCalls);
                Assert.Equal(notificationsBefore, form.StatusNotificationAttemptsForTests);
                Assert.Equal(pollNotificationsBefore, form.PollStatusNotificationAttemptsForTests);

                client.ListTasksGate.SetException(failure);
                client.ListTasksGate = null;
                await blockedPoll;

                Assert.Equal(2, client.ListTasksCalls);
                Assert.Equal(notificationsBefore + 1, form.StatusNotificationAttemptsForTests);
                Assert.Equal(pollNotificationsBefore + 1, form.PollStatusNotificationAttemptsForTests);
                Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", form.StatusTextForTests);

                await form.PollQueueForTestsAsync();
                Assert.Equal(3, client.ListTasksCalls);
                Assert.Equal(notificationsBefore + 1, form.StatusNotificationAttemptsForTests);
                Assert.Equal(pollNotificationsBefore + 1, form.PollStatusNotificationAttemptsForTests);

                client.ListTasksException = new EngineApiException("timed out", "network_unavailable", 504);
                await form.PollQueueForTestsAsync();
                Assert.Equal(4, client.ListTasksCalls);
                Assert.Equal(notificationsBefore + 2, form.StatusNotificationAttemptsForTests);
                Assert.Equal(pollNotificationsBefore + 2, form.PollStatusNotificationAttemptsForTests);
                Assert.Equal("网络连接不可用。请检查网络或代理设置后重试。", form.StatusTextForTests);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Settings_store_round_trips_without_null_properties()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "MusicDLAccessibleTests",
                Guid.NewGuid().ToString("N"),
                "settings.json");
            try
            {
                var store = new AppSettingsStore(path);
                var settings = new AppSettings
                {
                    BaseUrl = "http://127.0.0.1:8765",
                    Token = "local-token",
                    SelectedSourceIds = new List<string> { "qq" },
                    WindowWidth = 1150,
                    WindowHeight = 760
                };

                store.Save(settings);
                AppSettings loaded = store.Load();

                Assert.Equal(settings.BaseUrl, loaded.BaseUrl);
                Assert.Equal(settings.Token, loaded.Token);
                Assert.Equal(settings.SelectedSourceIds, loaded.SelectedSourceIds);
                Assert.Equal(settings.WindowWidth, loaded.WindowWidth);
                Assert.Equal(settings.WindowHeight, loaded.WindowHeight);
                Assert.True(File.ReadAllText(path).IndexOf("\"Token\": null", StringComparison.Ordinal) < 0);
            }
            finally
            {
                string root = Path.GetDirectoryName(path);
                if (root != null && Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        [Fact]
        public void SourceProgress_updates_do_not_steal_focus_or_clear_unrelated_selection()
        {
            MainForm form = CreateForm();
            form.Show();
            try
            {
                ListView sourceProgress = Find<ListView>(form, "SourceProgress");
                ListView results = Find<ListView>(form, "SearchResults");
                ListView queue = Find<ListView>(form, "Queue");
                IntPtr _ = sourceProgress.Handle;
                IntPtr __ = results.Handle;
                IntPtr ___ = queue.Handle;

                form.SetSearchResults(new[]
                {
                    new Song { SongId = "song-1", Title = "Selected" },
                    new Song { SongId = "song-2", Title = "Other" }
                });
                form.SetTasks(new[]
                {
                    new DownloadTask { TaskId = "task-1" },
                    new DownloadTask { TaskId = "task-2" }
                });
                results.Items[0].Selected = true;
                form.SyncSearchSelectionForTests();
                queue.Items[1].Selected = true;

                int focusEvents = 0;
                sourceProgress.Enter += (sender, arguments) => focusEvents++;
                sourceProgress.GotFocus += (sender, arguments) => focusEvents++;
                sourceProgress.LostFocus += (sender, arguments) => focusEvents++;
                results.GotFocus += (sender, arguments) => focusEvents++;
                results.LostFocus += (sender, arguments) => focusEvents++;
                queue.GotFocus += (sender, arguments) => focusEvents++;
                queue.LostFocus += (sender, arguments) => focusEvents++;

                form.SetSourceProgress(new[]
                {
                    new SourceProgressItem
                    {
                        SourceId = "source",
                        DisplayName = "咪咕音乐",
                        Status = "搜索中",
                        ResultCount = 2,
                        Description = string.Empty
                    }
                });
                sourceProgress.Focus();
                sourceProgress.Items[0].Selected = true;
                focusEvents = 0;

                form.SetSourceProgress(new[]
                {
                    new SourceProgressItem
                    {
                        SourceId = "source",
                        DisplayName = "咪咕音乐",
                        Status = "取消中",
                        ResultCount = 3,
                        Description = "等待当前音源搜索请求结束。"
                    }
                });

                Assert.Equal(0, focusEvents);
                Assert.Same(sourceProgress, form.ActiveControl);
                Assert.Equal(new[] { 0 }, sourceProgress.SelectedIndices.Cast<int>().ToArray());
                Assert.Equal(new[] { 0 }, results.SelectedIndices.Cast<int>().ToArray());
                Assert.Equal(new[] { "song-1" }, form.GetSelectedSongIds().ToArray());
                Assert.Equal(new[] { 1 }, queue.SelectedIndices.Cast<int>().ToArray());
                Assert.Equal("咪咕音乐", sourceProgress.Items[0].Text);
                Assert.Equal("取消中", sourceProgress.Items[0].SubItems[1].Text);
                Assert.Equal("3", sourceProgress.Items[0].SubItems[2].Text);
                Assert.Equal("等待当前音源搜索请求结束。", sourceProgress.Items[0].SubItems[3].Text);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void CancelSearch_controls_have_shortcut_enabled_state_and_explicit_request()
        {
            var client = new FakeEngineClient
            {
                HealthResult = new EngineInfo { EngineVersion = "1.0" },
                SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } },
                SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
                CancelSearchJobResult = new SearchJobStatus
                {
                    State = "cancelled",
                    CancelRequested = true,
                    CompletedSourceCount = 0,
                    TotalSourceCount = 1,
                    ResultCount = 0,
                    Sources = new[]
                    {
                        new SearchJobSourceStatus
                        {
                            Source = "qq",
                            Status = "cancelled",
                            CancelRequested = true,
                            DisplayName = "QQ音乐"
                        }
                    }
                },
                SearchJobStatus = new SearchJobStatus
                {
                    State = "cancelled",
                    CancelRequested = true,
                    CompletedSourceCount = 0,
                    TotalSourceCount = 1,
                    ResultCount = 0,
                    Sources = new[]
                    {
                        new SearchJobSourceStatus { Source = "qq", Status = "cancelled", CancelRequested = true }
                    }
                }
            };
            MainForm form = CreateForm(client);
            try
            {
                form.Show();
                Button cancelSearch = Find<Button>(form, "CancelSearch");
                ToolStripMenuItem cancelSearchMenu = form.MainMenuForTests.Items
                    .OfType<ToolStripMenuItem>()
                    .SelectMany(item => item.DropDownItems.OfType<ToolStripMenuItem>())
                    .Single(item => item.Name == "CancelSearch");

                Assert.False(cancelSearch.Enabled);
                Assert.True(cancelSearch.Visible);
                Assert.Equal("取消搜索", cancelSearch.Text);
                Assert.Equal("取消搜索", cancelSearch.AccessibleName);
                Assert.False(cancelSearchMenu.Enabled);
                Assert.Equal("取消搜索", cancelSearchMenu.Text);
                Assert.Equal(Keys.Control | Keys.Shift | Keys.C, cancelSearchMenu.ShortcutKeys);

                form.Keyword = "song";
                TriggerSearchRequested(form);
                Assert.True(cancelSearch.Enabled);
                Assert.True(cancelSearchMenu.Enabled);

                cancelSearch.PerformClick();

                Assert.Single(client.CancelledSearchJobIds, "job-1");
                Assert.False(cancelSearch.Enabled);
                Assert.False(cancelSearchMenu.Enabled);
                Assert.Equal("取消搜索", cancelSearch.Text);
                Assert.Equal("取消搜索", cancelSearch.AccessibleName);

                Assert.False(form.SearchTimerForTests.Enabled);
                Assert.False(cancelSearch.Enabled);
                Assert.False(cancelSearchMenu.Enabled);
                Assert.Equal("搜索已取消：0/1 个音源完成，已找到 0 条结果。", form.StatusTextForTests);
            }
            finally
            {
                form.Dispose();
            }
        }


        [Fact]
        public void Tools_menu_opens_diagnostics_explicitly_without_shortcut_or_search_cancellation()
        {
            FakeEngineClient client = new FakeEngineClient
            {
                DiagnosticsResult = DiagnosticsFormTests.CreateDiagnostics()
            };
            using (MainForm form = CreateForm(client))
            {
                DiagnosticsInfo shown = null;
                form.ShowDiagnosticsDialogForTests = diagnostics =>
                {
                    shown = diagnostics;
                    return DialogResult.OK;
                };
                ToolStripMenuItem diagnosticsMenu = form.MainMenuForTests
                    .Items
                    .OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "工具(&T)")
                    .DropDownItems
                    .OfType<ToolStripMenuItem>()
                    .Single(item => item.Name == "Diagnostics");

                Assert.Equal("引擎诊断", diagnosticsMenu.Text);
                Assert.Equal("引擎诊断", diagnosticsMenu.AccessibleName);
                Assert.Equal(Keys.None, diagnosticsMenu.ShortcutKeys);
                Assert.True(diagnosticsMenu.Enabled);

                diagnosticsMenu.PerformClick();

                Assert.Equal(1, client.DiagnosticsCalls);
                Assert.Same(client.DiagnosticsResult, shown);
                Assert.Equal(0, client.CancelSearchJobCalls);
            }
        }

        [Fact]
        public void Queue_shows_safe_completed_path_and_open_folder_action_requires_explicit_activation()
        {
            string root = Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string safePath = Path.Combine(root, "task-1.mp3");
            File.WriteAllText(safePath, "audio");
            var launcherPaths = new List<string>();
            var settings = new AppSettings { DownloadDirectory = root };
            using (MainForm form = CreateForm(new FakeEngineClient(), settings, launcherPaths.Add))
            {
                form.Show();
                SwitchToQueueView(form);
                ListView queue = Find<ListView>(form, "Queue");
                Button openFolder = Find<Button>(form, "OpenFolder");
                IntPtr queueHandle = queue.Handle;

                Assert.Equal("打开所在文件夹", openFolder.Text);
                Assert.Equal("打开所在文件夹", openFolder.AccessibleName);
                Assert.Equal(14, openFolder.TabIndex);
                Assert.Contains("保存路径", ColumnNames(queue));
                Assert.False(openFolder.Enabled);

                form.SetTasks(new[]
                {
                    new DownloadTask
                    {
                        TaskId = "task-1",
                        Status = TaskStatus.Completed,
                        FilePath = safePath,
                        FileAvailable = true
                    },
                    new DownloadTask { TaskId = "task-2", Status = TaskStatus.Downloading }
                });

                Assert.Equal(safePath, queue.Items[0].SubItems[5].Text);
                Assert.Equal("—", queue.Items[1].SubItems[5].Text);
                Assert.False(openFolder.Enabled);
                Assert.Empty(launcherPaths);

                queue.Items[0].Selected = true;
                Assert.True(openFolder.Enabled);
                Assert.Empty(launcherPaths);
                Assert.Same(queue, form.ActiveControl);

                openFolder.PerformClick();
                Assert.Equal(new[] { safePath }, launcherPaths);

                queue.Items[1].Selected = true;
                queue.Items[0].Selected = false;
                Assert.False(openFolder.Enabled);
                int launchCount = launcherPaths.Count;
                openFolder.PerformClick();
                Assert.Equal(launchCount, launcherPaths.Count);
            }
        }
        private static MainPresenter GetPresenter(MainForm form)
        {
            FieldInfo field = typeof(MainForm).GetField(
                "_presenter",
                BindingFlags.Instance | BindingFlags.NonPublic);
            return (MainPresenter)field.GetValue(form);
        }

        private static void SwitchToQueueView(MainForm form)
        {
            ClickMenuItem(form, "QueueView");
        }

        private static void SwitchToSearchView(MainForm form)
        {
            ClickMenuItem(form, "SearchView");
        }

        private static void ClickMenuItem(MainForm form, string name)
        {
            form.MainMenuForTests.Items.OfType<ToolStripMenuItem>()
                .SelectMany(item => item.DropDownItems.OfType<ToolStripMenuItem>())
                .Single(item => item.Name == name)
                .PerformClick();
        }

        private static void TriggerSearchRequested(MainForm form)
        {
            FieldInfo field = typeof(MainForm).GetField(
                "SearchRequested",
                BindingFlags.Instance | BindingFlags.NonPublic);
            EventHandler handler = (EventHandler)field.GetValue(form);
            if (handler != null)
            {
                handler(form, EventArgs.Empty);
            }
        }

        private static MainForm CreateForm(FakeEngineClient client = null)
        {
            return new MainForm(
                client ?? new FakeEngineClient(),
                new AppSettings(),
                new AppSettingsStore(Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", "unused-settings.json")));
        }

        private static MainForm CreateForm(
            FakeEngineClient client,
            AppSettings settings,
            Action<string> launchFolder)
        {
            return new MainForm(
                client,
                settings,
                new AppSettingsStore(Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", "unused-settings.json")),
                launchFolder);
        }
        private static void PumpUntil(Func<bool> done)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(2);
            while (!done() && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }

            Assert.True(done());
        }

        private static string CreateCookieSettingsPath()
        {
            return Path.Combine(
                Path.GetTempPath(),
                "MusicDLAccessibleTests",
                Guid.NewGuid().ToString("N"),
                "settings.json");
        }

        private static void DeleteSettingsRoot(string path)
        {
            string root = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }

        private static T Find<T>(Control owner, string name) where T : Control
        {
            return owner.Controls.Find(name, true).OfType<T>().Single();
        }

        private static string[] ColumnNames(ListView listView)
        {
            return listView.Columns.Cast<ColumnHeader>().Select(column => column.Text).ToArray();
        }
    }
}
