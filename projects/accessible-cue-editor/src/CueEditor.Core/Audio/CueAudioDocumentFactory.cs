using System;
using System.Globalization;

namespace CueEditor.Core.Audio;

/// <summary>
/// Produces an editable <see cref="CueDocument"/> draft from parsed audio
/// metadata. The draft contains one FILE section with a single TRACK 01 AUDIO
/// starting at INDEX 01 00:00:00, plus optional album/track TITLE and
/// PERFORMER commands when the metadata is non-empty.
/// </summary>
public static class CueAudioDocumentFactory
{
    public static CueDocument Create(AudioInfo audio)
    {
        if (audio is null)
        {
            throw new ArgumentNullException(nameof(audio));
        }

        var document = new CueDocument
        {
            NewLine = "\r\n",
            EndsWithNewLine = true
        };

        if (!string.IsNullOrWhiteSpace(audio.Album))
        {
            CueDocumentEditor.SetAlbumText(document, "TITLE", audio.Album);
        }

        if (!string.IsNullOrWhiteSpace(audio.Performer))
        {
            CueDocumentEditor.SetAlbumText(document, "PERFORMER", audio.Performer);
        }

        var file = CreateFile(document, audio);
        var track = CreateTrack(document, audio);

        if (!string.IsNullOrWhiteSpace(audio.Title))
        {
            CueModel.SetTrackText(track, "TITLE", audio.Title);
        }

        if (!string.IsNullOrWhiteSpace(audio.Performer))
        {
            CueModel.SetTrackText(track, "PERFORMER", audio.Performer);
        }

        SetIndex(track, 1, "00:00:00");
        file.Tracks.Add(track);

        return document;
    }

    private static CueFileNode CreateFile(CueDocument document, AudioInfo audio)
    {
        var command = new CueCommandNode(
            0,
            string.Empty,
            "FILE",
            new[] { audio.FilePath, audio.CueFileType },
            true)
        {
            LineEnding = document.NewLine
        };
        var file = new CueFileNode(command)
        {
            IsSynthetic = false,
            LineEnding = document.NewLine
        };
        document.Files.Add(file);
        return file;
    }

    private static CueTrackNode CreateTrack(CueDocument document, AudioInfo audio)
    {
        var command = new CueCommandNode(
            0,
            string.Empty,
            "TRACK",
            new[]
            {
                (1).ToString("00", CultureInfo.InvariantCulture),
                "AUDIO"
            },
            true);
        return new CueTrackNode(command)
        {
            LineEnding = document.NewLine
        };
    }

    private static void SetIndex(CueTrackNode track, int indexNumber, string time)
    {
        var index = new CueIndexNode(new CueCommandNode(
            track.Command.LineNumber,
            string.Empty,
            "INDEX",
            new[]
            {
                indexNumber.ToString("00", CultureInfo.InvariantCulture),
                time
            },
            true))
        {
            LineEnding = track.LineEnding
        };
        track.Entries.Add(index);
    }
}