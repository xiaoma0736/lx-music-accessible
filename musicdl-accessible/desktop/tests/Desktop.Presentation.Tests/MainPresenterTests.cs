using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Linq;
using System.Threading.Tasks;
using Desktop.ApiClient;
using Desktop.UI.Presentation;
using Desktop.Models;
using TaskStatus = Desktop.Models.TaskStatus;
using Xunit;

public sealed class MainPresenterTests
{
    [Fact]
    public async Task Initialize_loads_health_and_enabled_sources()
    {
        var client = new FakeEngineClient
        {
            SourcesResult = new[]
            {
                new SourceInfo { Id = "enabled1", Enabled = true },
                new SourceInfo { Id = "disabled", Enabled = false },
                new SourceInfo { Id = "enabled2", Enabled = true }
            }
        };
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        await presenter.InitializeAsync();

        Assert.Equal(1, client.HealthCalls);
        Assert.Equal(1, client.SourcesCalls);
        Assert.Equal(
            new[] { "enabled1", "enabled2" },
            view.Sources.Select(source => source.Id).ToArray());
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Search_uses_default_limit_when_not_configured()
    {
        FakeEngineClient client = new FakeEngineClient();
        FakeMainView view = new FakeMainView { Keyword = "hello" };
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.SearchAsync();

        Assert.Single(client.SearchRequests);
        Assert.Equal(5, client.SearchRequests[0].LimitPerSource);
    }

    [Fact]
    public async Task Search_uses_configured_non_default_limit()
    {
        FakeEngineClient client = new FakeEngineClient();
        FakeMainView view = new FakeMainView { Keyword = "hello" };
        MainPresenter presenter = new MainPresenter(client, view);
        presenter.SearchLimitPerSource = 13;

        await presenter.SearchAsync();

        Assert.Single(client.SearchRequests);
        Assert.Equal(13, client.SearchRequests[0].LimitPerSource);
    }

    [Fact]
    public async Task Search_uses_results_from_selected_sources_only()
    {
        var client = CreateSearchClient(new Dictionary<string, Song[]>
        {
            ["selected"] = new[] { new Song { SongId = "selected-song" } },
            ["not-selected"] = new[] { new Song { SongId = "other-song" } }
        });
        var view = new FakeMainView { Keyword = "hello", SelectedSourceIds = new List<string> { "selected" } };
        var presenter = new MainPresenter(client, view);

        await presenter.SearchAsync();

        Assert.Single(client.SearchRequests);
        Assert.Equal("hello", client.SearchRequests[0].Keyword);
        Assert.Equal(new[] { "selected" }, client.SearchRequests[0].Sources);
        Assert.Equal(
            new[] { "selected-song" },
            view.SearchResults.Select(song => song.SongId).ToArray());
        Assert.Equal("搜索完成，找到 1 个结果。", view.StatusText);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Search_without_selection_uses_enabled_sources()
    {
        var client = new FakeEngineClient
        {
            SearchResponse = new SearchResponse
            {
                Results = new Dictionary<string, Song[]>
                {
                    ["enabled"] = new[] { new Song { SongId = "enabled-song" } },
                    ["disabled"] = new[] { new Song { SongId = "disabled-song" } }
                }
            }
        };
        var view = new FakeMainView { Keyword = "hello" };
        var presenter = new MainPresenter(client, view);
        client.SourcesResult = new[] { new SourceInfo { Id = "enabled", Enabled = true } };
        await presenter.InitializeAsync();
        await presenter.InitializeAsync();
        client.SearchRequests.Clear();

        await presenter.SearchAsync();

        Assert.Single(client.SearchRequests);
        Assert.Equal(new[] { "enabled" }, client.SearchRequests[0].Sources);
        Assert.Equal(
            new[] { "enabled-song" },
            view.SearchResults.Select(song => song.SongId).ToArray());
    }

    [Fact]
    public async Task Failed_search_keeps_previous_results_and_sets_error()
    {
        var client = CreateSearchClient(new Dictionary<string, Song[]>
        {
            ["enabled"] = new[] { new Song { SongId = "old-song" } }
        });
        var view = new FakeMainView { Keyword = "hello" };
        var presenter = new MainPresenter(client, view);
        client.SourcesResult = new[] { new SourceInfo { Id = "enabled", Enabled = true } };
        await presenter.InitializeAsync();
        await presenter.SearchAsync();
        client.SearchException = new EngineApiException("engine rejected search", "search_failed", 502);

        await presenter.SearchAsync();

        Assert.Equal(2, client.SearchRequests.Count);
        Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", view.ErrorText);
        Assert.Equal(
            new[] { "old-song" },
            view.SearchResults.Select(song => song.SongId).ToArray());
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Partial_source_failure_still_shows_successful_results()
    {
        var client = new FakeEngineClient
        {
            SearchResponse = new SearchResponse
            {
                Results = new Dictionary<string, Song[]>
                {
                    ["good-source"] = new[] { new Song { SongId = "good-song" } }
                },
                Failures = new[]
                {
                    new SourceFailure { Source = "bad-source", Code = "source_failed" }
                }
            }
        };
        var view = new FakeMainView { Keyword = "hello" };
        var presenter = new MainPresenter(client, view);
        client.SourcesResult = new[] { new SourceInfo { Id = "good-source", Enabled = true } };
        await presenter.InitializeAsync();

        await presenter.SearchAsync();

        Assert.Equal(
            new[] { "good-song" },
            view.SearchResults.Select(song => song.SongId).ToArray());
        Assert.Equal("搜索完成，找到 1 个结果；1 个音源失败：bad-source。", view.StatusText);
    }

    [Fact]
    public async Task Add_selected_creates_task_for_each_song_and_refreshes_queue()
    {
        var client = new FakeEngineClient { TasksResult = new[] { new DownloadTask { TaskId = "task1" } } };
        var view = new FakeMainView { SelectedSongIds = new List<string> { "song1", "song2" } };
        var presenter = new MainPresenter(client, view);

        await presenter.AddSelectedAsync();

        Assert.Equal(new[] { "song1", "song2" }, client.CreatedSongIds.ToArray());
        Assert.Equal(1, client.ListTasksCalls);
        Assert.Equal(new[] { "task1" }, view.Tasks.Select(task => task.TaskId).ToArray());
        Assert.Equal(new[] { "song1", "song2" }, view.SelectedSongIds.ToArray());
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Cancel_selected_calls_cancel_and_refreshes_queue()
    {
        var client = new FakeEngineClient { TasksResult = new[] { new DownloadTask { TaskId = "task1" } } };
        var view = new FakeMainView { SelectedTaskId = "task1" };
        var presenter = new MainPresenter(client, view);

        await presenter.CancelSelectedAsync();

        Assert.Equal(new[] { "task1" }, client.CancelledTaskIds.ToArray());
        Assert.Equal(1, client.ListTasksCalls);
        Assert.Equal(new[] { "task1" }, view.Tasks.Select(task => task.TaskId).ToArray());
    }

    [Fact]
    public async Task Retry_selected_calls_retry_and_refreshes_queue()
    {
        var client = new FakeEngineClient { TasksResult = new[] { new DownloadTask { TaskId = "task1" } } };
        var view = new FakeMainView { SelectedTaskId = "task1" };
        var presenter = new MainPresenter(client, view);

        await presenter.RetrySelectedAsync();

        Assert.Equal(new[] { "task1" }, client.RetriedTaskIds.ToArray());
        Assert.Equal(1, client.ListTasksCalls);
        Assert.Equal(new[] { "task1" }, view.Tasks.Select(task => task.TaskId).ToArray());
    }

    [Fact]
    public async Task Add_without_selected_song_validates_without_http()
    {
        var client = new FakeEngineClient();
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        await presenter.AddSelectedAsync();

        Assert.Empty(client.CreatedSongIds);
        Assert.Equal(0, client.ListTasksCalls);
        Assert.NotEmpty(view.ErrorText);
    }

    [Fact]
    public async Task Cancel_without_selected_task_validates_without_http()
    {
        var client = new FakeEngineClient();
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        await presenter.CancelSelectedAsync();

        Assert.Empty(client.CancelledTaskIds);
        Assert.Equal(0, client.ListTasksCalls);
        Assert.NotEmpty(view.ErrorText);
    }

    [Fact]
    public async Task Retry_without_selected_task_validates_without_http()
    {
        var client = new FakeEngineClient();
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        await presenter.RetrySelectedAsync();

        Assert.Empty(client.RetriedTaskIds);
        Assert.Equal(0, client.ListTasksCalls);
        Assert.NotEmpty(view.ErrorText);
    }

    [Fact]
    public async Task Busy_state_prevents_concurrent_search()
    {
        var client = new FakeEngineClient
        {
            SearchGate = new TaskCompletionSource<SearchResponse>()
        };
        var view = new FakeMainView { Keyword = "hello" };
        var presenter = new MainPresenter(client, view);

        Task first = presenter.SearchAsync();
        await presenter.SearchAsync();
        client.SearchGate.SetResult(new SearchResponse());
        await first;

        Assert.Single(client.SearchRequests);
    }

    [Fact]
    public async Task Busy_state_prevents_concurrent_add()
    {
        var client = new FakeEngineClient();
        var view = new FakeMainView { SelectedSongIds = new List<string> { "song1", "song2" } };
        var firstCreateSource = new TaskCompletionSource<DownloadTask>();
        client.CreateDownloadGate = firstCreateSource;
        var presenter = new MainPresenter(client, view);

        Task first = presenter.AddSelectedAsync();
        await presenter.AddSelectedAsync();
        Assert.Equal(new[] { "song1" }, client.CreatedSongIds.ToArray());
        firstCreateSource.SetResult(new DownloadTask());
        await first;

        Assert.Equal(1, client.ListTasksCalls);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Engine_error_is_displayed_with_code_and_unexpected_error_is_stable()
    {
        var client = new FakeEngineClient
        {
            HealthException = new EngineApiException("denied", "unauthorized", 401)
        };
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);
        await presenter.InitializeAsync();
        Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", view.ErrorText);

        client.HealthException = new EngineApiException(
            "RuntimeError: password=secret",
            "source_unavailable",
            503);
        await presenter.InitializeAsync();
        Assert.Equal("音源暂时不可用。可以稍后重试或选择其他音源。", view.ErrorText);
        Assert.DoesNotContain("secret", view.ErrorText);

        client.HealthException = new InvalidOperationException("secret-token-value");
        await presenter.InitializeAsync();
        Assert.Equal(
            "发生未分类错误（InvalidOperationException）。请重试；如果持续失败，请查看诊断信息。",
            view.ErrorText);
        Assert.DoesNotContain("secret-token-value", view.ErrorText);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Cataloged_source_failure_is_accessible_and_private()
    {
        var client = new FakeEngineClient
        {
            SearchException = new EngineApiException(
                "HTTPError: 403 Cookie session=secret",
                "source_requires_cookie",
                403)
        };
        var view = new FakeMainView { Keyword = "hello" };
        var presenter = new MainPresenter(client, view);

        await presenter.SearchAsync();

        Assert.Equal("该音源需要 Cookie。请打开 Cookie 设置并填写有效 Cookie。", view.ErrorText);
        Assert.DoesNotContain("secret", view.ErrorText);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Non_catalog_api_failure_never_exposes_raw_body_or_credentials()
    {
        var client = new FakeEngineClient
        {
            HealthException = new EngineApiException(
                "<html>engine body password=secret-password</html>",
                "search_failed",
                502)
        };
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        await presenter.InitializeAsync();

        Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", view.ErrorText);
        Assert.DoesNotContain("<html>", view.ErrorText);
        Assert.DoesNotContain("secret-password", view.ErrorText);
        Assert.DoesNotContain("password=", view.ErrorText);
    }

    [Fact]
    public async Task Source_progress_displays_catalog_message_for_failed_source()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
            SearchJobStatus = new SearchJobStatus
            {
                State = "completed",
                Sources = new[]
                {
                    new SearchJobSourceStatus
                    {
                        Source = "source",
                        Status = "failed",
                        ErrorMessage = "网络连接不可用。请检查网络或代理设置后重试。"
                    }
                }
            }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();

        await presenter.PollSearchAsync();

        AssertProgress(
            view.SourceProgress[0],
            "source",
            "source",
            "失败",
            0,
            "网络连接不可用。请检查网络或代理设置后重试。");
    }

    [Fact]
    public async Task Unknown_upstream_exception_is_type_only()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            UpstreamCheckException = new InvalidOperationException("password=secret")
        };
        FakeMainView view = new FakeMainView();
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.CheckUpstreamAsync();

        Assert.Equal(
            "检查上游版本失败：发生未分类错误（InvalidOperationException）。请重试；如果持续失败，请查看诊断信息。",
            view.StatusText);
        Assert.DoesNotContain("secret", view.StatusText);
    }

    [Fact]
    public async Task LoadDiagnostics_fetches_safe_payload_and_shows_it()
    {
        DiagnosticsInfo diagnostics = new DiagnosticsInfo
            {
                EngineVersion = "0.1.0",
                ApiVersion = "v1",
                MusicdlVersion = "2.14.0",
                PythonVersion = "3.13.12",
                PythonExecutable = "C:/Python/python.exe",
                Platform = "Windows",
                EnginePid = 1234,
                EngineUptimeSeconds = 61,
                EngineRoot = "D:/engine",
                DownloadDirectory = "D:/Music",
                DownloadDirectoryWritable = true,
                SearchWorkDirectory = "D:/Search",
                SearchWorkDirectoryWritable = false,
                UpstreamProject = "CharlesPikachu/musicdl",
                UpstreamLockedVersion = "2.14.0",
                SourceCount = 7,
                CookieSourceCount = 2,
                ProxyConfigured = false,
                LogDirectory = @"D:\Logs",
                LogFilePath = @"D:\Logs\musicdl-accessible.log"
            };
        var client = new FakeEngineClient { DiagnosticsResult = diagnostics };
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        await presenter.LoadDiagnosticsAsync();

        Assert.Equal(1, client.DiagnosticsCalls);
        Assert.Same(diagnostics, view.DiagnosticsShown.Single());
        Assert.Equal(@"D:\Logs\musicdl-accessible.log", view.DiagnosticsShown.Single().LogFilePath);
        Assert.Equal("引擎诊断已打开。", view.StatusText);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Diagnostics_unknown_failure_is_type_only_and_does_not_open_dialog()
    {
        var client = new FakeEngineClient
        {
            DiagnosticsException = new InvalidOperationException("Cookie=session-secret password=secret")
        };
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        await presenter.LoadDiagnosticsAsync();

        Assert.Equal(
            "获取引擎诊断失败：发生未分类错误（InvalidOperationException）。请重试；如果持续失败，请查看诊断信息。",
            view.ErrorText);
        Assert.DoesNotContain("secret", view.ErrorText);
        Assert.Empty(view.DiagnosticsShown);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Poll_updates_visible_queue_tasks()
    {
        var client = new FakeEngineClient
        {
            TasksResult = new[]
            {
                new DownloadTask { TaskId = "task1" },
                new DownloadTask { TaskId = "task2" }
            }
        };
        var view = new FakeMainView { QueueVisible = true };
        var presenter = new MainPresenter(client, view);

        await presenter.PollTickAsync();

        Assert.Equal(1, client.ListTasksCalls);
        Assert.Equal(
            new[] { "task1", "task2" },
            view.Tasks.Select(task => task.TaskId).ToArray());
    }

    [Fact]
    public async Task Poll_does_not_call_engine_when_queue_is_not_visible()
    {
        var client = new FakeEngineClient();
        var view = new FakeMainView { QueueVisible = false };
        var presenter = new MainPresenter(client, view);

        await presenter.PollTickAsync();

        Assert.Equal(0, client.ListTasksCalls);
        Assert.Empty(view.Tasks);
    }

    [Fact]
    public async Task Poll_ignores_tick_while_previous_poll_is_running()
    {
        var tasks = new[] { new DownloadTask { TaskId = "task1" } };
        var client = new FakeEngineClient
        {
            ListTasksGate = new TaskCompletionSource<IReadOnlyList<DownloadTask>>()
        };
        var view = new FakeMainView { QueueVisible = true };
        var presenter = new MainPresenter(client, view);

        Task first = presenter.PollTickAsync();
        await presenter.PollTickAsync();
        client.ListTasksGate.SetResult(tasks);
        await first;

        Assert.Equal(1, client.ListTasksCalls);
        Assert.Equal(new[] { "task1" }, view.Tasks.Select(task => task.TaskId).ToArray());
    }

    [Fact]
    public async Task Poll_failure_shows_error_and_preserves_existing_tasks()
    {
        var client = new FakeEngineClient
        {
            TasksResult = new[] { new DownloadTask { TaskId = "task1" } }
        };
        var view = new FakeMainView { QueueVisible = true };
        var presenter = new MainPresenter(client, view);

        await presenter.PollTickAsync();
        client.TasksResult = null;
        client.ListTasksException = new EngineApiException("stopped", "engine_unavailable", 503);
        await presenter.PollTickAsync();

        Assert.Equal(2, client.ListTasksCalls);
        Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", view.ErrorText);
        Assert.Equal(new[] { "task1" }, view.Tasks.Select(task => task.TaskId).ToArray());
    }

    [Fact]
    public async Task Poll_does_not_change_busy_state()
    {
        var tasks = new[] { new DownloadTask { TaskId = "task1" } };
        var client = new FakeEngineClient
        {
            ListTasksGate = new TaskCompletionSource<IReadOnlyList<DownloadTask>>()
        };
        var view = new FakeMainView { QueueVisible = true };
        var presenter = new MainPresenter(client, view);

        Task poll = presenter.PollTickAsync();
        Assert.False(view.IsBusy);
        client.ListTasksGate.SetResult(tasks);
        await poll;

        Assert.False(view.IsBusy);
        Assert.Equal(0, view.IsBusyChangeCount);
    }

    [Fact]
    public async Task CheckUpstream_ShowsReadableStatusWithoutChangingView()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            UpstreamCheck = new UpstreamCheck
            {
                Project = "CharlesPikachu/musicdl",
                CurrentVersion = "2.14.0",
                LatestVersion = "2.15.0",
                UpdateAvailable = true
            }
        };
        FakeMainView view = new FakeMainView();
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.CheckUpstreamAsync();

        Assert.Equal(1, client.UpstreamCheckCalls);
        Assert.Contains("上游有新版本：2.15.0", view.StatusText);
        Assert.Empty(view.SearchResults);
        Assert.Empty(view.Tasks);
        Assert.Equal(2, view.IsBusyChangeCount);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task CheckUpstream_ShowsEngineErrorAsReadableStatus()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            UpstreamCheck = new UpstreamCheck { Error = "upstream unavailable" }
        };
        FakeMainView view = new FakeMainView();
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.CheckUpstreamAsync();

        Assert.Equal("检查上游版本失败：upstream unavailable", view.StatusText);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task CheckUpstream_ClientFailureShowsReadableStatusAndEndsBusyState()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            UpstreamCheckException = new EngineApiException("engine stopped", "engine_unavailable", 503)
        };
        FakeMainView view = new FakeMainView();
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.CheckUpstreamAsync();

        Assert.Equal("检查上游版本失败：发生未分类错误。请重试；如果持续失败，请查看诊断信息。", view.StatusText);
        Assert.True(view.IsBusyChangeCount > 0);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Upstream_check_does_not_run_while_another_operation_is_busy()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchGate = new TaskCompletionSource<SearchResponse>()
        };
        FakeMainView view = new FakeMainView { Keyword = "hello" };
        MainPresenter presenter = new MainPresenter(client, view);
        Task search = presenter.SearchAsync();

        await presenter.CheckUpstreamAsync();

        Assert.Equal(0, client.UpstreamCheckCalls);
        client.SearchGate.SetResult(new SearchResponse());
        await search;
    }

    [Fact]
    public async Task Search_shows_concise_summary_for_multiple_source_failures()
    {
        Song[] songs = new[]
        {
            new Song { SongId = "one" },
            new Song { SongId = "two" }
        };
        FakeEngineClient client = new FakeEngineClient
        {
            SearchResponse = new SearchResponse
            {
                Results = new Dictionary<string, Song[]> { ["source"] = songs },
                Failures = new[]
                {
                    new SourceFailure { Source = "SourceA" },
                    new SourceFailure { Source = "SourceB" }
                }
            }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.SearchAsync();

        Assert.Equal(2, view.SearchResults.Count);
        Assert.Equal(
            "搜索完成，找到 2 个结果；2 个音源失败：SourceA、SourceB。",
            view.StatusText);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Search_shows_one_source_failure_summary()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchResponse = new SearchResponse
            {
                Results = new Dictionary<string, Song[]>
                {
                    ["source"] = new[] { new Song { SongId = "song" } }
                },
                Failures = new[] { new SourceFailure { Source = "SourceA" } }
            }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.SearchAsync();

        Assert.Single(view.SearchResults);
        Assert.Equal(
            "搜索完成，找到 1 个结果；1 个音源失败：SourceA。",
            view.StatusText);
    }

    [Fact]
    public async Task Health_transport_failure_is_readable()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            HealthException = new HttpRequestException("socket refused"),
            SourcesResult = new SourceInfo[0]
        };
        FakeMainView view = new FakeMainView();
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.InitializeAsync();

        Assert.Equal("网络连接不可用。请检查网络或代理设置后重试。", view.ErrorText);
        Assert.DoesNotContain("socket refused", view.ErrorText);
    }

    [Fact]
    public async Task Search_transport_failure_is_readable()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchException = new HttpRequestException("connection reset")
        };
        FakeMainView view = new FakeMainView { Keyword = "hello" };
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.SearchAsync();

        Assert.Equal("网络连接不可用。请检查网络或代理设置后重试。", view.ErrorText);
        Assert.DoesNotContain("connection reset", view.ErrorText);
    }

    [Fact]
    public async Task Download_transport_failure_is_readable()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            CreateDownloadException = new TaskCanceledException("timeout")
        };
        FakeMainView view = new FakeMainView
        {
            SelectedSongIds = new List<string> { "song" }
        };
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.AddSelectedAsync();

        Assert.Equal("网络连接不可用。请检查网络或代理设置后重试。", view.ErrorText);
        Assert.DoesNotContain("timeout", view.ErrorText);
    }

    [Fact]
    public async Task StartSearch_without_keyword_validates_without_job_request()
    {
        FakeEngineClient client = new FakeEngineClient();
        FakeMainView view = new FakeMainView { Keyword = "   " };
        MainPresenter presenter = new MainPresenter(client, view);

        bool shouldPoll = await presenter.StartSearchAsync();

        Assert.False(shouldPoll);
        Assert.Equal("请输入关键词", view.ErrorText);
        Assert.Equal(0, client.StartSearchJobCalls);
        Assert.False(view.IsBusy);
        Assert.False(presenter.IsSearchRunning);
    }

    [Fact]
    public async Task StartSearch_clears_results_and_starts_job_with_selected_sources()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = " hello ",
            SelectedSourceIds = new List<string> { "source-a", "source-b" }
        };
        view.SetSearchResults(new[] { new Song { SongId = "old" } });
        MainPresenter presenter = new MainPresenter(client, view);

        bool shouldPoll = await presenter.StartSearchAsync();

        Assert.True(shouldPoll);
        Assert.Empty(view.SearchResults);
        Assert.Empty(view.AppendedSongIds);
        Assert.Equal(1, client.StartSearchJobCalls);
        Assert.Equal("hello", client.StartSearchJobRequest.Keyword);
        Assert.Equal(new[] { "source-a", "source-b" }, client.StartSearchJobRequest.Sources);
        Assert.Equal("正在搜索：0/2 个音源完成，已找到 0 条结果。", view.StatusText);
        Assert.True(view.IsBusy);
        Assert.True(presenter.IsSearchRunning);
    }

    [Fact]
    public async Task StartSearch_failure_clears_busy_state_and_does_not_poll()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            StartSearchJobException = new EngineApiException("rejected", "search_failed", 502)
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);

        bool shouldPoll = await presenter.StartSearchAsync();

        Assert.False(shouldPoll);
        Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", view.ErrorText);
        Assert.False(view.IsBusy);
        Assert.False(presenter.IsSearchRunning);
    }

    [Fact]
    public async Task PollSearch_appends_only_unseen_songs_from_grouped_results()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source-a", "source-b" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "running",
            CompletedSourceCount = 1,
            TotalSourceCount = 2,
            ResultCount = 3,
            Results = new Dictionary<string, Song[]>
            {
                ["source-a"] = new[] { new Song { SongId = "a1" }, new Song { SongId = "b1" } },
                ["source-b"] = new[] { new Song { SongId = "a2" } }
            }
        };

        await presenter.PollSearchAsync();

        Assert.Equal(1, client.GetSearchJobCalls);
        Assert.Equal("job-1", client.GetSearchJobId);
        Assert.Equal(new[] { "a1", "b1", "a2" }, view.AppendedSongIds.ToArray());
        Assert.Equal(new[] { "a1", "b1", "a2" }, view.AppendSearchResultsCalls[0].Select(song => song.SongId).ToArray());
        Assert.Equal("正在搜索：1/2 个音源完成，已找到 3 条结果。", view.StatusText);
        Assert.True(view.IsBusy);
        Assert.True(presenter.IsSearchRunning);
    }

    [Fact]
    public async Task Running_poll_with_failed_source_excludes_failure_suffix()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source-a", "source-b" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "running",
            CompletedSourceCount = 1,
            TotalSourceCount = 2,
            ResultCount = 1,
            Failures = new[] { new SourceFailure { Source = "SourceA" } },
            Results = new Dictionary<string, Song[]>
            {
                ["source-a"] = new[] { new Song { SongId = "song1" } }
            }
        };

        await presenter.PollSearchAsync();

        Assert.Equal(
            "正在搜索：1/2 个音源完成，已找到 1 条结果。",
            view.StatusText);
        Assert.DoesNotContain("SourceA", view.StatusText);
        Assert.DoesNotContain("失败", view.StatusText);
        Assert.True(view.IsBusy);
    }

    [Fact]
    public async Task PollSearch_deduplicates_song_ids_globally_and_within_snapshot()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "running",
            CompletedSourceCount = 0,
            TotalSourceCount = 1,
            ResultCount = 1,
            Results = new Dictionary<string, Song[]>
            {
                ["source"] = new[] { new Song { SongId = "same" }, new Song { SongId = "same" } }
            }
        };
        await presenter.PollSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "running",
            CompletedSourceCount = 1,
            TotalSourceCount = 1,
            ResultCount = 2,
            Results = new Dictionary<string, Song[]>
            {
                ["source"] = new[] { new Song { SongId = "same" }, new Song { SongId = "new" } }
            }
        };

        await presenter.PollSearchAsync();

        Assert.Equal(2, client.GetSearchJobCalls);
        Assert.Equal(2, view.AppendSearchResultsCalls.Count);
        Assert.Equal(new[] { "same" }, view.AppendSearchResultsCalls[0].Select(song => song.SongId).ToArray());
        Assert.Equal(new[] { "new" }, view.AppendSearchResultsCalls[1].Select(song => song.SongId).ToArray());
        Assert.Equal(new[] { "same", "new" }, view.AppendedSongIds.ToArray());
    }

    [Fact]
    public async Task Completed_poll_without_failures_clears_busy_state()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "completed",
            CompletedSourceCount = 1,
            TotalSourceCount = 1,
            ResultCount = 2,
            Results = new Dictionary<string, Song[]>
            {
                ["source"] = new[] { new Song { SongId = "song1" }, new Song { SongId = "song2" } }
            }
        };

        await presenter.PollSearchAsync();

        Assert.Equal("搜索完成：1/1 个音源完成，找到 2 条结果。", view.StatusText);
        Assert.False(view.IsBusy);
        Assert.False(presenter.IsSearchRunning);
    }

    [Fact]
    public async Task Completed_poll_with_failures_includes_source_names()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "completed",
            CompletedSourceCount = 1,
            TotalSourceCount = 2,
            ResultCount = 1,
            Failures = new[] { new SourceFailure { Source = "SourceA" }, new SourceFailure { Source = "SourceB" } },
            Results = new Dictionary<string, Song[]>
            {
                ["source"] = new[] { new Song { SongId = "song1" } }
            }
        };

        await presenter.PollSearchAsync();

        Assert.Equal("搜索完成：1/2 个音源完成，找到 1 条结果。；2 个音源失败：SourceA、SourceB。", view.StatusText);
        Assert.False(view.IsBusy);
        Assert.False(presenter.IsSearchRunning);
    }

    [Fact]
    public async Task PollSearch_transport_failure_is_readable_and_clears_busy_state()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.GetSearchJobException = new HttpRequestException("socket reset");

        await presenter.PollSearchAsync();

        Assert.Equal("网络连接不可用。请检查网络或代理设置后重试。", view.ErrorText);
        Assert.DoesNotContain("socket reset", view.ErrorText);
        Assert.False(view.IsBusy);
        Assert.False(presenter.IsSearchRunning);
    }

    [Fact]
    public async Task PollSearch_ignores_reentrant_call_while_previous_poll_is_running()
    {
        TaskCompletionSource<SearchJobStatus> gate = new TaskCompletionSource<SearchJobStatus>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
            GetSearchJobGate = gate
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();

        Task first = presenter.PollSearchAsync();
        await presenter.PollSearchAsync();
        gate.SetResult(new SearchJobStatus
        {
            State = "running",
            TotalSourceCount = 1
        });
        await first;

        Assert.Equal(1, client.GetSearchJobCalls);
        Assert.True(presenter.IsSearchRunning);
        Assert.True(view.IsBusy);
    }

    [Fact]
    public async Task PollSearch_returns_immediately_when_no_job_is_active()
    {
        FakeEngineClient client = new FakeEngineClient();
        FakeMainView view = new FakeMainView();
        MainPresenter presenter = new MainPresenter(client, view);

        await presenter.PollSearchAsync();

        Assert.Equal(0, client.GetSearchJobCalls);
        Assert.False(presenter.IsSearchRunning);
    }

    [Fact]
    public void Append_results_tracking_preserves_previous_append_batches()
    {
        FakeMainView view = new FakeMainView();

        view.AppendSearchResults(new[] { new Song { SongId = "first" } });
        view.AppendSearchResults(new[] { new Song { SongId = "second" } });

        Assert.Equal(2, view.AppendSearchResultsCalls.Count);
        Assert.Equal(new[] { "first" }, view.AppendSearchResultsCalls[0].Select(song => song.SongId).ToArray());
        Assert.Equal(new[] { "second" }, view.AppendSearchResultsCalls[1].Select(song => song.SongId).ToArray());
        Assert.Equal(new[] { "first", "second" }, view.AppendedSongIds.ToArray());
    }

    [Fact]
    public async Task StartSearch_sends_configured_limit_per_source()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view) { SearchLimitPerSource = 13 };

        await presenter.StartSearchAsync();

        Assert.Equal(1, client.StartSearchJobCalls);
        Assert.Equal(13, client.StartSearchJobRequest.LimitPerSource);
    }

    [Fact]
    public async Task StartSearch_without_effective_sources_validates_without_job_request()
    {
        FakeEngineClient client = new FakeEngineClient();
        FakeMainView view = new FakeMainView { Keyword = "hello" };
        MainPresenter presenter = new MainPresenter(client, view);

        bool shouldPoll = await presenter.StartSearchAsync();

        Assert.False(shouldPoll);
        Assert.Equal("请选择音源", view.ErrorText);
        Assert.Equal(0, client.StartSearchJobCalls);
        Assert.False(view.IsBusy);
        Assert.False(presenter.IsSearchRunning);
    }

    [Fact]
    public async Task PollSearch_preserves_selected_song_ids_during_append_calls()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        view.SelectedSongIds = new List<string> { "selected-1", "selected-2" };
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "running",
            CompletedSourceCount = 0,
            TotalSourceCount = 1,
            ResultCount = 1,
            Results = new Dictionary<string, Song[]>
            {
                ["source"] = new[] { new Song { SongId = "new-1" } }
            }
        };

        await presenter.PollSearchAsync();

        client.SearchJobStatus = new SearchJobStatus
        {
            State = "running",
            CompletedSourceCount = 1,
            TotalSourceCount = 1,
            ResultCount = 2,
            Results = new Dictionary<string, Song[]>
            {
                ["source"] = new[] { new Song { SongId = "new-2" } }
            }
        };

        await presenter.PollSearchAsync();

        Assert.Equal(2, view.AppendSearchResultsCalls.Count);
        Assert.Equal(
            new[] { "new-1" },
            view.AppendSearchResultsCalls[0].Select(song => song.SongId).ToArray());
        Assert.Equal(
            new[] { "new-2" },
            view.AppendSearchResultsCalls[1].Select(song => song.SongId).ToArray());
        Assert.Equal(
            new[] { "new-1", "new-2" },
            view.AppendedSongIds.ToArray());
        Assert.Equal(2, view.SelectedSongIdsDuringAppendCalls.Count);
        Assert.Equal(
            new[] { "selected-1", "selected-2" },
            view.SelectedSongIdsDuringAppendCalls[0].ToArray());
        Assert.Equal(
            new[] { "selected-1", "selected-2" },
            view.SelectedSongIdsDuringAppendCalls[1].ToArray());
        Assert.Equal(
            new[] { "selected-1", "selected-2" },
            view.SelectedSongIds.ToArray());
    }

    [Fact]
    public async Task Completed_poll_failure_count_matches_displayed_failure_names()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "completed",
            CompletedSourceCount = 1,
            TotalSourceCount = 2,
            ResultCount = 0,
            Failures = new[]
            {
                new SourceFailure { Source = "SourceA" },
                null,
                new SourceFailure { Source = "   " }
            }
        };

        await presenter.PollSearchAsync();

        Assert.Equal("搜索完成：1/2 个音源完成，找到 0 条结果。；1 个音源失败：SourceA。", view.StatusText);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task Completed_polling_completes_busy_without_restoring_focus()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "completed",
            CompletedSourceCount = 1,
            TotalSourceCount = 1,
            ResultCount = 1,
            Results = new Dictionary<string, Song[]>
            {
                ["source"] = new[] { new Song { SongId = "completed-song" } }
            }
        };

        await presenter.PollSearchAsync();

        Assert.False(view.IsBusy);
        Assert.Equal(1, view.CompleteOperationWithoutFocusCalls);
    }

    [Fact]
    public async Task Failed_polling_completes_busy_without_restoring_focus()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
            SearchJobStatus = new SearchJobStatus { State = "running" },
            GetSearchJobException = new EngineApiException("stopped", "engine_unavailable", 503)
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();

        await presenter.PollSearchAsync();

        Assert.False(view.IsBusy);
        Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", view.ErrorText);
        Assert.Equal(1, view.CompleteOperationWithoutFocusCalls);
    }

    [Fact]
    public async Task StartSearch_displays_queued_source_progress_with_localized_names()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            HealthResult = new EngineInfo { EngineVersion = "1.0" },
            SourcesResult = new[]
            {
                new SourceInfo { Id = "stable", DisplayName = "咪咕音乐", Enabled = true },
                new SourceInfo { Id = "other", DisplayName = "网易云音乐", Enabled = true }
            },
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "stable", "other" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.InitializeAsync();

        await presenter.StartSearchAsync();

        Assert.Equal(2, view.SourceProgress.Count);
        Assert.Equal("stable", view.SourceProgress[0].SourceId);
        Assert.Equal("咪咕音乐", view.SourceProgress[0].DisplayName);
        Assert.Equal("排队中", view.SourceProgress[0].Status);
        Assert.Equal(0, view.SourceProgress[0].ResultCount);
        Assert.Equal(string.Empty, view.SourceProgress[0].Description);
        Assert.Equal("other", view.SourceProgress[1].SourceId);
        Assert.Equal("网易云音乐", view.SourceProgress[1].DisplayName);
        Assert.Equal("排队中", view.SourceProgress[1].Status);
    }

    [Fact]
    public async Task PollSearch_displays_localized_per_source_progress()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "running",
            CancelRequested = true,
            Sources = new[]
            {
                new SearchJobSourceStatus
                {
                    Source = "searching-source",
                    Status = "searching",
                    CancelRequested = true,
                    DisplayName = "咪咕音乐"
                },
                new SearchJobSourceStatus
                {
                    Source = "completed-source",
                    Status = "completed",
                    ResultCount = 2,
                    DisplayName = "网易云音乐"
                },
                new SearchJobSourceStatus
                {
                    Source = "failed-source",
                    Status = "failed",
                    ErrorMessage = "source unavailable"
                },
                new SearchJobSourceStatus { Source = "cancelled-source", Status = "cancelled" },
                new SearchJobSourceStatus { Source = "queued-source", Status = "queued" }
            }
        };

        await presenter.PollSearchAsync();

        Assert.Equal(5, view.SourceProgress.Count);
        AssertProgress(view.SourceProgress[0], "searching-source", "咪咕音乐", "取消中", 0, "等待当前音源搜索请求结束。");
        AssertProgress(view.SourceProgress[1], "completed-source", "网易云音乐", "已完成", 2, string.Empty);
        AssertProgress(view.SourceProgress[2], "failed-source", "failed-source", "失败", 0, "source unavailable");
        AssertProgress(view.SourceProgress[3], "cancelled-source", "cancelled-source", "已取消", 0, string.Empty);
        AssertProgress(view.SourceProgress[4], "queued-source", "queued-source", "排队中", 0, string.Empty);
        Assert.True(presenter.IsSearchRunning);
    }

    [Fact]
    public async Task CancelSearch_requires_explicit_action_and_prevents_duplicate_requests()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
            CancelSearchJobResult = new SearchJobStatus
            {
                State = "running",
                CancelRequested = true,
                Sources = new[]
                {
                    new SearchJobSourceStatus
                    {
                        Source = "source",
                        Status = "searching",
                        CancelRequested = true,
                        DisplayName = "咪咕音乐"
                    }
                }
            }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();

        bool requested = await presenter.CancelSearchAsync();
        await presenter.CancelSearchAsync();

        Assert.True(requested);
        Assert.Equal(1, client.CancelSearchJobCalls);
        Assert.Equal("job-1", client.CancelSearchJobId);
        Assert.Equal(0, client.GetSearchJobCalls);
        Assert.Equal("已请求取消搜索。", view.StatusText);
        Assert.True(presenter.IsSearchRunning);
        Assert.False(presenter.CanCancelSearch);
        AssertProgress(view.SourceProgress[0], "source", "咪咕音乐", "取消中", 0, "等待当前音源搜索请求结束。");
    }

    [Fact]
    public async Task Stale_poll_after_terminal_cancel_cannot_overwrite_final_state()
    {
        var pollGate = new TaskCompletionSource<SearchJobStatus>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
            GetSearchJobGate = pollGate,
            CancelSearchJobResult = new SearchJobStatus
            {
                State = "cancelled",
                CancelRequested = true,
                CompletedSourceCount = 1,
                TotalSourceCount = 2,
                ResultCount = 3,
                Sources = new[]
                {
                    new SearchJobSourceStatus
                    {
                        Source = "source",
                        Status = "cancelled",
                        CancelRequested = true,
                        DisplayName = "咪咕音乐"
                    }
                }
            }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();

        Task stalePoll = presenter.PollSearchAsync();
        bool cancelled = await presenter.CancelSearchAsync();

        pollGate.SetResult(
            new SearchJobStatus
            {
                State = "running",
                CompletedSourceCount = 0,
                TotalSourceCount = 2,
                ResultCount = 1,
                Results = new Dictionary<string, Song[]>
                {
                    ["source"] = new[] { new Song { SongId = "stale-song" } }
                },
                Sources = new[]
                {
                    new SearchJobSourceStatus
                    {
                        Source = "source",
                        Status = "searching",
                        DisplayName = "咪咕音乐"
                    }
                }
            });
        await stalePoll;

        Assert.True(cancelled);
        Assert.False(presenter.IsSearchRunning);
        Assert.Equal("搜索已取消：1/2 个音源完成，已找到 3 条结果。", view.StatusText);
        Assert.Empty(view.AppendedSongIds);
        AssertProgress(view.SourceProgress[0], "source", "咪咕音乐", "已取消", 0, string.Empty);
    }

    [Fact]
    public async Task Late_cancel_failure_after_terminal_cancel_does_not_replace_final_state()
    {
        var pollGate = new TaskCompletionSource<SearchJobStatus>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelGate = new TaskCompletionSource<SearchJobStatus>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
            GetSearchJobGate = pollGate,
            CancelSearchJobGate = cancelGate
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();

        Task terminalPoll = presenter.PollSearchAsync();
        Task<bool> lateCancelRequest = presenter.CancelSearchAsync();

        pollGate.SetResult(
            new SearchJobStatus
            {
                State = "cancelled",
                CancelRequested = true,
                CompletedSourceCount = 1,
                TotalSourceCount = 2,
                ResultCount = 3,
                Sources = new[]
                {
                    new SearchJobSourceStatus
                    {
                        Source = "source",
                        Status = "cancelled",
                        CancelRequested = true,
                        DisplayName = "咪咕音乐"
                    }
                }
            });
        await terminalPoll;

        cancelGate.SetException(new HttpRequestException());
        bool requested = await lateCancelRequest;

        Assert.False(requested);
        Assert.False(presenter.IsSearchRunning);
        Assert.Equal("搜索已取消：1/2 个音源完成，已找到 3 条结果。", view.StatusText);
        Assert.Equal(string.Empty, view.ErrorText);
        Assert.DoesNotContain("连接失败", view.ErrorText);
        Assert.Empty(view.AppendedSongIds);
        AssertProgress(view.SourceProgress[0], "source", "咪咕音乐", "已取消", 0, string.Empty);
    }


    [Fact]
    public async Task CancelSearch_failure_keeps_job_active_for_explicit_retry()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
            CancelSearchJobException = new EngineApiException("cancel rejected", "cancel_failed", 503)
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();

        bool requested = await presenter.CancelSearchAsync();

        Assert.False(requested);
        Assert.True(presenter.IsSearchRunning);
        Assert.True(presenter.CanCancelSearch);
        Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", view.ErrorText);
    }

    [Fact]
    public async Task Cancelled_poll_uses_design_wording_and_stops_search()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();
        client.SearchJobStatus = new SearchJobStatus
        {
            State = "cancelled",
            CancelRequested = true,
            CompletedSourceCount = 1,
            TotalSourceCount = 3,
            ResultCount = 4,
            Sources = new[]
            {
                new SearchJobSourceStatus { Source = "source", Status = "cancelled", CancelRequested = true }
            }
        };

        await presenter.PollSearchAsync();

        Assert.Equal("搜索已取消：1/3 个音源完成，已找到 4 条结果。", view.StatusText);
        Assert.False(presenter.IsSearchRunning);
        Assert.False(view.IsBusy);
        Assert.Equal(1, view.CompleteOperationWithoutFocusCalls);
        AssertProgress(view.SourceProgress[0], "source", "source", "已取消", 0, string.Empty);
    }

    [Fact]
    public async Task Polling_does_not_request_search_cancellation_automatically()
    {
        FakeEngineClient client = new FakeEngineClient
        {
            SearchJobCreated = new SearchJobCreated { SearchJobId = "job-1" },
            SearchJobStatus = new SearchJobStatus { State = "running" }
        };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);
        await presenter.StartSearchAsync();

        await presenter.PollSearchAsync();
        await presenter.PollSearchAsync();

        Assert.Equal(0, client.CancelSearchJobCalls);
        Assert.True(presenter.IsSearchRunning);
        Assert.True(presenter.CanCancelSearch);
    }

    [Fact]
    public void Open_selected_folder_launches_explorer_only_for_selected_verified_completed_task()
    {
        string root = Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string filePath = Path.Combine(root, "song.mp3");
        File.WriteAllText(filePath, "audio");
        var launcherPaths = new List<string>();
        var view = new FakeMainView
        {
            SelectedDownloadTask = new DownloadTask
            {
                TaskId = "task-1",
                Status = TaskStatus.Completed,
                FilePath = filePath,
                FileAvailable = true
            }
        };
        var presenter = new MainPresenter(
            new FakeEngineClient(),
            view,
            root,
            launcherPaths.Add);
        bool opened = presenter.OpenSelectedFolder();

        Assert.Equal(string.Empty, view.ErrorText);
        Assert.True(opened);
        Assert.Equal(new[] { filePath }, launcherPaths);
        Assert.Equal(string.Empty, view.ErrorText);
    }

    [Theory]
    [InlineData("url", "https://engine.invalid/media/song.mp3")]
    [InlineData("unc", @"\\unrelated-share\Music\song.mp3")]
    [InlineData("outside-root", @"..\song.mp3")]
    [InlineData("missing", "song.mp3")]
    public void Open_selected_folder_rejects_unsafe_or_missing_paths_without_launching(
        string caseName,
        string unsafePath)
    {
        string root = Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string candidatePath = caseName == "url" || caseName == "unc"
            ? unsafePath
            : Path.GetFullPath(Path.Combine(root, unsafePath));
        var launcherPaths = new List<string>();
        var view = new FakeMainView
        {
            SelectedDownloadTask = new DownloadTask
            {
                TaskId = "task-1",
                Status = TaskStatus.Completed,
                FilePath = candidatePath,
                FileAvailable = true
            }
        };
        var presenter = new MainPresenter(
            new FakeEngineClient(),
            view,
            root,
            launcherPaths.Add);

        bool opened = presenter.OpenSelectedFolder();

        Assert.False(opened);
        Assert.Empty(launcherPaths);
        Assert.Equal("无法打开所在文件夹。请确认下载已完成且文件仍位于下载目录中。", view.ErrorText);
        Assert.DoesNotContain(candidatePath, view.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public void Open_selected_folder_rejects_non_completed_task_without_launching()
    {
        string root = Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string filePath = Path.Combine(root, "song.mp3");
        File.WriteAllText(filePath, "audio");
        var launcherPaths = new List<string>();
        var view = new FakeMainView
        {
            SelectedDownloadTask = new DownloadTask
            {
                TaskId = "task-1",
                Status = TaskStatus.Downloading,
                FilePath = filePath,
                FileAvailable = true
            }
        };
        var presenter = new MainPresenter(
            new FakeEngineClient(),
            view,
            root,
            launcherPaths.Add);

        bool opened = presenter.OpenSelectedFolder();

        Assert.False(opened);
        Assert.Empty(launcherPaths);
        Assert.Equal("请先选择已完成的下载任务。", view.ErrorText);
    }

    [Fact]
    public async Task UpdateSourceCookies_sends_mapping_and_reports_fixed_private_success()
    {
        string cookie = "SYNTHETIC-COOKIE-7304";
        var client = new FakeEngineClient();
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        bool saved = await presenter.UpdateSourceCookiesAsync(
            new Dictionary<string, string> { ["QQMusicClient"] = cookie });

        Assert.True(saved);
        Assert.Equal(1, client.UpdateSourceCookieCalls);
        var request = Assert.Single(client.SourceCookieRequests);
        Assert.Equal("QQMusicClient", Assert.Single(request).Key);
        Assert.Equal(cookie, Assert.Single(request).Value);
        Assert.Equal("Cookie 已保存。", view.StatusText);
        Assert.Equal(string.Empty, view.ErrorText);
        Assert.DoesNotContain(cookie, view.StatusText, StringComparison.Ordinal);
        Assert.DoesNotContain(cookie, view.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateSourceCookies_clear_reports_fixed_private_success()
    {
        var client = new FakeEngineClient();
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        bool saved = await presenter.UpdateSourceCookiesAsync(new Dictionary<string, string>());

        Assert.True(saved);
        Assert.Empty(Assert.Single(client.SourceCookieRequests));
        Assert.Equal("Cookie 已清除。", view.StatusText);
        Assert.Equal(string.Empty, view.ErrorText);
    }

    [Fact]
    public async Task UpdateProxy_reports_exact_restart_required_status_and_forwards_configuration()
    {
        const string username = "SYNTHETIC-PROXY-USER-7309";
        const string password = "SYNTHETIC-PROXY-PASSWORD-7310";
        var client = new FakeEngineClient();
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);
        var proxy = new ProxyConfiguration
        {
            Mode = "http",
            Host = "proxy.example.invalid",
            Port = 8080,
            Username = username,
            Password = password
        };

        bool saved = await presenter.UpdateProxyAsync(proxy);

        Assert.True(saved);
        Assert.Equal(1, client.UpdateProxyCalls);
        Assert.Same(proxy, client.ProxyRequests.Single());
        Assert.Equal("\u4ee3\u7406\u8bbe\u7f6e\u5c06\u5728\u91cd\u542f\u5e94\u7528\u540e\u751f\u6548\u3002", view.StatusText);
        Assert.Equal(string.Empty, view.ErrorText);
        Assert.DoesNotContain(username, view.StatusText, StringComparison.Ordinal);
        Assert.DoesNotContain(password, view.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateProxy_failure_uses_safe_error_and_does_not_expose_configuration()
    {
        const string host = "proxy.example.invalid";
        const string username = "SYNTHETIC-PROXY-USER-7311";
        const string password = "SYNTHETIC-PROXY-PASSWORD-7312";
        var client = new FakeEngineClient
        {
            UpdateProxyException = new EngineApiException(
                "engine echoed " + host + username + password,
                "unauthorized",
                401)
        };
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        bool saved = await presenter.UpdateProxyAsync(new ProxyConfiguration
        {
            Mode = "socks5",
            Host = host,
            Port = 1080,
            Username = username,
            Password = password
        });

        Assert.False(saved);
        Assert.Equal("\u4fdd\u5b58\u4ee3\u7406\u8bbe\u7f6e\u5931\u8d25\uff1a\u53d1\u751f\u672a\u5206\u7c7b\u9519\u8bef\u3002\u8bf7\u91cd\u8bd5\uff1b\u5982\u679c\u6301\u7eed\u5931\u8d25\uff0c\u8bf7\u67e5\u770b\u8bca\u65ad\u4fe1\u606f\u3002", view.ErrorText);
        Assert.DoesNotContain(host, view.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(username, view.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(password, view.ErrorText, StringComparison.Ordinal);
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task UpdateProxy_failure_does_not_expose_encoded_userinfo_to_presenter_surfaces()
    {
        const string username = "user@example";
        const string password = "p@ssword";
        const string httpUrl = "http://user%40example:p%40ssword@example.invalid:8080";
        const string socksUrl = "socks5://user%40example:p%40ssword@example.invalid:1080";
        var client = new FakeEngineClient
        {
            UpdateProxyException = new EngineApiException(
                "engine echoed " + httpUrl + " and " + socksUrl,
                "invalid_request",
                409)
        };
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        bool saved = await presenter.UpdateProxyAsync(new ProxyConfiguration
        {
            Mode = "http",
            Host = "example.invalid",
            Port = 8080,
            Username = username,
            Password = password
        });

        Assert.False(saved);
        string[] forbiddenValues =
        {
            httpUrl,
            socksUrl,
            username,
            password,
            "user%40example",
            "p%40ssword",
            "user%40",
            "%40example",
            "p%40",
            "%40ssword"
        };
        Assert.All(
            forbiddenValues,
            value =>
            {
                Assert.DoesNotContain(value, view.ErrorText, StringComparison.Ordinal);
                Assert.DoesNotContain(value, view.StatusText, StringComparison.Ordinal);
            });
        Assert.False(view.IsBusy);
    }

    [Fact]
    public async Task UpdateSourceCookies_failure_uses_safe_error_and_does_not_expose_cookie()
    {
        string cookie = "SYNTHETIC-COOKIE-7305";
        var client = new FakeEngineClient
        {
            UpdateSourceCookiesException = new EngineApiException(
                "engine said SYNTHETIC-COOKIE-7305 failed",
                "unauthorized",
                401)
        };
        var view = new FakeMainView();
        var presenter = new MainPresenter(client, view);

        bool saved = await presenter.UpdateSourceCookiesAsync(
            new Dictionary<string, string> { ["QQMusicClient"] = cookie });

        Assert.False(saved);
        Assert.Equal("保存 Cookie 失败：发生未分类错误。请重试；如果持续失败，请查看诊断信息。", view.ErrorText);
        Assert.DoesNotContain(cookie, view.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain(cookie, view.StatusText, StringComparison.Ordinal);
        Assert.False(view.IsBusy);
    }
    private static void AssertProgress(
        SourceProgressItem item,
        string sourceId,
        string displayName,
        string status,
        int resultCount,
        string description)
    {
        Assert.Equal(sourceId, item.SourceId);
        Assert.Equal(displayName, item.DisplayName);
        Assert.Equal(status, item.Status);
        Assert.Equal(resultCount, item.ResultCount);
        Assert.Equal(description, item.Description);
    }


    private static FakeEngineClient CreateSearchClient(Dictionary<string, Song[]> results)
    {
        return new FakeEngineClient { SearchResponse = new SearchResponse { Results = results } };
    }
}

public sealed class SearchProgressTests
{
    [Fact]
    public async Task Search_shows_long_running_status_while_pending()
    {
        TaskCompletionSource<SearchResponse> gate = new TaskCompletionSource<SearchResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        FakeEngineClient client = new FakeEngineClient { SearchGate = gate };
        FakeMainView view = new FakeMainView
        {
            Keyword = "hello",
            SelectedSourceIds = new List<string> { "source" }
        };
        MainPresenter presenter = new MainPresenter(client, view);

        Task searchTask = presenter.SearchAsync();
        try
        {
            await Task.Delay(20);
            Assert.Equal("正在搜索，最多可能需要约 5 分钟。", view.StatusText);
        }
        finally
        {
            gate.SetResult(new SearchResponse
            {
                Results = new Dictionary<string, Song[]>
                {
                    ["source"] = new[] { new Song { SongId = "song" } }
                }
            });
            await searchTask;
        }

        Assert.Single(view.SearchResults);
    }
}
