using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Linq;
using System.Threading.Tasks;
using Desktop.ApiClient;
using Desktop.UI.Presentation;
using Desktop.Models;
using Xunit;

public sealed class MainPresenterTests
{
    [Fact]
    public async Task Initialize_loads_health_and_enabled_sources()
    {
        var client = new FakeEngineClient
        {
            HealthResult = new EngineInfo { EngineVersion = "1.0" },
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
        Assert.Equal("search_failed: engine rejected search", view.ErrorText);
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
        Assert.Equal("unauthorized: denied", view.ErrorText);

        client.HealthException = new InvalidOperationException("secret-token-value");
        await presenter.InitializeAsync();
        Assert.Equal("Unexpected error: InvalidOperationException", view.ErrorText);
        Assert.DoesNotContain("secret-token-value", view.ErrorText);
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
        Assert.Equal("engine_unavailable: stopped", view.ErrorText);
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

        Assert.Equal("检查上游版本失败：engine stopped", view.StatusText);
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

        Assert.Equal("连接失败：引擎未响应。", view.ErrorText);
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

        Assert.Equal("连接失败：引擎未响应。", view.ErrorText);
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

        Assert.Equal("连接失败：引擎未响应。", view.ErrorText);
        Assert.DoesNotContain("timeout", view.ErrorText);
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
