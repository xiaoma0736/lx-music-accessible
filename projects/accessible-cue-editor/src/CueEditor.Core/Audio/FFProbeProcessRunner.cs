using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace CueEditor.Core.Audio;

public interface IFFProbeProcessRunner
{
    string Run(string ffprobePath, string arguments);
}

public sealed class FFProbeProcessRunner : IFFProbeProcessRunner
{
    private const int TimeoutMilliseconds = 10 * 1000;
    private const string FFprobeUsageHint = "请确认 ffprobe 路径正确且程序可用。";

    public string Run(string ffprobePath, string arguments)
    {
        if (string.IsNullOrWhiteSpace(ffprobePath))
        {
            throw new ArgumentException("ffprobe 路径不能为空。", nameof(ffprobePath));
        }

        var audioFilePath = GetAudioFilePath(ffprobePath, arguments);
        var startInfo = new ProcessStartInfo
        {
            FileName = ffprobePath,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception exception)
        {
            throw new AudioMetadataException(
                audioFilePath,
                "无法启动 ffprobe。" + FFprobeUsageHint,
                exception);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        var exited = process.WaitForExit(TimeoutMilliseconds);
        if (!exited)
        {
            KillProcess(process);
            WaitAfterKill(stdoutTask, stderrTask);
            throw new AudioMetadataException(
                audioFilePath,
                "读取音频元数据超时（10 秒）。请检查音频文件位置和网络路径，或稍后重试。",
                null);
        }

        process.WaitForExit();
        var stdout = GetValue(stdoutTask);
        var stderr = GetValue(stderrTask);
        if (process.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(stderr) ? "（无详细信息）" : stderr.Trim();
            throw new AudioMetadataException(
                audioFilePath,
                "ffprobe 返回错误。请确认音频文件存在且格式受支持。详细信息：" + detail,
                null);
        }

        if (string.IsNullOrWhiteSpace(stdout))
        {
            throw new AudioMetadataException(
                audioFilePath,
                "ffprobe 没有返回音频信息。请确认音频文件存在且格式受支持。",
                null);
        }

        return stdout;
    }

    private static void KillProcess(Process process)
    {
        try
        {
            process.Kill();
            process.WaitForExit(5000);
        }
        catch (Win32Exception)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static void WaitAfterKill(Task stdoutTask, Task stderrTask)
    {
        try
        {
            Task.WaitAll(new[] { stdoutTask, stderrTask }, 5000);
        }
        catch (AggregateException)
        {
        }
    }

    private static string GetValue(Task<string> task)
    {
        try
        {
            return task.GetAwaiter().GetResult();
        }
        catch (AggregateException exception)
        {
            if (exception.InnerExceptions.Count == 1 && exception.InnerExceptions[0] is Exception single)
            {
                throw single;
            }

            throw;
        }
    }

    private static string GetAudioFilePath(string ffprobePath, string arguments)
    {
        const string inputMarker = "-i \"";
        var markerIndex = arguments.IndexOf(inputMarker, StringComparison.Ordinal);
        if (markerIndex < 0)
        {
            return ffprobePath;
        }

        var startIndex = markerIndex + inputMarker.Length;
        var endIndex = arguments.IndexOf("\"", startIndex, StringComparison.Ordinal);
        if (endIndex <= startIndex)
        {
            return ffprobePath;
        }

        return arguments.Substring(startIndex, endIndex - startIndex);
    }
}