using System;
using System.Linq;
using CueEditor.Core;
using CueEditor.Core.Audio;
using Xunit;

namespace CueEditor.Core.Tests.Audio;

public sealed class CueAudioDocumentFactoryTests
{
    [Fact]
    public void Create_emits_single_file_section_using_audio_path_and_type()
    {
        var audio = NewAudio(@"C:\music\album.flac", "FLAC");

        var document = CueAudioDocumentFactory.Create(audio);

        var files = CueDocumentEditor.GetFiles(document);
        Assert.Single(files);
        Assert.Equal(@"C:\music\album.flac", files[0].FilePath);
        Assert.Equal("FLAC", files[0].FileType);
    }

    [Fact]
    public void Create_emits_track_01_audio_with_index_01_at_zero()
    {
        var audio = NewAudio(@"C:\music\album.wav", "WAVE");

        var document = CueAudioDocumentFactory.Create(audio);

        var tracks = CueDocumentEditor.GetTracks(document);
        Assert.Single(tracks);
        Assert.Equal(1, tracks[0].TrackNumber);
        Assert.Equal("AUDIO", tracks[0].TrackType);

        var index = CueModel.GetIndex(tracks[0], 1);
        Assert.NotNull(index);
        Assert.Equal(1, index!.IndexNumber);
        Assert.Equal("00:00:00", index.Command.Arguments[1]);
    }

    [Fact]
    public void Create_sets_track_title_and_performer_when_metadata_present()
    {
        var audio = new AudioInfo(
            FilePath: @"C:\music\track.flac",
            Duration: TimeSpan.FromSeconds(200),
            Title: "歌曲标题",
            Album: "专辑名称",
            Performer: "艺术家",
            CueFileType: "FLAC",
            Source: AudioInfo.TagLibSource);

        var document = CueAudioDocumentFactory.Create(audio);
        var track = CueDocumentEditor.GetTracks(document).Single();

        Assert.Equal("歌曲标题", CueModel.GetTrackText(track, "TITLE"));
        Assert.Equal("艺术家", CueModel.GetTrackText(track, "PERFORMER"));
    }

    [Fact]
    public void Create_sets_album_title_and_performer_when_metadata_present()
    {
        var audio = new AudioInfo(
            FilePath: @"C:\music\track.flac",
            Duration: TimeSpan.FromSeconds(200),
            Title: "歌曲标题",
            Album: "专辑名称",
            Performer: "艺术家",
            CueFileType: "FLAC",
            Source: AudioInfo.TagLibSource);

        var document = CueAudioDocumentFactory.Create(audio);

        Assert.Equal("专辑名称", CueDocumentEditor.GetAlbumText(document, "TITLE"));
        Assert.Equal("艺术家", CueDocumentEditor.GetAlbumText(document, "PERFORMER"));
    }

    [Fact]
    public void Create_omits_title_and_performer_when_metadata_empty()
    {
        var audio = NewAudio(@"C:\music\track.wav", "WAVE");

        var document = CueAudioDocumentFactory.Create(audio);
        var track = CueDocumentEditor.GetTracks(document).Single();

        Assert.Null(CueModel.GetTrackText(track, "TITLE"));
        Assert.Null(CueModel.GetTrackText(track, "PERFORMER"));
        Assert.Null(CueDocumentEditor.GetAlbumText(document, "TITLE"));
        Assert.Null(CueDocumentEditor.GetAlbumText(document, "PERFORMER"));
    }

    [Fact]
    public void Create_uses_crlf_and_final_newline()
    {
        var audio = NewAudio(@"C:\music\track.wav", "WAVE");

        var document = CueAudioDocumentFactory.Create(audio);

        Assert.Equal("\r\n", document.NewLine);
        Assert.True(document.EndsWithNewLine);
    }

    [Fact]
    public void Create_writes_valid_cue_text_with_expected_structure()
    {
        var audio = new AudioInfo(
            FilePath: @"C:\music\album.flac",
            Duration: TimeSpan.FromSeconds(300),
            Title: "标题",
            Album: "专辑",
            Performer: "艺术家",
            CueFileType: "FLAC",
            Source: AudioInfo.TagLibSource);

        var document = CueAudioDocumentFactory.Create(audio);
        var text = CueWriter.Write(document);

        Assert.Contains("TITLE \"专辑\"", text, StringComparison.Ordinal);
        Assert.Contains("PERFORMER \"艺术家\"", text, StringComparison.Ordinal);
        Assert.Contains("FILE \"C:\\music\\album.flac\" FLAC", text, StringComparison.Ordinal);
        Assert.Contains("TRACK 01 AUDIO", text, StringComparison.Ordinal);
        Assert.Contains("INDEX 01 00:00:00", text, StringComparison.Ordinal);
        Assert.EndsWith("\r\n", text);
    }

    [Fact]
    public void Create_empty_metadata_still_yields_valid_draft()
    {
        var audio = NewAudio(@"C:\music\track.wav", "WAVE");

        var document = CueAudioDocumentFactory.Create(audio);
        var text = CueWriter.Write(document);

        Assert.Contains("FILE \"C:\\music\\track.wav\" WAVE", text, StringComparison.Ordinal);
        Assert.Contains("TRACK 01 AUDIO", text, StringComparison.Ordinal);
        Assert.Contains("INDEX 01 00:00:00", text, StringComparison.Ordinal);
    }

    private static AudioInfo NewAudio(string filePath, string cueFileType)
    {
        return new AudioInfo(
            FilePath: filePath,
            Duration: TimeSpan.FromSeconds(120),
            Title: string.Empty,
            Album: string.Empty,
            Performer: string.Empty,
            CueFileType: cueFileType,
            Source: AudioInfo.TagLibSource);
    }
}