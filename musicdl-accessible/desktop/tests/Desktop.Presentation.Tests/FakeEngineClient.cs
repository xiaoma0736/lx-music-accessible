using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Desktop.ApiClient;
using Desktop.Models;

public sealed class FakeEngineClient : IEngineClient
{
    public EngineInfo HealthResult { get; set; }
    public Exception HealthException { get; set; }
    public TaskCompletionSource<EngineInfo> HealthGate { get; set; }

    public IReadOnlyList<SourceInfo> SourcesResult { get; set; }
    public Exception SourcesException { get; set; }

    public SearchResponse SearchResponse { get; set; }
    public Exception SearchException { get; set; }
    public TaskCompletionSource<SearchResponse> SearchGate { get; set; }
    public IList<SearchRequest> SearchRequests { get; } = new List<SearchRequest>();

    public IList<string> CreatedSongIds { get; } = new List<string>();
    public Exception CreateDownloadException { get; set; }
    public TaskCompletionSource<DownloadTask> CreateDownloadGate { get; set; }

    public IReadOnlyList<DownloadTask> TasksResult { get; set; }
    public Exception ListTasksException { get; set; }
    public TaskCompletionSource<IReadOnlyList<DownloadTask>> ListTasksGate { get; set; }

    public IList<string> CancelledTaskIds { get; } = new List<string>();
    public Exception CancelException { get; set; }

    public IList<string> RetriedTaskIds { get; } = new List<string>();
    public Exception RetryException { get; set; }

    public UpstreamCheck UpstreamCheck { get; set; }
    public Exception UpstreamCheckException { get; set; }

    public int HealthCalls { get; private set; }
    public int SourcesCalls { get; private set; }
    public int ListTasksCalls { get; private set; }
    public int UpstreamCheckCalls { get; private set; }

    public Task<EngineInfo> HealthAsync(CancellationToken cancellationToken)
    {
        HealthCalls++;
        if (HealthGate != null)
        {
            return HealthGate.Task;
        }

        return Result(HealthResult, HealthException);
    }

    public Task<IReadOnlyList<SourceInfo>> SourcesAsync(CancellationToken cancellationToken)
    {
        SourcesCalls++;
        return Result(SourcesResult, SourcesException);
    }

    public Task<SearchResponse> SearchAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        SearchRequests.Add(request);
        if (SearchGate != null)
        {
            return SearchGate.Task;
        }

        return Result(SearchResponse, SearchException);
    }

    public Task<DownloadTask> CreateDownloadAsync(string songId, CancellationToken cancellationToken)
    {
        CreatedSongIds.Add(songId);
        if (CreateDownloadGate != null)
        {
            return CreateDownloadGate.Task;
        }

        return Result(new DownloadTask { SongId = songId }, CreateDownloadException);
    }

    public Task<IReadOnlyList<DownloadTask>> ListTasksAsync(CancellationToken cancellationToken)
    {
        ListTasksCalls++;
        if (ListTasksGate != null)
        {
            return ListTasksGate.Task;
        }

        return Result(TasksResult, ListTasksException);
    }

    public Task<DownloadTask> GetTaskAsync(string taskId, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<DownloadTask> CancelAsync(string taskId, CancellationToken cancellationToken)
    {
        CancelledTaskIds.Add(taskId);
        return Result(new DownloadTask { TaskId = taskId }, CancelException);
    }

    public Task<DownloadTask> RetryAsync(string taskId, CancellationToken cancellationToken)
    {
        RetriedTaskIds.Add(taskId);
        return Result(new DownloadTask { TaskId = taskId }, RetryException);
    }

    public Task<UpstreamCheck> CheckUpstreamAsync(CancellationToken cancellationToken)
    {
        UpstreamCheckCalls++;
        return Result(UpstreamCheck, UpstreamCheckException);
    }

    private static Task<T> Result<T>(T result, Exception exception)
    {
        if (exception != null)
        {
            return Task.FromException<T>(exception);
        }

        return Task.FromResult(result);
    }
}
