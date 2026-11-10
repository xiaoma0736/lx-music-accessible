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

    public SearchJobCreated SearchJobCreated { get; set; }
    public Exception StartSearchJobException { get; set; }
    public TaskCompletionSource<SearchJobCreated> StartSearchJobGate { get; set; }
    public SearchRequest StartSearchJobRequest { get; private set; }
    public IList<SearchRequest> StartSearchJobRequests { get; } = new List<SearchRequest>();

    public SearchJobStatus SearchJobStatus { get; set; } = new SearchJobStatus();
    public Exception GetSearchJobException { get; set; }
    public TaskCompletionSource<SearchJobStatus> GetSearchJobGate { get; set; }
    public string GetSearchJobId { get; private set; }
    public IList<string> GetSearchJobIds { get; } = new List<string>();

    public SearchJobStatus CancelSearchJobResult { get; set; }
    public Exception CancelSearchJobException { get; set; }
    public TaskCompletionSource<SearchJobStatus> CancelSearchJobGate { get; set; }
    public string CancelSearchJobId { get; private set; }
    public IList<string> CancelledSearchJobIds { get; } = new List<string>();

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

    public DiagnosticsInfo DiagnosticsResult { get; set; }
    public Exception DiagnosticsException { get; set; }

    public IList<IReadOnlyDictionary<string, string>> SourceCookieRequests { get; } =
        new List<IReadOnlyDictionary<string, string>>();
    public Exception UpdateSourceCookiesException { get; set; }
    public int UpdateSourceCookieCalls { get; private set; }

    public IList<ProxyConfiguration> ProxyRequests { get; } = new List<ProxyConfiguration>();
    public Exception UpdateProxyException { get; set; }
    public int UpdateProxyCalls { get; private set; }

    public int StartSearchJobCalls { get; private set; }
    public int GetSearchJobCalls { get; private set; }
    public int CancelSearchJobCalls { get; private set; }


    public int HealthCalls { get; private set; }
    public int SourcesCalls { get; private set; }
    public int ListTasksCalls { get; private set; }
    public int UpstreamCheckCalls { get; private set; }
    public int DiagnosticsCalls { get; private set; }

    public Task UpdateSourceCookiesAsync(
        IReadOnlyDictionary<string, string> cookies,
        CancellationToken cancellationToken)
    {
        UpdateSourceCookieCalls++;
        var request = new Dictionary<string, string>(StringComparer.Ordinal);
        if (cookies != null)
        {
            foreach (KeyValuePair<string, string> item in cookies)
            {
                request[item.Key] = item.Value;
            }
        }

        SourceCookieRequests.Add(request);
        if (UpdateSourceCookiesException != null)
        {
            return Task.FromException(UpdateSourceCookiesException);
        }

        return Task.FromResult(0);
    }

    public Task UpdateProxyAsync(
        ProxyConfiguration proxy,
        CancellationToken cancellationToken)
    {
        UpdateProxyCalls++;
        ProxyRequests.Add(proxy);
        if (UpdateProxyException != null)
        {
            return Task.FromException(UpdateProxyException);
        }

        return Task.FromResult(0);
    }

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

    public Task<SearchJobCreated> StartSearchJobAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        StartSearchJobCalls++;
        StartSearchJobRequest = request;
        StartSearchJobRequests.Add(request);
        if (StartSearchJobGate != null)
        {
            return StartSearchJobGate.Task;
        }

        return Result(SearchJobCreated, StartSearchJobException);
    }

    public Task<SearchJobStatus> GetSearchJobAsync(string searchJobId, CancellationToken cancellationToken)
    {
        GetSearchJobCalls++;
        GetSearchJobId = searchJobId;
        GetSearchJobIds.Add(searchJobId);
        if (GetSearchJobGate != null)
        {
            return GetSearchJobGate.Task;
        }

        return Result(SearchJobStatus, GetSearchJobException);
    }

        public Task<SearchJobStatus> CancelSearchJobAsync(string searchJobId, CancellationToken cancellationToken)
        {
            CancelSearchJobCalls++;
            CancelSearchJobId = searchJobId;
            CancelledSearchJobIds.Add(searchJobId);
            if (CancelSearchJobGate != null)
            {
                return CancelSearchJobGate.Task;
            }

            return Result(CancelSearchJobResult, CancelSearchJobException);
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

    public Task<DiagnosticsInfo> GetDiagnosticsAsync(CancellationToken cancellationToken)
    {
        DiagnosticsCalls++;
        return Result(DiagnosticsResult, DiagnosticsException);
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
