using System;
using System.Collections.Generic;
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
