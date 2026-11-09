using System;
using System.Collections.Generic;
using Desktop.Models;
using Desktop.UI.Presentation;

public sealed class FakeMainView : IMainView
{
    public event EventHandler SearchRequested;
    public event EventHandler CancelSearchRequested;
    public event EventHandler AddSelectedRequested;
    public event EventHandler RefreshQueueRequested;
    public event EventHandler CancelRequested;
    public event EventHandler RetryRequested;
    public event EventHandler OpenFolderRequested;
    public event EventHandler UpstreamCheckRequested;
    public event EventHandler DiagnosticsRequested;

    public string Keyword { get; set; }
    public string StatusText { get; set; }
    public string ErrorText { get; set; }
    private bool _isBusy;

    public bool IsBusy
    {
        get { return _isBusy; }
        set { SetIsBusy(value); }
    }

    public int IsBusyChangeCount { get; private set; }
    public int CompleteOperationWithoutFocusCalls { get; private set; }
    public bool QueueVisible { get; set; }

    public IReadOnlyList<SourceInfo> Sources { get; private set; } = new SourceInfo[0];
    public IReadOnlyList<Song> SearchResults { get; private set; } = new Song[0];
    public IReadOnlyList<SourceProgressItem> SourceProgress { get; private set; } = new SourceProgressItem[0];
    public IList<IReadOnlyList<Song>> AppendSearchResultsCalls { get; } = new List<IReadOnlyList<Song>>();
    public IList<string> AppendedSongIds { get; } = new List<string>();
    public IList<IReadOnlyList<string>> SelectedSongIdsDuringAppendCalls { get; } = new List<IReadOnlyList<string>>();
    public IReadOnlyList<DownloadTask> Tasks { get; private set; } = new DownloadTask[0];
    public IReadOnlyList<DiagnosticsInfo> DiagnosticsShown { get; private set; } = new DiagnosticsInfo[0];

    public IList<string> SelectedSourceIds { get; set; } = new List<string>();
    public IList<string> SelectedSongIds { get; set; } = new List<string>();
    public string SelectedTaskId { get; set; }
    public DownloadTask SelectedDownloadTask { get; set; }

    public void SetIsBusy(bool isBusy)
    {
        _isBusy = isBusy;
        IsBusyChangeCount++;
    }

    public void CompleteOperationWithoutFocus()
    {
        SetIsBusy(false);
        CompleteOperationWithoutFocusCalls++;
    }

    public void SetSources(IReadOnlyList<SourceInfo> sources)
    {
        Sources = Copy<SourceInfo>(sources);
    }

    public void SetSearchResults(IReadOnlyList<Song> songs)
    {
        SearchResults = Copy<Song>(songs);
        SelectedSongIds = new List<string>();
    }

        public void SetSourceProgress(IReadOnlyList<SourceProgressItem> progress)
        {
            SourceProgress = Copy(progress);
        }

    public void AppendSearchResults(IReadOnlyList<Song> songs)
    {
        SelectedSongIdsDuringAppendCalls.Add(new List<string>(SelectedSongIds));
        if (songs != null)
        {
            for (int index = 0; index < songs.Count; index++)
            {
                Song song = songs[index];
                if (song != null)
                {
                    AppendedSongIds.Add(song.SongId);
                }
            }
        }

        AppendSearchResultsCalls.Add(songs == null ? new List<Song>() : new List<Song>(songs));
    }

    public void SetTasks(IReadOnlyList<DownloadTask> tasks)
    {
        Tasks = Copy<DownloadTask>(tasks);
    }

    public void ShowDiagnostics(DiagnosticsInfo diagnostics)
    {
        DiagnosticsShown = Copy(new[] { diagnostics });
    }

    public IReadOnlyList<string> GetSelectedSourceIds()
    {
        return new List<string>(SelectedSourceIds);
    }

    public IReadOnlyList<string> GetSelectedSongIds()
    {
        return new List<string>(SelectedSongIds);
    }

    public string GetSelectedTaskId()
    {
        return SelectedTaskId;
    }

    public DownloadTask GetSelectedDownloadTask()
    {
        return SelectedDownloadTask;
    }

    public void RaiseOpenFolderRequested()
    {
        OpenFolderRequested?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseSearchRequested()
    {
        SearchRequested?.Invoke(this, EventArgs.Empty);
    }

        public void RaiseCancelSearchRequested()
        {
            CancelSearchRequested?.Invoke(this, EventArgs.Empty);
        }

    public void RaiseAddSelectedRequested()
    {
        AddSelectedRequested?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseRefreshQueueRequested()
    {
        RefreshQueueRequested?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseCancelRequested()
    {
        CancelRequested?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseRetryRequested()
    {
        RetryRequested?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseUpstreamCheckRequested()
    {
        UpstreamCheckRequested?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseDiagnosticsRequested()
    {
        DiagnosticsRequested?.Invoke(this, EventArgs.Empty);
    }

    private static IReadOnlyList<T> Copy<T>(IReadOnlyList<T> values)
    {
        if (values == null)
        {
            return new T[0];
        }

        return new List<T>(values);
    }
}
