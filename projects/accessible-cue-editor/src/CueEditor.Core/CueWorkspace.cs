using System;
using System.Collections.Generic;
using System.Linq;
using CueEditor.Core.Audio;
using CueEditor.Core.Repairs;

namespace CueEditor.Core;

public sealed class CueWorkspace
{
    private readonly CueDocument document;
    private readonly IReadOnlyList<CueIssue> parserIssues;
    private readonly List<CueIssue> issues = new();
    private readonly List<CueTrackRow> trackRows = new();
    private string filePath = string.Empty;
    private CueEncodingInfo encoding;
    private string albumTitle = string.Empty;
    private string albumPerformer = string.Empty;
    private AudioInfo? audioInfo;

    private CueWorkspace(CueDocument document, CueEncodingInfo encoding)
    {
        this.document = document ?? throw new ArgumentNullException(nameof(document));
        this.encoding = encoding ?? throw new ArgumentNullException(nameof(encoding));
        filePath = document.SourcePath;
        parserIssues = document.Issues.ToArray();
        Refresh();
    }

    public CueDocument Document => document;
    public string FilePath => filePath;
    public CueEncodingInfo Encoding => encoding;
    public bool CreateBackup { get; set; } = true;
    public bool IsDirty { get; private set; }
    public IReadOnlyList<CueIssue> Issues => issues;
    public IReadOnlyList<CueTrackRow> TrackRows => trackRows;
    public string AlbumTitle => albumTitle;
    public string AlbumPerformer => albumPerformer;
    public AudioInfo? AudioInfo => audioInfo;

    public static CueWorkspace Load(string path)
    {
        var result = CueStorage.Load(path);
        return new CueWorkspace(result.Document, result.SourceEncoding);
    }

    public static CueWorkspace NewDocument()
    {
        var document = new CueDocument
        {
            NewLine = "\r\n",
            EndsWithNewLine = true
        };

        return new CueWorkspace(document, CueStorage.NewDocumentEncoding);
    }

    public static CueWorkspace FromAudio(AudioInfo audio)
    {
        if (audio is null)
        {
            throw new ArgumentNullException(nameof(audio));
        }

        var document = CueAudioDocumentFactory.Create(audio);
        var workspace = new CueWorkspace(document, CueStorage.NewDocumentEncoding)
        {
            audioInfo = audio,
            IsDirty = true
        };
        workspace.Refresh();
        return workspace;
    }

    /// <summary>
    /// Adopts an already built CUE document (for example a song text draft)
    /// as a new untitled workspace marked as dirty.
    /// </summary>
    public static CueWorkspace FromDraft(CueDocument draft)
    {
        if (draft == null)
        {
            throw new ArgumentNullException(nameof(draft));
        }

        var workspace = new CueWorkspace(draft, CueStorage.NewDocumentEncoding)
        {
            IsDirty = true
        };
        workspace.Refresh();
        return workspace;
    }

    /// <summary>
    /// Attaches audio metadata to the current workspace so duration display
    /// and INDEX duration validation apply. The document itself is unchanged.
    /// </summary>
    public void AttachAudio(AudioInfo audio)
    {
        if (audio == null)
        {
            throw new ArgumentNullException(nameof(audio));
        }

        audioInfo = audio;
        Refresh();
    }

    public void Refresh()
    {
        var validationIssues = CueValidator.Validate(document, filePath);
        var relevantParserIssues = parserIssues
            .Where(issue => issue.Severity != CueIssueSeverity.Information)
            .Where(IsParserIssueStillRelevant);

        issues.Clear();
        issues.AddRange(validationIssues);
        issues.AddRange(relevantParserIssues);

        if (audioInfo != null)
        {
            issues.AddRange(CueAudioValidator.Validate(document, audioInfo));
        }

        trackRows.Clear();
        var tracks = CueDocumentEditor.GetTracks(document);
        for (var index = 0; index < tracks.Count; index++)
        {
            trackRows.Add(CueDocumentEditor.GetTrackRow(document, index));
        }

        albumTitle = CueDocumentEditor.GetAlbumText(document, "TITLE") ?? string.Empty;
        albumPerformer = CueDocumentEditor.GetAlbumText(document, "PERFORMER") ?? string.Empty;
    }

    public void Save()
    {
        CueStorage.Save(document, filePath, encoding, CreateBackup);
        AdoptStorageMetadata(encoding);
    }

    public void SaveAs(string path, CueEncodingInfo encoding, bool createBackup)
    {
        CueStorage.Save(document, path, encoding, createBackup);
        AdoptStorageMetadata(encoding);
    }

    public void SetAlbumInfo(string title, string performer)
    {
        CueDocumentEditor.SetAlbumText(document, "TITLE", title);
        CueDocumentEditor.SetAlbumText(document, "PERFORMER", performer);
        MarkDirty();
    }

    public void UpdateTrack(int trackIndex, CueTrackEdit edit)
    {
        CueDocumentEditor.UpdateTrack(document, trackIndex, edit);
        MarkDirty();
    }

    public void AddTrack(CueTrackEdit edit, string? targetAudioFilePath = null)
    {
        CueDocumentEditor.AddTrack(document, edit, targetAudioFilePath);
        MarkDirty();
    }

    public void DeleteTrack(int trackIndex)
    {
        CueDocumentEditor.DeleteTrack(document, trackIndex);
        MarkDirty();
    }

    public void MoveTrack(int trackIndex, int offset)
    {
        CueDocumentEditor.MoveTrack(document, trackIndex, offset);
        MarkDirty();
    }

    /// <summary>Applies confirmed repair proposals and marks the workspace dirty.</summary>
    public void ApplyRepairs(IReadOnlyList<CueRepairProposal> proposals)
    {
        CueRepairService.Apply(document, proposals);
        MarkDirty();
    }
    /// <summary>Applies song text entries to the current document.</summary>
    public void ImportSongText(
        IReadOnlyList<SongText.SongTextEntry> entries,
        SongText.SongTextImportMode mode,
        string? audioFilePath = null)
    {
        SongText.SongTextImporter.Import(document, entries, mode, audioFilePath);
        MarkDirty();
    }

    private void AdoptStorageMetadata(CueEncodingInfo adoptedEncoding)
    {
        filePath = document.SourcePath;
        encoding = adoptedEncoding ?? throw new ArgumentNullException(nameof(adoptedEncoding));
        IsDirty = false;
        Refresh();
    }

    private void MarkDirty()
    {
        IsDirty = true;
        Refresh();
    }

    private bool IsParserIssueStillRelevant(CueIssue issue)
    {
        return issue.Code switch
        {
            "CUE001" => document.Files.Any(file => file.IsSynthetic),
            "CUE002" => ContainsCommandIssue(
                issue.LineNumber,
                "TRACK",
                node =>
                {
                    var track = node as CueTrackNode;
                    return track == null
                        || track.Command.Arguments.Count != 2
                        || track.TrackNumber <= 0;
                }),
            "CUE003" => ContainsCommandIssue(
                issue.LineNumber,
                "INDEX",
                node =>
                {
                    var index = node as CueIndexNode;
                    return index == null
                        || index.Command.Arguments.Count != 2
                        || index.IndexNumber < 0
                        || !index.HasValidTime;
                }),
            "CUE004" => ContainsCommandIssue(
                issue.LineNumber,
                null,
                node => node is CueCommandNode command && !command.IsKnown),
            _ => true
        };
    }

    private bool ContainsCommandIssue(
        int lineNumber,
        string? commandName,
        Func<CueNode, bool> isInvalid)
    {
        return CueModel.EnumerateNodes(document).Any(node =>
            node.LineNumber == lineNumber
            && isInvalid(node)
            && MatchesCommand(node, commandName));
    }

    private static bool MatchesCommand(CueNode node, string? commandName)
    {
        if (commandName == null) return true;

        return node switch
        {
            CueTrackNode track => string.Equals(
                track.Command.Command,
                commandName,
                StringComparison.OrdinalIgnoreCase),
            CueCommandNode command => string.Equals(
                command.Command,
                commandName,
                StringComparison.OrdinalIgnoreCase),
            CueIndexNode index => string.Equals(
                index.Command.Command,
                commandName,
                StringComparison.OrdinalIgnoreCase),
            CueFileNode file => string.Equals(
                file.Command.Command,
                commandName,
                StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}