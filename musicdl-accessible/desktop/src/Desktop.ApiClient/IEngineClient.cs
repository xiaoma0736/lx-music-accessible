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
    }
}
