using System;
using System.Collections.Generic;
using Desktop.Models;

namespace Desktop.UI.Presentation
{
    public interface IMainView
    {
        event EventHandler SearchRequested;
        event EventHandler CancelSearchRequested;
        event EventHandler AddSelectedRequested;
        event EventHandler RefreshQueueRequested;
        event EventHandler CancelRequested;
        event EventHandler RetryRequested;
        event EventHandler OpenFolderRequested;
        event EventHandler UpstreamCheckRequested;
        event EventHandler DiagnosticsRequested;

        string Keyword { get; set; }
        string StatusText { set; }
        string ErrorText { set; }
        bool IsBusy { set; }

        void CompleteOperationWithoutFocus();
        bool QueueVisible { get; }

        void SetSources(IReadOnlyList<SourceInfo> sources);
        void SetSearchResults(IReadOnlyList<Song> songs);
        void SetSourceProgress(IReadOnlyList<SourceProgressItem> progress);
        void AppendSearchResults(IReadOnlyList<Song> songs);
        void SetTasks(IReadOnlyList<DownloadTask> tasks);
        void ShowDiagnostics(DiagnosticsInfo diagnostics);

        IReadOnlyList<string> GetSelectedSourceIds();
        IReadOnlyList<string> GetSelectedSongIds();
        string GetSelectedTaskId();
        DownloadTask GetSelectedDownloadTask();
    }

    public sealed class SourceProgressItem
    {
        public string SourceId { get; set; } = "";

        public string DisplayName { get; set; } = "";

        public string Status { get; set; } = "";

        public int ResultCount { get; set; }

        public string Description { get; set; } = "";
    }
}
