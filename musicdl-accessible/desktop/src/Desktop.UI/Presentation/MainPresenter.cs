using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Desktop.ApiClient;
using Desktop.Models;

namespace Desktop.UI.Presentation
{
    public sealed class MainPresenter
    {
        private readonly IEngineClient _engineClient;
        private readonly IMainView _view;
        private readonly List<SourceInfo> _enabledSources = new List<SourceInfo>();
        private int _operationInProgress;
        private int _pollInProgress;
        private int _searchPollInProgress;
        private int _searchRunning;
        private string _searchJobId;
        private readonly HashSet<string> _searchResultIds = new HashSet<string>();

        public int SearchLimitPerSource { get; set; } = 5;

        public MainPresenter(IEngineClient engineClient, IMainView view)
        {
            if (engineClient == null)
            {
                throw new ArgumentNullException(nameof(engineClient));
            }

            if (view == null)
            {
                throw new ArgumentNullException(nameof(view));
            }

            _engineClient = engineClient;
            _view = view;
        }

        public async Task InitializeAsync()
        {
            if (!BeginOperation())
            {
                return;
            }

            try
            {
                await _engineClient.HealthAsync(CancellationToken.None).ConfigureAwait(true);
                IReadOnlyList<SourceInfo> sources = await _engineClient
                    .SourcesAsync(CancellationToken.None)
                    .ConfigureAwait(true);
                StoreEnabledSources(sources);
                _view.SetSources(_enabledSources);
                _view.StatusText = "Connected";
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                EndOperation();
            }
        }

        public async Task SearchAsync()
        {
            if (!BeginOperation())
            {
                return;
            }

            try
            {
                string keyword = _view.Keyword;
                if (string.IsNullOrWhiteSpace(keyword))
                {
                    _view.ErrorText = "请输入关键词";
                    return;
                }

                _view.StatusText = "正在搜索，最多可能需要约 5 分钟。";
                IReadOnlyList<string> sourceIds = GetSearchSourceIds();
                SearchResponse response = await _engineClient
                    .SearchAsync(
                        new SearchRequest
                        {
                            Keyword = keyword.Trim(),
                            LimitPerSource = SearchLimitPerSource,
                            Sources = sourceIds.ToArray()
                        },
                        CancellationToken.None)
                    .ConfigureAwait(true);
                IReadOnlyList<Song> results = SelectResults(response, sourceIds);
                _view.SetSearchResults(results);
                _view.StatusText = BuildSearchStatus(
                    response,
                    results.Count);
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                EndOperation();
            }
        }

        public bool IsSearchRunning
        {
            get { return Volatile.Read(ref _searchRunning) != 0; }
        }

        public async Task<bool> StartSearchAsync()
        {
            if (!BeginOperation())
            {
                return false;
            }

            try
            {
                string keyword = _view.Keyword;
                if (string.IsNullOrWhiteSpace(keyword))
                {
                    _view.ErrorText = "请输入关键词";
                    EndOperation();
                    return false;
                }

                IReadOnlyList<string> sourceIds = GetSearchSourceIds();
                if (sourceIds == null || sourceIds.Count == 0)
                {
                    _view.ErrorText = "请选择音源";
                    EndOperation();
                    return false;
                }

                _view.SetSearchResults(new Song[0]);
                _searchResultIds.Clear();
                int totalSources = sourceIds.Count;
                _view.StatusText = "正在搜索：0/" + totalSources.ToString(CultureInfo.InvariantCulture)
                    + " 个音源完成，已找到 0 条结果。";
                SearchJobCreated created = await _engineClient
                    .StartSearchJobAsync(
                        new SearchRequest
                        {
                            Keyword = keyword.Trim(),
                            LimitPerSource = SearchLimitPerSource,
                            Sources = sourceIds.ToArray()
                        },
                        CancellationToken.None)
                    .ConfigureAwait(true);
                if (created == null || string.IsNullOrEmpty(created.SearchJobId))
                {
                    throw new InvalidOperationException("The engine did not return a search job ID.");
                }

                _searchJobId = created.SearchJobId;
                Volatile.Write(ref _searchRunning, 1);
                return true;
            }
            catch (Exception exception)
            {
                ResetSearchJob();
                EndOperation();
                ShowError(exception);
                return false;
            }
        }

        public async Task PollSearchAsync()
        {
            if (Volatile.Read(ref _searchRunning) == 0)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref _searchPollInProgress, 1, 0) != 0)
            {
                return;
            }

            try
            {
                SearchJobStatus status = await _engineClient
                    .GetSearchJobAsync(_searchJobId, CancellationToken.None)
                    .ConfigureAwait(true);
                if (status == null)
                {
                    throw new InvalidOperationException("The engine returned no search status.");
                }

                List<Song> unseenSongs = SelectUnseenJobResults(status);
                _view.AppendSearchResults(unseenSongs);
                _searchResultIds.UnionWith(SelectSongIds(unseenSongs));

                if (string.Equals(status.State, "completed", StringComparison.Ordinal))
                {
                    CompleteSearch(status);
                }
                else
                {
                    SetRunningJobStatus(status);
                }
            }
            catch (Exception exception)
            {
                ResetSearchJob();
                EndSearch();
                ShowError(exception);
            }
            finally
            {
                Volatile.Write(ref _searchPollInProgress, 0);
            }
        }

        public async Task AddSelectedAsync()
        {
            if (!BeginOperation())
            {
                return;
            }

            try
            {
                IReadOnlyList<string> songIds = _view.GetSelectedSongIds();
                if (songIds == null || songIds.Count == 0)
                {
                    _view.ErrorText = "请先选择要下载的歌曲";
                    return;
                }

                for (int index = 0; index < songIds.Count; index++)
                {
                    await _engineClient
                        .CreateDownloadAsync(songIds[index], CancellationToken.None)
                        .ConfigureAwait(true);
                }

                await RefreshTasksAsync().ConfigureAwait(true);
                _view.StatusText = "Added " + songIds.Count + " download(s)";
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                EndOperation();
            }
        }

        public async Task RefreshQueueAsync()
        {
            if (!BeginOperation())
            {
                return;
            }

            try
            {
                await RefreshTasksAsync().ConfigureAwait(true);
                _view.StatusText = "Queue refreshed";
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                EndOperation();
            }
        }

        public async Task CancelSelectedAsync()
        {
            if (!BeginOperation())
            {
                return;
            }

            try
            {
                string taskId = _view.GetSelectedTaskId();
                if (string.IsNullOrEmpty(taskId))
                {
                    _view.ErrorText = "请先选择下载任务";
                    return;
                }

                await _engineClient.CancelAsync(taskId, CancellationToken.None).ConfigureAwait(true);
                await RefreshTasksAsync().ConfigureAwait(true);
                _view.StatusText = "Task cancelled";
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                EndOperation();
            }
        }

        public async Task RetrySelectedAsync()
        {
            if (!BeginOperation())
            {
                return;
            }

            try
            {
                string taskId = _view.GetSelectedTaskId();
                if (string.IsNullOrEmpty(taskId))
                {
                    _view.ErrorText = "请先选择下载任务";
                    return;
                }

                await _engineClient.RetryAsync(taskId, CancellationToken.None).ConfigureAwait(true);
                await RefreshTasksAsync().ConfigureAwait(true);
                _view.StatusText = "Task retry requested";
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                EndOperation();
            }
        }

        public async Task PollTickAsync()
        {
            if (!_view.QueueVisible)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref _pollInProgress, 1, 0) != 0)
            {
                return;
            }

            try
            {
                IReadOnlyList<DownloadTask> tasks = await _engineClient
                    .ListTasksAsync(CancellationToken.None)
                    .ConfigureAwait(true);
                _view.SetTasks(tasks);
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
            finally
            {
                Volatile.Write(ref _pollInProgress, 0);
            }
        }

        public async Task CheckUpstreamAsync()
        {
            if (!BeginOperation())
            {
                return;
            }

            try
            {
                _view.StatusText = "正在检查上游版本...";
                UpstreamCheck result = await _engineClient
                    .CheckUpstreamAsync(CancellationToken.None)
                    .ConfigureAwait(true);
                _view.StatusText = !string.IsNullOrEmpty(result.Error)
                    ? "检查上游版本失败：" + result.Error
                    : result.UpdateAvailable
                        ? "上游有新版本：" + result.LatestVersion
                        : "已是最新版本：" + result.CurrentVersion;
            }
            catch (Exception exception)
            {
                _view.StatusText = "检查上游版本失败：" + exception.Message;
            }
            finally
            {
                EndOperation();
            }
        }

        private void CompleteSearch(SearchJobStatus status)
        {
            _searchJobId = null;
            _searchResultIds.Clear();
            Volatile.Write(ref _searchRunning, 0);
            _view.StatusText = BuildJobStatus(status, "搜索完成", "找到");
            _view.CompleteOperationWithoutFocus();
            Volatile.Write(ref _operationInProgress, 0);
        }

        private void EndSearch()
        {
            _view.CompleteOperationWithoutFocus();
            Volatile.Write(ref _operationInProgress, 0);
            Volatile.Write(ref _searchRunning, 0);
        }

        private void ResetSearchJob()
        {
            _searchJobId = null;
            _searchResultIds.Clear();
        }

        private void SetRunningJobStatus(SearchJobStatus status)
        {
            int resultCount = status == null ? 0 : status.ResultCount;
            int completedCount = status == null ? 0 : status.CompletedSourceCount;
            int totalCount = status == null ? 0 : status.TotalSourceCount;
            _view.StatusText = "正在搜索："
                + completedCount.ToString(CultureInfo.InvariantCulture)
                + "/" + totalCount.ToString(CultureInfo.InvariantCulture)
                + " 个音源完成，已找到 "
                + resultCount.ToString(CultureInfo.InvariantCulture)
                + " 条结果。";
        }

        private List<Song> SelectUnseenJobResults(SearchJobStatus status)
        {
            var unseenSongs = new List<Song>();
            var snapshotSongIds = new HashSet<string>();
            if (status.Results == null)
            {
                return unseenSongs;
            }

            foreach (KeyValuePair<string, Song[]> sourceResults in status.Results)
            {
                Song[] songs = sourceResults.Value;
                if (songs == null)
                {
                    continue;
                }

                for (int index = 0; index < songs.Length; index++)
                {
                    Song song = songs[index];
                    if (song == null || string.IsNullOrEmpty(song.SongId))
                    {
                        continue;
                    }

                    if (!snapshotSongIds.Add(song.SongId) || _searchResultIds.Contains(song.SongId))
                    {
                        continue;
                    }

                    unseenSongs.Add(song);
                }
            }

            return unseenSongs;
        }

        private static IEnumerable<string> SelectSongIds(IReadOnlyList<Song> songs)
        {
            for (int index = 0; index < songs.Count; index++)
            {
                if (!string.IsNullOrEmpty(songs[index].SongId))
                {
                    yield return songs[index].SongId;
                }
            }
        }

        private static string BuildJobStatus(
            SearchJobStatus status,
            string prefix,
            string resultVerb)
        {
            int resultCount = status == null ? 0 : status.ResultCount;
            int completedCount = status == null ? 0 : status.CompletedSourceCount;
            int totalCount = status == null ? 0 : status.TotalSourceCount;
            string statusText = prefix
                + "：" + completedCount.ToString(CultureInfo.InvariantCulture)
                + "/" + totalCount.ToString(CultureInfo.InvariantCulture)
                + " 个音源完成，" + resultVerb + " "
                + resultCount.ToString(CultureInfo.InvariantCulture)
                + " 条结果。";
            List<string> failureNames = BuildJobFailureNames(status);
            if (failureNames.Count == 0)
            {
                return statusText;
            }

            int failureCount = failureNames.Count;
            return statusText + "；" + failureCount.ToString(CultureInfo.InvariantCulture)
                + " 个音源失败：" + string.Join("、", failureNames.ToArray()) + "。";
        }

        private static List<string> BuildJobFailureNames(SearchJobStatus status)
        {
            var names = new List<string>();
            if (status == null || status.Failures == null)
            {
                return names;
            }

            for (int index = 0; index < status.Failures.Length; index++)
            {
                SourceFailure failure = status.Failures[index];
                if (failure != null && !string.IsNullOrWhiteSpace(failure.Source))
                {
                    names.Add(failure.Source);
                }
            }

            return names;
        }

        private async Task RefreshTasksAsync()
        {
            IReadOnlyList<DownloadTask> tasks = await _engineClient
                .ListTasksAsync(CancellationToken.None)
                .ConfigureAwait(true);
            _view.SetTasks(tasks);
        }

        private IReadOnlyList<string> GetSearchSourceIds()
        {
            IReadOnlyList<string> selectedIds = _view.GetSelectedSourceIds();
            if (selectedIds != null && selectedIds.Count > 0)
            {
                return selectedIds;
            }

            return _enabledSources.Select(source => source.Id).ToArray();
        }

        private void StoreEnabledSources(IReadOnlyList<SourceInfo> sources)
        {
            _enabledSources.Clear();
            if (sources == null)
            {
                return;
            }

            for (int index = 0; index < sources.Count; index++)
            {
                SourceInfo source = sources[index];
                if (source != null && source.Enabled)
                {
                    _enabledSources.Add(source);
                }
            }
        }

        private IReadOnlyList<Song> SelectResults(SearchResponse response, IReadOnlyList<string> sourceIds)
        {
            var results = new List<Song>();
            if (response == null || response.Results == null)
            {
                return results;
            }

            for (int sourceIndex = 0; sourceIndex < sourceIds.Count; sourceIndex++)
            {
                Song[] sourceSongs;
                if (!response.Results.TryGetValue(sourceIds[sourceIndex], out sourceSongs)
                    || sourceSongs == null)
                {
                    continue;
                }

                for (int songIndex = 0; songIndex < sourceSongs.Length; songIndex++)
                {
                    Song song = sourceSongs[songIndex];
                    if (song != null)
                    {
                        results.Add(song);
                    }
                }
            }

            return results;
        }

        private bool BeginOperation()
        {
            if (Interlocked.CompareExchange(ref _operationInProgress, 1, 0) != 0)
            {
                return false;
            }

            _view.ErrorText = string.Empty;
            _view.IsBusy = true;
            return true;
        }

        private void EndOperation()
        {
            _view.IsBusy = false;
            Volatile.Write(ref _operationInProgress, 0);
        }

        private static string BuildSearchStatus(
            SearchResponse response,
            int resultCount)
        {
            string failureNames = BuildFailureNames(response);
            if (string.IsNullOrEmpty(failureNames))
            {
                return "搜索完成，找到 " + resultCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " 个结果。";
            }

            int failureCount = response == null || response.Failures == null
                ? 0
                : response.Failures.Length;
            return "搜索完成，找到 " + resultCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " 个结果；" + failureCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " 个音源失败：" + failureNames + "。";
        }

        private static string BuildFailureNames(SearchResponse response)
        {
            if (response == null || response.Failures == null || response.Failures.Length == 0)
            {
                return string.Empty;
            }

            var names = new List<string>();
            for (int index = 0; index < response.Failures.Length; index++)
            {
                SourceFailure failure = response.Failures[index];
                if (failure != null && !string.IsNullOrWhiteSpace(failure.Source))
                {
                    names.Add(failure.Source);
                }
            }

            return string.Join("、", names.ToArray());
        }

        internal static string DescribeError(Exception exception)
        {
            EngineApiException apiException = exception as EngineApiException;
            if (apiException != null)
            {
                return apiException.Code + ": " + apiException.Message;
            }

            if (exception is HttpRequestException || exception is TaskCanceledException)
            {
                return "连接失败：引擎未响应。";
            }

            return "Unexpected error: " + exception.GetType().Name;
        }

        private void ShowError(Exception exception)
        {
            _view.ErrorText = DescribeError(exception);
        }
    }
}
