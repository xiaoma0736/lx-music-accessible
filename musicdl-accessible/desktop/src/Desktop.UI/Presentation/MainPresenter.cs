using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Desktop.ApiClient;
using Desktop.Models;
using TaskStatus = Desktop.Models.TaskStatus;

namespace Desktop.UI.Presentation
{
    public sealed class MainPresenter
    {
        private readonly IEngineClient _engineClient;
        private readonly IMainView _view;
        private readonly List<SourceInfo> _enabledSources = new List<SourceInfo>();
        private readonly string _downloadRoot;
        private readonly Action<string> _launchFolder;
        private int _operationInProgress;
        private int _pollInProgress;
        private int _searchPollInProgress;
        private int _searchRunning;
        private string _searchJobId;
        private int _searchJobGeneration;
        private int _searchCancelRequested;
        private int _searchCancelRequestInProgress;
        private readonly HashSet<string> _searchResultIds = new HashSet<string>();

        public int SearchLimitPerSource { get; set; } = 5;

        public MainPresenter(IEngineClient engineClient, IMainView view)
            : this(engineClient, view, null, null)
        {
        }

        public MainPresenter(
            IEngineClient engineClient,
            IMainView view,
            string downloadRoot,
            Action<string> launchFolder)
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
            _downloadRoot = downloadRoot ?? string.Empty;
            _launchFolder = launchFolder ?? ExplorerFolderLauncher.OpenFolderAndSelectFile;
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
                Volatile.Write(ref _searchCancelRequested, 0);
                Volatile.Write(ref _searchCancelRequestInProgress, 0);
                _view.SetSourceProgress(BuildQueuedSourceProgress(sourceIds));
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
                Interlocked.Increment(ref _searchJobGeneration);
                Volatile.Write(ref _searchRunning, 1);
                return true;
            }
            catch (Exception exception)
            {
                ResetSearchJob();
                _view.SetSourceProgress(new SourceProgressItem[0]);
                EndOperation();
                ShowError(exception);
                return false;
            }
        }


        public bool CanCancelSearch
        {
            get
            {
                return IsSearchRunning
                       && !string.IsNullOrEmpty(_searchJobId)
                       && Volatile.Read(ref _searchCancelRequested) == 0
                       && Volatile.Read(ref _searchCancelRequestInProgress) == 0;
            }
        }

        public async Task<bool> CancelSearchAsync()
        {
            string searchJobId = _searchJobId;
            int searchJobGeneration = Volatile.Read(ref _searchJobGeneration);
            if (!IsSearchRunning || string.IsNullOrEmpty(searchJobId))
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _searchCancelRequestInProgress, 1, 0) != 0)
            {
                return false;
            }

            if (Volatile.Read(ref _searchCancelRequested) != 0)
            {
                Volatile.Write(ref _searchCancelRequestInProgress, 0);
                return false;
            }

            _view.StatusText = "已请求取消搜索。";
            try
            {
                SearchJobStatus status = await _engineClient
                    .CancelSearchJobAsync(searchJobId, CancellationToken.None)
                    .ConfigureAwait(true);
                if (status == null)
                {
                    throw new InvalidOperationException("The engine returned no cancellation status.");
                }

                if (!CanApplySearchStatus(searchJobGeneration))
                {
                    return false;
                }

                Volatile.Write(ref _searchCancelRequested, 1);
                _view.SetSourceProgress(BuildSourceProgress(status));
                if (string.Equals(status.State, "completed", StringComparison.Ordinal)
                    || string.Equals(status.State, "cancelled", StringComparison.Ordinal))
                {
                    CompleteSearch(status);
                }
                else
                {
                    _view.StatusText = "已请求取消搜索。";
                }

                return true;
            }
            catch (Exception exception)
            {
                if (!CanApplySearchStatus(searchJobGeneration))
                {
                    return false;
                }

                ShowError(exception);
                return false;
            }
            finally
            {
                Volatile.Write(ref _searchCancelRequestInProgress, 0);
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

            string searchJobId = _searchJobId;
            int searchJobGeneration = Volatile.Read(ref _searchJobGeneration);
            try
            {
                if (string.IsNullOrEmpty(searchJobId)
                    || !CanApplySearchStatus(searchJobGeneration))
                {
                    return;
                }

                SearchJobStatus status = await _engineClient
                    .GetSearchJobAsync(searchJobId, CancellationToken.None)
                    .ConfigureAwait(true);
                if (status == null)
                {
                    throw new InvalidOperationException("The engine returned no search status.");
                }

                if (!CanApplySearchStatus(searchJobGeneration))
                {
                    return;
                }

                List<Song> unseenSongs = SelectUnseenJobResults(status);
                _view.AppendSearchResults(unseenSongs);
                _searchResultIds.UnionWith(SelectSongIds(unseenSongs));
                _view.SetSourceProgress(BuildSourceProgress(status));

                if (string.Equals(status.State, "completed", StringComparison.Ordinal)
                    || string.Equals(status.State, "cancelled", StringComparison.Ordinal))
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
                if (!CanApplySearchStatus(searchJobGeneration))
                {
                    return;
                }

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

        public bool OpenSelectedFolder()
        {
            DownloadTask task = _view.GetSelectedDownloadTask();
            if (task == null || task.Status != TaskStatus.Completed)
            {
                _view.ErrorText = "请先选择已完成的下载任务。";
                return false;
            }

            string resolvedRoot;
            string resolvedFilePath;
            string folderPath;
            try
            {
                resolvedRoot = Path.GetFullPath(_downloadRoot);
                resolvedFilePath = Path.GetFullPath(task.FilePath ?? string.Empty);
                folderPath = Path.GetDirectoryName(resolvedFilePath);
            }
            catch (Exception)
            {
                ShowOpenFolderError();
                return false;
            }

            if (string.IsNullOrWhiteSpace(folderPath)
                || !IsInsideDownloadRoot(folderPath, resolvedRoot)
                || !File.Exists(resolvedFilePath))
            {
                ShowOpenFolderError();
                return false;
            }

            _view.ErrorText = string.Empty;
            try
            {
                _launchFolder(resolvedFilePath);
            }
            catch (Exception)
            {
                ShowOpenFolderError();
                return false;
            }

            _view.StatusText = "已打开所在文件夹。";
            return true;
        }

        private void ShowOpenFolderError()
        {
            _view.ErrorText = "无法打开所在文件夹。请确认下载已完成且文件仍位于下载目录中。";
        }

        private static bool IsInsideDownloadRoot(string path, string downloadRoot)
        {
            string normalizedRoot = downloadRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(normalizedRoot) || string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string rootBoundary = normalizedRoot + Path.DirectorySeparatorChar;
            return string.Equals(path, normalizedRoot, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(rootBoundary, StringComparison.OrdinalIgnoreCase);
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
                _view.StatusText = "检查上游版本失败：" + DescribeError(exception);
            }
            finally
            {
                EndOperation();
            }
        }

        public Task<bool> UpdateSourceCookiesAsync(IReadOnlyDictionary<string, string> cookies)
        {
            return UpdateSourceCookiesAsync(cookies, true);
        }

        internal async Task<bool> UpdateSourceCookiesAsync(
            IReadOnlyDictionary<string, string> cookies,
            bool announceStatus)
        {
            if (!BeginOperation())
            {
                return false;
            }

            try
            {
                await _engineClient
                    .UpdateSourceCookiesAsync(cookies, CancellationToken.None)
                    .ConfigureAwait(true);
                if (announceStatus)
                {
                    _view.StatusText = cookies != null && cookies.Count > 0
                        ? "Cookie 已保存。"
                        : "Cookie 已清除。";
                }
                return true;
            }
            catch (Exception exception)
            {
                _view.ErrorText = "保存 Cookie 失败：" + DescribeError(exception);
                return false;
            }
            finally
            {
                EndOperation();
            }
        }

        public Task<bool> UpdateProxyAsync(ProxyConfiguration proxy)
        {
            return UpdateProxyAsync(proxy, true);
        }

        internal async Task<bool> UpdateProxyAsync(ProxyConfiguration proxy, bool announceStatus)
        {
            if (!BeginOperation())
            {
                return false;
            }

            try
            {
                ProxyConfiguration requestProxy = proxy == null
                    ? ProxyConfiguration.None()
                    : proxy;
                await _engineClient
                    .UpdateProxyAsync(requestProxy, CancellationToken.None)
                    .ConfigureAwait(true);
                if (announceStatus)
                {
                    _view.StatusText = "\u4ee3\u7406\u8bbe\u7f6e\u5c06\u5728\u91cd\u542f\u5e94\u7528\u540e\u751f\u6548\u3002";
                }
                return true;
            }
            catch (Exception exception)
            {
                _view.ErrorText = "\u4fdd\u5b58\u4ee3\u7406\u8bbe\u7f6e\u5931\u8d25\uff1a" + DescribeError(exception);
                return false;
            }
            finally
            {
                EndOperation();
            }
        }

        public async Task LoadDiagnosticsAsync()
        {
            if (!BeginOperation())
            {
                return;
            }

            try
            {
                _view.StatusText = "正在获取引擎诊断...";
                DiagnosticsInfo diagnostics = await _engineClient
                    .GetDiagnosticsAsync(CancellationToken.None)
                    .ConfigureAwait(true);
                _view.ShowDiagnostics(diagnostics);
                _view.StatusText = "引擎诊断已打开。";
            }
            catch (Exception exception)
            {
                _view.ErrorText = "获取引擎诊断失败：" + DescribeError(exception);
            }
            finally
            {
                EndOperation();
            }
        }

        private void CompleteSearch(SearchJobStatus status)
        {
            Interlocked.Increment(ref _searchJobGeneration);
            bool cancelled = status != null
                && string.Equals(status.State, "cancelled", StringComparison.Ordinal);
            _searchJobId = null;
            _searchResultIds.Clear();
            Volatile.Write(ref _searchRunning, 0);
            Volatile.Write(ref _searchCancelRequested, 0);
            Volatile.Write(ref _searchCancelRequestInProgress, 0);
            _view.StatusText = cancelled
                ? BuildCancelledJobStatus(status)
                : BuildJobStatus(status, "搜索完成", "找到");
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
            Interlocked.Increment(ref _searchJobGeneration);
            _searchJobId = null;
            _searchResultIds.Clear();
            Volatile.Write(ref _searchCancelRequested, 0);
            Volatile.Write(ref _searchCancelRequestInProgress, 0);
        }

        private bool CanApplySearchStatus(int searchJobGeneration)
        {
            return Volatile.Read(ref _searchRunning) != 0
                   && searchJobGeneration == Volatile.Read(ref _searchJobGeneration);
        }

        private void SetRunningJobStatus(SearchJobStatus status)
        {
            int resultCount = status == null ? 0 : status.ResultCount;
            int completedCount = status == null ? 0 : status.CompletedSourceCount;
            int totalCount = status == null ? 0 : status.TotalSourceCount;
            bool cancellationRequested = status != null
                && (status.CancelRequested || Volatile.Read(ref _searchCancelRequested) != 0);
            string prefix = cancellationRequested ? "取消中" : "正在搜索";
            _view.StatusText = prefix + "："
                + completedCount.ToString(CultureInfo.InvariantCulture)
                + "/" + totalCount.ToString(CultureInfo.InvariantCulture)
                + " 个音源完成，已找到 "
                + resultCount.ToString(CultureInfo.InvariantCulture)
                + " 条结果。";
        }

        private IReadOnlyList<SourceProgressItem> BuildQueuedSourceProgress(
            IReadOnlyList<string> sourceIds)
        {
            var progress = new List<SourceProgressItem>();
            if (sourceIds == null)
            {
                return progress;
            }

            for (int index = 0; index < sourceIds.Count; index++)
            {
                string sourceId = sourceIds[index];
                if (string.IsNullOrEmpty(sourceId))
                {
                    continue;
                }

                SourceInfo source = FindEnabledSource(sourceId);
                progress.Add(
                    new SourceProgressItem
                    {
                        SourceId = sourceId,
                        DisplayName = GetSourceDisplayName(null, sourceId, source),
                        Status = "排队中",
                        ResultCount = 0,
                        Description = string.Empty
                    });
            }

            return progress;
        }

        private IReadOnlyList<SourceProgressItem> BuildSourceProgress(SearchJobStatus status)
        {
            var progress = new List<SourceProgressItem>();
            if (status == null || status.Sources == null)
            {
                return progress;
            }

            bool jobCancellationRequested = status.CancelRequested
                || Volatile.Read(ref _searchCancelRequested) != 0;
            for (int index = 0; index < status.Sources.Length; index++)
            {
                SearchJobSourceStatus source = status.Sources[index];
                if (source == null)
                {
                    continue;
                }

                bool cancellationRequested = jobCancellationRequested || source.CancelRequested;
                progress.Add(
                    new SourceProgressItem
                    {
                        SourceId = source.Source ?? string.Empty,
                        DisplayName = GetSourceDisplayName(source.DisplayName, source.Source, FindEnabledSource(source.Source)),
                        Status = GetSourceProgressStatus(source.Status, cancellationRequested),
                        ResultCount = source.ResultCount,
                        Description = GetSourceProgressDescription(source, cancellationRequested)
                    });
            }

            return progress;
        }

        private SourceInfo FindEnabledSource(string sourceId)
        {
            if (string.IsNullOrEmpty(sourceId))
            {
                return null;
            }

            for (int index = 0; index < _enabledSources.Count; index++)
            {
                if (string.Equals(_enabledSources[index].Id, sourceId, StringComparison.Ordinal))
                {
                    return _enabledSources[index];
                }
            }

            return null;
        }

        private static string GetSourceDisplayName(
            string engineDisplayName,
            string sourceId,
            SourceInfo source)
        {
            if (!string.IsNullOrWhiteSpace(engineDisplayName))
            {
                return engineDisplayName;
            }

            if (source != null && !string.IsNullOrWhiteSpace(source.DisplayName))
            {
                return source.DisplayName;
            }

            return string.IsNullOrEmpty(sourceId) ? string.Empty : sourceId;
        }

        private static string GetSourceProgressStatus(string status, bool cancellationRequested)
        {
            if (cancellationRequested
                && string.Equals(status, "searching", StringComparison.Ordinal))
            {
                return "取消中";
            }

            if (string.Equals(status, "queued", StringComparison.Ordinal))
            {
                return "排队中";
            }

            if (string.Equals(status, "completed", StringComparison.Ordinal))
            {
                return "已完成";
            }

            if (string.Equals(status, "failed", StringComparison.Ordinal))
            {
                return "失败";
            }

            if (string.Equals(status, "cancelled", StringComparison.Ordinal))
            {
                return "已取消";
            }

            return string.IsNullOrEmpty(status) ? string.Empty : status;
        }

        private static string GetSourceProgressDescription(
            SearchJobSourceStatus source,
            bool cancellationRequested)
        {
            if (cancellationRequested
                && string.Equals(source.Status, "searching", StringComparison.Ordinal))
            {
                return "等待当前音源搜索请求结束。";
            }

            return source.ErrorMessage ?? string.Empty;
        }

        private static string BuildCancelledJobStatus(SearchJobStatus status)
        {
            int completedCount = status == null ? 0 : status.CompletedSourceCount;
            int totalCount = status == null ? 0 : status.TotalSourceCount;
            int resultCount = status == null ? 0 : status.ResultCount;
            return "搜索已取消："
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
                return ErrorCatalog.Normalize(apiException.Code).Message;
            }

            if (exception is HttpRequestException || exception is TaskCanceledException)
            {
                return ErrorCatalog.Normalize("network_unavailable").Message;
            }

            return ErrorCatalog.FromException(exception).Message;
        }

        private void ShowError(Exception exception)
        {
            _view.ErrorText = DescribeError(exception);
        }
    }

    internal static class ExplorerFolderLauncher
    {
        public static void OpenFolderAndSelectFile(string filePath)
        {
            using (Process process = Process.Start(
                new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "/select,\"" + filePath + "\"",
                    UseShellExecute = true
                }))
            {
            }
        }
    }
}
