using System;
using System.IO;
using System.Text;
using CueEditor.Core.Audio;
using Xunit;

namespace CueEditor.Core.Tests.Audio;

public sealed class TagLibAudioMetadataReaderTests
{
    private static string WritePcmWave(string path)
    {
        const int sampleRate = 8000;
        const short channelCount = 1;
        const short bitsPerSample = 16;
        const int sampleCount = 64;
        const int dataByteCount = sampleCount * channelCount * bitsPerSample / 8;

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);

        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataByteCount);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channelCount);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channelCount * bitsPerSample / 8);
        writer.Write((short)(channelCount * bitsPerSample / 8));
        writer.Write(bitsPerSample);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataByteCount);

        for (var sample = 0; sample < sampleCount; sample++)
        {
            writer.Write((short)(sample % 2 == 0 ? 512 : -512));
        }

        return path;
    }

    [Fact]
    public void Read_returns_pcm_wave_duration_and_metadata_fields()
    {
        var audioPath = WritePcmWave(Path.Combine(Path.GetTempPath(), "accessible-cue-editor-" + Guid.NewGuid().ToString("N") + ".wav"));
        try
        {
            var reader = new TagLibAudioMetadataReader();

            var audioInfo = reader.Read(audioPath);

            Assert.Equal(Path.GetFullPath(audioPath), audioInfo.FilePath);
            Assert.True(audioInfo.Duration > TimeSpan.Zero);
            Assert.Equal("TagLib#", audioInfo.Source);
            Assert.Equal("WAVE", audioInfo.CueFileType);
            Assert.Equal(string.Empty, audioInfo.Title);
            Assert.Equal(string.Empty, audioInfo.Album);
            Assert.Equal(string.Empty, audioInfo.Performer);
        }
        finally
        {
            File.Delete(audioPath);
        }
    }

    [Theory]
    [InlineData(".wav", "WAVE")]
    [InlineData(".flac", "FLAC")]
    [InlineData(".mp3", "MP3")]
    [InlineData(".aiff", "AIFF")]
    [InlineData(".aif", "AIFF")]
    [InlineData(".m4a", "M4A")]
    public void GetCueFileType_maps_supported_audio_extension(string extension, string expected)
    {
        var audioPath = Path.ChangeExtension(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), extension);

        Assert.Equal(expected, AudioInfo.GetCueFileType(audioPath));
    }

    [Fact]
    public void GetCueFileType_uses_uppercase_extension_without_dot()
    {
        Assert.Equal("OPUS", AudioInfo.GetCueFileType(Path.Combine(Path.GetTempPath(), "song.OPUS")));
    }

    [Fact]
    public void Read_wraps_corrupt_audio_file_failure()
    {
        var corruptPath = Path.Combine(Path.GetTempPath(), "accessible-cue-editor-" + Guid.NewGuid().ToString("N") + ".wav");
        File.WriteAllText(corruptPath, "this is not an audio file");
        try
        {
            var reader = new TagLibAudioMetadataReader();

            var exception = Assert.Throws<AudioMetadataException>(() => reader.Read(corruptPath));

            Assert.Equal(Path.GetFullPath(corruptPath), exception.FilePath);
            Assert.Contains(corruptPath, exception.Message, StringComparison.Ordinal);
            Assert.Contains("无法读取音频元数据", exception.Message, StringComparison.Ordinal);
            Assert.NotNull(exception.InnerException);
        }
        finally
        {
            File.Delete(corruptPath);
        }
    }
}
