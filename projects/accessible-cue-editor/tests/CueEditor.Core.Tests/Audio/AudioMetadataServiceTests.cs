using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using CueEditor.Core.Audio;
using Xunit;

namespace CueEditor.Core.Tests.Audio;

public sealed class AudioMetadataServiceTests
{
    [Fact]
    public void Read_returns_taglib_result_without_running_configured_ffprobe()
    {
        var audioPath = WritePcmWave(CreateTempPath(".wav"));
        try
        {
            var ffprobeRunner = new GuardRunner();
            var service = CreateService(
                new FFProbeAudioMetadataReader("ffprobe.exe", ffprobeRunner));

            var audioInfo = service.Read(audioPath);

            Assert.Equal(Path.GetFullPath(audioPath), audioInfo.FilePath);
            Assert.True(audioInfo.Duration > TimeSpan.Zero);
            Assert.Equal("TagLib#", audioInfo.Source);
            Assert.False(ffprobeRunner.WasCalled);
        }
        finally
        {
            File.Delete(audioPath);
        }
    }

    [Fact]
    public void Read_falls_back_to_ffprobe_when_taglib_fails()
    {
        var audioPath = WriteCorruptUnknownAudio(CreateTempPath(".audiox"));
        try
        {
            const string json =
                "{\"format\":{\"duration\":\"123.456000\",\"tags\":{\"title\":\"标题\",\"artist\":\"艺术家\",\"album\":\"专辑\"}}}";
            var runner = new StubRunner(json);
            var service = CreateService(
                new FFProbeAudioMetadataReader("ffprobe.exe", runner));

            var audioInfo = service.Read(audioPath);

            Assert.Equal("ffprobe.exe", runner.FFprobePath);
            Assert.Contains(Path.GetFullPath(audioPath), runner.Arguments, StringComparison.Ordinal);
            Assert.Equal(TimeSpan.FromSeconds(123.456), audioInfo.Duration);
            Assert.Equal("标题", audioInfo.Title);
            Assert.Equal("专辑", audioInfo.Album);
            Assert.Equal("艺术家", audioInfo.Performer);
            Assert.Equal("ffprobe", audioInfo.Source);
        }
        finally
        {
            File.Delete(audioPath);
        }
    }

    [Fact]
    public void Read_explains_optional_ffprobe_setting_when_taglib_fails_without_fallback()
    {
        var audioPath = WriteCorruptUnknownAudio(CreateTempPath(".audiox"));
        try
        {
            var service = CreateService(null);

            var exception = Assert.Throws<AudioMetadataException>(() => service.Read(audioPath));

            Assert.Equal(Path.GetFullPath(audioPath), exception.FilePath);
            Assert.Contains("TagLib#", exception.Message, StringComparison.Ordinal);
            Assert.Contains("文件 > 音频设置", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("   at ", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(audioPath);
        }
    }

    [Fact]
    public void Read_combines_high_level_reasons_when_both_readers_fail()
    {
        var audioPath = WriteCorruptUnknownAudio(CreateTempPath(".audiox"));
        try
        {
            var service = CreateService(
                new FFProbeAudioMetadataReader("ffprobe.exe", new StubRunner("{not-json")));

            var exception = Assert.Throws<AudioMetadataException>(() => service.Read(audioPath));

            Assert.Equal(Path.GetFullPath(audioPath), exception.FilePath);
            Assert.Contains("TagLib#", exception.Message, StringComparison.Ordinal);
            Assert.Contains("ffprobe", exception.Message, StringComparison.Ordinal);
            Assert.Contains("文件 > 音频设置", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("   at ", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("System.InvalidDataException", exception.Message, StringComparison.Ordinal);
            Assert.NotNull(exception.InnerException);
        }
        finally
        {
            File.Delete(audioPath);
        }
    }

    [Fact]
    public void Read_treats_whitespace_ffprobe_path_as_unconfigured()
    {
        var audioPath = WriteCorruptUnknownAudio(CreateTempPath(".audiox"));
        try
        {
            var guard = new GuardRunner();
            var service = CreateService(CreateReaderWithWhitespacePath(guard));

            var exception = Assert.Throws<AudioMetadataException>(() => service.Read(audioPath));

            Assert.Contains("文件 > 音频设置", exception.Message, StringComparison.Ordinal);
            Assert.Contains("ffprobe 回退未配置", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("也失败", exception.Message, StringComparison.Ordinal);
            Assert.False(guard.WasCalled);
        }
        finally
        {
            File.Delete(audioPath);
        }
    }

    private static AudioMetadataService CreateService(FFProbeAudioMetadataReader? ffprobeReader)
    {
        return new AudioMetadataService(new TagLibAudioMetadataReader(), ffprobeReader);
    }

    private static FFProbeAudioMetadataReader CreateReaderWithWhitespacePath(
        IFFProbeProcessRunner runner)
    {
        var readerType = typeof(FFProbeAudioMetadataReader);
        var reader = (FFProbeAudioMetadataReader)FormatterServices.GetUninitializedObject(readerType);
        readerType
            .GetField("ffprobePath", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(reader, "   ");
        readerType
            .GetField("runner", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(reader, runner);
        return reader;
    }

    private static string CreateTempPath(string extension)
    {
        return Path.ChangeExtension(
            Path.Combine(Path.GetTempPath(), "accessible-cue-editor-" + Guid.NewGuid().ToString("N")),
            extension);
    }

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

    private static string WriteCorruptUnknownAudio(string path)
    {
        File.WriteAllText(path, "this is not an audio file");
        return path;
    }

    private sealed class GuardRunner : IFFProbeProcessRunner
    {
        public bool WasCalled { get; private set; }

        public string Run(string ffprobePath, string arguments)
        {
            WasCalled = true;
            throw new InvalidOperationException("ffprobe must not run when TagLib# succeeds.");
        }
    }

    private sealed class StubRunner : IFFProbeProcessRunner
    {
        private readonly string output;

        public StubRunner(string output)
        {
            this.output = output;
        }

        public string? FFprobePath { get; private set; }

        public string? Arguments { get; private set; }

        public string Run(string ffprobePath, string arguments)
        {
            FFprobePath = ffprobePath;
            Arguments = arguments;
            return output;
        }
    }
}