using System;
using System.IO;
using System.Globalization;
using CueEditor.Core.Audio;
using Xunit;

namespace CueEditor.Core.Tests.Audio;

public sealed class FFProbeAudioMetadataReaderTests
{
    [Fact]
    public void Read_returns_ffprobe_duration_and_metadata_fields()
    {
        const string json = "{\"format\":{\"duration\":\"123.456000\",\"tags\":{\"title\":\"标题\",\"artist\":\"艺术家\",\"album\":\"专辑\"}}}";
        var runner = new StubRunner(json);
        var reader = new FFProbeAudioMetadataReader("ffprobe.exe", runner);

        var audioPath = Path.Combine(Path.GetTempPath(), "accessible-cue-editor-" + Guid.NewGuid().ToString("N") + ".wav");
        var audioInfo = reader.Read(audioPath);

        Assert.Equal("ffprobe.exe", runner.FFprobePath);
        Assert.Equal(
            "-v error -print_format json -show_format -i \"" + Path.GetFullPath(audioPath) + "\"",
            runner.Arguments);
        Assert.Equal(Path.GetFullPath(audioPath), audioInfo.FilePath);
        Assert.Equal(TimeSpan.FromSeconds(123.456), audioInfo.Duration);
        Assert.Equal("标题", audioInfo.Title);
        Assert.Equal("专辑", audioInfo.Album);
        Assert.Equal("艺术家", audioInfo.Performer);
        Assert.Equal("WAVE", audioInfo.CueFileType);
        Assert.Equal("ffprobe", audioInfo.Source);
    }

    [Fact]
    public void Read_defaults_missing_duration_and_metadata_to_empty_values()
    {
        const string json = "{\"format\":{\"tags\":{\"composer\":\"作曲家\"}}}";
        var runner = new StubRunner(json);
        var reader = new FFProbeAudioMetadataReader("ffprobe.exe", runner);

        var audioPath = Path.Combine(Path.GetTempPath(), "song.mp3");
        var audioInfo = reader.Read(audioPath);

        Assert.Equal(TimeSpan.Zero, audioInfo.Duration);
        Assert.Equal(string.Empty, audioInfo.Title);
        Assert.Equal(string.Empty, audioInfo.Album);
        Assert.Equal(string.Empty, audioInfo.Performer);
        Assert.Equal("MP3", audioInfo.CueFileType);
        Assert.Equal("ffprobe", audioInfo.Source);
    }

    [Fact]
    public void Read_wraps_malformed_duration_failure()
    {
        const string json = "{\"format\":{\"duration\":\"not-a-duration\"}}";
        var runner = new StubRunner(json);
        var reader = new FFProbeAudioMetadataReader("ffprobe.exe", runner);

        var audioPath = Path.Combine(Path.GetTempPath(), "song.flac");
        var exception = Assert.Throws<AudioMetadataException>(() => reader.Read(audioPath));

        Assert.Equal(Path.GetFullPath(audioPath), exception.FilePath);
        Assert.Contains("音频时长无效", exception.Message, StringComparison.Ordinal);
        Assert.Contains("TagLib#", exception.Message, StringComparison.Ordinal);
        Assert.NotNull(exception.InnerException);
    }

    [Fact]
    public void Read_wraps_empty_ffprobe_output_failure()
    {
        var runner = new StubRunner("   ");
        var reader = new FFProbeAudioMetadataReader("ffprobe.exe", runner);

        var audioPath = Path.Combine(Path.GetTempPath(), "song.wav");
        var exception = Assert.Throws<AudioMetadataException>(() => reader.Read(audioPath));

        Assert.Equal(Path.GetFullPath(audioPath), exception.FilePath);
        Assert.Contains("没有返回音频信息", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_wraps_invalid_json_failure()
    {
        var runner = new StubRunner("{not-json");
        var reader = new FFProbeAudioMetadataReader("ffprobe.exe", runner);

        var audioPath = Path.Combine(Path.GetTempPath(), "song.wav");
        var exception = Assert.Throws<AudioMetadataException>(() => reader.Read(audioPath));

        Assert.Equal(Path.GetFullPath(audioPath), exception.FilePath);
        Assert.Contains("无法解析 ffprobe 返回的数据", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_preserves_runner_nonzero_exit_failure()
    {
        var audioPath = Path.Combine(Path.GetTempPath(), "song.wav");
        var runner = new FailingRunner(
            new AudioMetadataException(Path.GetFullPath(audioPath), "ffprobe 返回错误。请确认音频文件存在且格式受支持。", null));
        var reader = new FFProbeAudioMetadataReader("ffprobe.exe", runner);

        var exception = Assert.Throws<AudioMetadataException>(() => reader.Read(audioPath));

        Assert.Equal(Path.GetFullPath(audioPath), exception.FilePath);
        Assert.Contains("ffprobe 返回错误", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_wraps_runner_timeout_failure()
    {
        var audioPath = Path.Combine(Path.GetTempPath(), "song.wav");
        var runner = new FailingRunner(new TimeoutException("test timeout"));
        var reader = new FFProbeAudioMetadataReader("ffprobe.exe", runner);

        var exception = Assert.Throws<AudioMetadataException>(() => reader.Read(audioPath));

        Assert.Equal(Path.GetFullPath(audioPath), exception.FilePath);
        Assert.Contains("读取音频元数据超时", exception.Message, StringComparison.Ordinal);
        Assert.NotNull(exception.InnerException);
    }

    [Fact]
    public void ProcessRunner_returns_decoded_utf8_stdout()
    {
        var commandPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var runner = new FFProbeProcessRunner();

        var output = runner.Run(commandPath, "/c echo ffprobe-output");

        Assert.Contains("ffprobe-output", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ProcessRunner_wraps_nonzero_exit_failure()
    {
        var commandPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var runner = new FFProbeProcessRunner();

        var exception = Assert.Throws<AudioMetadataException>(() => runner.Run(commandPath, "/c exit 42"));

        Assert.Contains("ffprobe 返回错误", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ProcessRunner_wraps_missing_executable_failure()
    {
        var runner = new FFProbeProcessRunner();
        var missingPath = Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N") + ".exe");

        var exception = Assert.Throws<AudioMetadataException>(() => runner.Run(missingPath, "-version"));

        Assert.Contains("无法启动 ffprobe", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ProcessRunner_kills_process_after_ten_second_timeout()
    {
        var commandPath = Path.Combine(Environment.SystemDirectory, "ping.exe");
        var runner = new FFProbeProcessRunner();

        var exception = Assert.Throws<AudioMetadataException>(() => runner.Run(commandPath, "-n 31 127.0.0.1"));

        Assert.Contains("读取音频元数据超时", exception.Message, StringComparison.Ordinal);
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

    private sealed class FailingRunner : IFFProbeProcessRunner
    {
        private readonly Exception exception;

        public FailingRunner(Exception exception)
        {
            this.exception = exception;
        }

        public string Run(string ffprobePath, string arguments)
        {
            throw exception;
        }
    }
}