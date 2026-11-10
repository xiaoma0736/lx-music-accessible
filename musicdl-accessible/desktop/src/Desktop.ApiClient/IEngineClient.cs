using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Desktop.Models;

namespace Desktop.ApiClient
{
    public interface IEngineClient
    {
        Task<EngineInfo> HealthAsync(CancellationToken cancellationToken);

        Task<IReadOnlyList<SourceInfo>> SourcesAsync(CancellationToken cancellationToken);

        Task<SearchResponse> SearchAsync(SearchRequest request, CancellationToken cancellationToken);

        Task<SearchJobCreated> StartSearchJobAsync(SearchRequest request, CancellationToken cancellation);

        Task<SearchJobStatus> GetSearchJobAsync(string searchJobId, CancellationToken cancellation);

        Task<SearchJobStatus> CancelSearchJobAsync(string searchJobId, CancellationToken cancellation);

        Task<DownloadTask> CreateDownloadAsync(string songId, CancellationToken cancellationToken);

        Task<IReadOnlyList<DownloadTask>> ListTasksAsync(CancellationToken cancellationToken);

        Task<DownloadTask> GetTaskAsync(string taskId, CancellationToken cancellationToken);

        Task<DownloadTask> CancelAsync(string taskId, CancellationToken cancellationToken);

        Task<DownloadTask> RetryAsync(string taskId, CancellationToken cancellationToken);

        Task<UpstreamCheck> CheckUpstreamAsync(CancellationToken cancellationToken);

        Task<DiagnosticsInfo> GetDiagnosticsAsync(CancellationToken cancellationToken);

        Task UpdateSourceCookiesAsync(
            IReadOnlyDictionary<string, string> cookies,
            CancellationToken cancellationToken);

        Task UpdateProxyAsync(
            ProxyConfiguration proxy,
            CancellationToken cancellationToken);
    }
}
