using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CueEditor.Core.Albums;

/// <summary>How ready an album folder is for automatic batch patching.</summary>
public enum AlbumFolderReadiness
{
    Ready = 0,
    MissingCue,
    MultipleCues,
    MissingSongText,
    MultipleSongTexts
}

/// <summary>
/// One album folder: the CUE, song text and audio files found in a single
/// directory. Automatic batch patching requires exactly one CUE and one song
/// text file so that whole-track albums are matched safely.
/// </summary>
public sealed class AlbumFolderInfo
{
    public string Directory { get; }
    public IReadOnlyList<string> CueFiles { get; }
    public IReadOnlyList<string> SongTextFiles { get; }
    public IReadOnlyList<string> AudioFiles { get; }

    public AlbumFolderReadiness Readiness =>
        CueFiles.Count == 0 ? AlbumFolderReadiness.MissingCue
        : CueFiles.Count > 1 ? AlbumFolderReadiness.MultipleCues
        : SongTextFiles.Count == 0 ? AlbumFolderReadiness.MissingSongText
        : SongTextFiles.Count > 1 ? AlbumFolderReadiness.MultipleSongTexts
        : AlbumFolderReadiness.Ready;

    public AlbumFolderInfo(
        string directory,
        IReadOnlyList<string> cueFiles,
        IReadOnlyList<string> songTextFiles,
        IReadOnlyList<string> audioFiles)
    {
        Directory = directory ?? throw new ArgumentNullException(nameof(directory));
        CueFiles = cueFiles ?? throw new ArgumentNullException(nameof(cueFiles));
        SongTextFiles = songTextFiles ?? throw new ArgumentNullException(nameof(songTextFiles));
        AudioFiles = audioFiles ?? throw new ArgumentNullException(nameof(audioFiles));
    }
}

public static class AlbumFolderScanner
{
    public static readonly IReadOnlyList<string> AudioExtensions =
        new[] { ".wav", ".flac", ".mp3", ".m4a", ".aac", ".ogg", ".oga", ".ape", ".wv" };

    private static readonly HashSet<string> SongTextExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".txt", ".lrc", ".csv", ".tsv" };

    /// <summary>
    /// Scans a folder (optionally including subdirectories) and groups the
    /// recognized files by directory. Unreadable directories are skipped.
    /// </summary>
    public static IReadOnlyList<AlbumFolderInfo> Scan(string rootPath, bool includeSubDirectories)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("路径不能为空。", nameof(rootPath));
        }

        var fullRoot = Path.GetFullPath(rootPath);
        if (!Directory.Exists(fullRoot))
        {
            throw new DirectoryNotFoundException($"文件夹不存在：{fullRoot}");
        }

        var files = new List<string>();
        CollectFiles(fullRoot, includeSubDirectories, files);

        return files
            .GroupBy(Path.GetDirectoryName, StringComparer.OrdinalIgnoreCase)
            .Select(group => BuildFolderInfo(group.Key!, group))
            .OrderBy(folder => folder.Directory, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static AlbumFolderInfo BuildFolderInfo(string directory, IEnumerable<string> files)
    {
        var cueFiles = new List<string>();
        var songTextFiles = new List<string>();
        var audioFiles = new List<string>();

        foreach (var file in files)
        {
            var extension = Path.GetExtension(file);
            if (string.Equals(extension, ".cue", StringComparison.OrdinalIgnoreCase))
            {
                cueFiles.Add(file);
            }
            else if (SongTextExtensions.Contains(extension))
            {
                songTextFiles.Add(file);
            }
            else if (AudioExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                audioFiles.Add(file);
            }
        }

        SortByFileName(cueFiles);
        SortByFileName(songTextFiles);
        SortByFileName(audioFiles);
        return new AlbumFolderInfo(directory, cueFiles, songTextFiles, audioFiles);
    }

    private static void SortByFileName(List<string> files)
    {
        files.Sort((left, right) => string.Compare(
            Path.GetFileName(left),
            Path.GetFileName(right),
            StringComparison.OrdinalIgnoreCase));
    }

    private static void CollectFiles(string directory, bool recursive, List<string> files)
    {
        try
        {
            files.AddRange(Directory.EnumerateFiles(directory));
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }
        catch (IOException)
        {
            return;
        }

        if (!recursive) return;

        IEnumerable<string> subDirectories;
        try
        {
            subDirectories = Directory.EnumerateDirectories(directory);
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }
        catch (IOException)
        {
            return;
        }

        foreach (var subDirectory in subDirectories)
        {
            CollectFiles(subDirectory, true, files);
        }
    }
}
