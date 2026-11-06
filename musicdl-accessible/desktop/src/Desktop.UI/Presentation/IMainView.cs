using System;
using System.Collections.Generic;
using Desktop.Models;

namespace Desktop.UI.Presentation
{
    public interface IMainView
    {
        event EventHandler SearchRequested;
        event EventHandler AddSelectedRequested;
        event EventHandler RefreshQueueRequested;
        event EventHandler CancelRequested;
        event EventHandler RetryRequested;
        event EventHandler UpstreamCheckRequested;

        string Keyword { get; set; }
        string StatusText { set; }
        string ErrorText { set; }
        bool IsBusy { set; }

        void CompleteOperationWithoutFocus();
        bool QueueVisible { get; }

        void SetSources(IReadOnlyList<SourceInfo> sources);
        void SetSearchResults(IReadOnlyList<Song> songs);
        void AppendSearchResults(IReadOnlyList<Song> songs);
        void SetTasks(IReadOnlyList<DownloadTask> tasks);

        IReadOnlyList<string> GetSelectedSourceIds();
        IReadOnlyList<string> GetSelectedSongIds();
        string GetSelectedTaskId();
    }
}
