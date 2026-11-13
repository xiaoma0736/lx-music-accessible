using System;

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

        CueDocumentEditor.AddTrack(
            document,
            new CueTrackEdit
            {
                TrackNumber = 1,
                TrackType = "AUDIO",
                Title = string.IsNullOrWhiteSpace(audio.Title) ? string.Empty : audio.Title,
                Performer = string.IsNullOrWhiteSpace(audio.Performer) ? string.Empty : audio.Performer,
                Songwriter = string.Empty,
                Index00 = string.Empty,
                Index01 = "00:00:00"
            },
            targetAudioFilePath: audio.FilePath);

        return document;
    }
}