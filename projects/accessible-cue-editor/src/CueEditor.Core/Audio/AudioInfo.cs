using System;
using System.IO;

namespace CueEditor.Core.Audio;

public sealed record AudioInfo(
    string FilePath,
    TimeSpan Duration,
    string Title,
    string Album,
    string Performer,
    string CueFileType,
    string Source)
{
    public const string TagLibSource = "TagLib#";

    public static string GetCueFileType(string filePath)
    {
        var extension = Path.GetExtension(filePath);

        if (string.IsNullOrEmpty(extension))
        {
            return string.Empty;
        }

        return extension.ToUpperInvariant() switch
        {
            ".WAV" => "WAVE",
            ".FLAC" => "FLAC",
            ".MP3" => "MP3",
            ".AIFF" or ".AIF" => "AIFF",
            _ => extension.Substring(1).ToUpperInvariant()
        };
    }
}

public sealed class AudioMetadataException : Exception
{
    public AudioMetadataException(string filePath, string message, Exception? innerException)
        : base(message, innerException)
    {
        FilePath = filePath;
    }

    public string FilePath { get; }
}
