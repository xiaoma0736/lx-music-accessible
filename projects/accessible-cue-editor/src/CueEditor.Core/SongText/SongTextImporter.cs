using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CueEditor.Core.SongText;

public enum SongTextImportMode
{
    /// <summary>Update existing tracks in place; extra entries become new tracks.</summary>
    PatchTracks = 0,

    /// <summary>Remove all existing tracks and recreate the track list.</summary>
    ReplaceTracks = 1,

    /// <summary>
    /// Dialog-only value: the importer rejects it; callers must build the
    /// fresh document with <see cref="SongTextImporter.CreateDraft"/>.
    /// </summary>
    NewDraft = 2
}

/// <summary>
/// Applies parsed song entries to a CUE document. All operations either
/// complete or throw before mutating the document, so a failed import never
/// leaves a half-applied change behind.
/// </summary>
public static class SongTextImporter
{
    public const int MaxTrackNumber = 99;

    public static void Import(
        CueDocument document,
        IReadOnlyList<SongTextEntry> entries,
        SongTextImportMode mode,
        string? audioFilePath = null)
    {
        if (document == null) throw new ArgumentNullException(nameof(document));
        if (entries == null) throw new ArgumentNullException(nameof(entries));
        if (mode is not (SongTextImportMode.PatchTracks or SongTextImportMode.ReplaceTracks))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        if (mode == SongTextImportMode.PatchTracks)
        {
            PatchTracks(document, entries, audioFilePath);
        }
        else
        {
            ReplaceTracks(document, entries, audioFilePath);
        }
    }

    /// <summary>Builds a fresh single-FILE draft document from song entries.</summary>
    public static CueDocument CreateDraft(IReadOnlyList<SongTextEntry> entries, string audioFilePath)
    {
        if (entries == null) throw new ArgumentNullException(nameof(entries));
        if (string.IsNullOrWhiteSpace(audioFilePath))
        {
            throw new ArgumentException("生成新 CUE 草稿时必须提供音频文件路径。", nameof(audioFilePath));
        }

        if (entries.Count == 0)
        {
            throw new ArgumentException("歌曲说明不包含任何条目，无法生成 CUE 草稿。", nameof(entries));
        }

        EnsureCapacity(entries.Count, 1, "生成新 CUE 草稿");

        var document = new CueDocument
        {
            NewLine = "\r\n",
            EndsWithNewLine = true
        };
        AppendEntries(document, entries, audioFilePath);
        return document;
    }

    private static void PatchTracks(
        CueDocument document,
        IReadOnlyList<SongTextEntry> entries,
        string? audioFilePath)
    {
        var tracks = CueDocumentEditor.GetTracks(document);
        var overflow = Math.Max(0, entries.Count - tracks.Count);
        if (overflow > 0)
        {
            var nextNumber = tracks.Count == 0
                ? 1
                : tracks.Max(track => track.TrackNumber) + 1;
            EnsureCapacity(overflow, nextNumber, "追加曲目");
        }

        var patchCount = Math.Min(entries.Count, tracks.Count);
        for (var index = 0; index < patchCount; index++)
        {
            var entry = entries[index];
            var edit = CueDocumentEditor.GetTrackEdit(document, index);
            if (!string.IsNullOrWhiteSpace(entry.Title)) edit.Title = entry.Title;
            if (!string.IsNullOrWhiteSpace(entry.Performer)) edit.Performer = entry.Performer;
            if (entry.StartTime != null) edit.Index01 = entry.StartTime;
            CueDocumentEditor.UpdateTrack(document, index, edit);
        }

        if (entries.Count > patchCount)
        {
            AppendEntries(document, entries.Skip(patchCount).ToList(), audioFilePath);
        }
    }

    private static void ReplaceTracks(
        CueDocument document,
        IReadOnlyList<SongTextEntry> entries,
        string? audioFilePath)
    {
        if (entries.Count > MaxTrackNumber)
        {
            throw new InvalidOperationException(
                $"替换曲目需要 {entries.Count} 个曲目编号，超出上限 {MaxTrackNumber}。导入已取消，文档未修改。");
        }

        while (CueDocumentEditor.GetTracks(document).Count > 0)
        {
            CueDocumentEditor.DeleteTrack(document, 0);
        }

        AppendEntries(document, entries, audioFilePath);
    }

    private static void AppendEntries(
        CueDocument document,
        IReadOnlyList<SongTextEntry> entries,
        string? audioFilePath)
    {
        if (entries.Count == 0) return;

        var tracks = CueDocumentEditor.GetTracks(document);
        var nextNumber = tracks.Count == 0
            ? 1
            : tracks.Max(track => track.TrackNumber) + 1;
        EnsureCapacity(entries.Count, nextNumber, "追加曲目");

        foreach (var entry in entries)
        {
            CueDocumentEditor.AddTrack(document, new CueTrackEdit
            {
                TrackNumber = nextNumber,
                TrackType = "AUDIO",
                Title = entry.Title,
                Performer = entry.Performer,
                Songwriter = string.Empty,
                Index00 = string.Empty,
                Index01 = entry.StartTime ?? "00:00:00"
            }, audioFilePath);
            nextNumber++;
        }
    }

    private static void EnsureCapacity(int count, int startNumber, string actionName)
    {
        var lastNumber = startNumber + count - 1;
        if (lastNumber > MaxTrackNumber)
        {
            throw new InvalidOperationException(
                $"{actionName}将使用曲目编号 {startNumber} 到 {lastNumber}，超出上限 {MaxTrackNumber}。导入已取消，文档未修改。");
        }
    }
}
