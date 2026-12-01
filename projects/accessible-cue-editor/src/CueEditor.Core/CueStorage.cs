using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace CueEditor.Core;

public sealed class CueLoadResult
{
    public CueDocument Document { get; }
    public CueEncodingInfo SourceEncoding { get; }
    public IReadOnlyList<CueIssue> Issues => Document.Issues;
    public bool HasErrors => Issues.Any(issue => issue.Severity == CueIssueSeverity.Error);

    internal CueLoadResult(CueDocument document, CueEncodingInfo sourceEncoding)
    {
        Document = document;
        SourceEncoding = sourceEncoding;
    }
}

public static class CueStorage
{
    public static CueEncodingInfo NewDocumentEncoding => CueEncodingInfo.Utf8WithBom;

    public static CueLoadResult Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("路径不能为空。", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);
        var bytes = File.ReadAllBytes(fullPath);
        var encoding = CueTextEncoding.Detect(bytes);
        var contentBytes = CueTextEncoding.GetBytesWithoutBom(bytes, encoding);
        var text = encoding.Encoding.GetString(contentBytes);
        var parsed = CueParser.ParseText(text);

        parsed.Document.SourcePath = fullPath;
        parsed.Document.SourceEncodingName = encoding.Name;
        return new CueLoadResult(parsed.Document, encoding);
    }

    public static void Save(
        CueDocument document,
        string path,
        CueEncodingInfo encoding,
        bool createBackup = true)
    {
        if (document == null) throw new ArgumentNullException(nameof(document));
        if (encoding == null) throw new ArgumentNullException(nameof(encoding));
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("路径不能为空。", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);

        // 网盘同步客户端（115、百度网盘等）和杀毒软件会短暂锁定新出现的
        // 文件，导致原子替换瞬时失败；自动重试两次后再报告。
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                SaveToDisk(document, fullPath, encoding, createBackup);
                return;
            }
            catch (UnauthorizedAccessException) when (attempt < maxAttempts)
            {
                Thread.Sleep(500 * attempt);
            }
            catch (IOException) when (attempt < maxAttempts)
            {
                Thread.Sleep(500 * attempt);
            }
            catch (UnauthorizedAccessException error)
            {
                throw new UnauthorizedAccessException(
                    $"对“{fullPath}”没有写入权限（{error.Message}）。"
                    + "常见原因：文件被设为只读，或被杀毒软件、网盘同步客户端（如 115、百度网盘）临时占用；"
                    + "程序本身若位于被安全软件标记为不可信的目录（如开发工作区），写入其他文件夹也会被拦截。"
                    + "请把本程序移动到常规目录（如 C:\\Tools\\CueEditor）后重新运行，"
                    + "或在安全软件（如火绒）中把 CueEditor.exe 加入信任区。",
                    error);
            }
        }
    }

    private static void SaveToDisk(
        CueDocument document,
        string fullPath,
        CueEncodingInfo encoding,
        bool createBackup)
    {
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory)) directory = Directory.GetCurrentDirectory();

        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(
            directory,
            Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        var backupPath = fullPath + ".bak";
        var wroteTemporaryFile = false;

        try
        {
            var text = CueWriter.Write(document);
            var contentBytes = encoding.Encoding.GetBytes(text);
            var preamble = encoding.Encoding.GetPreamble();
            var outputBytes = preamble.Length == 0
                ? contentBytes
                : preamble.Concat(contentBytes).ToArray();
            File.WriteAllBytes(temporaryPath, outputBytes);
            wroteTemporaryFile = true;

            if (File.Exists(fullPath))
            {
                if (createBackup)
                {
                    if (File.Exists(backupPath)) File.Delete(backupPath);
                    File.Replace(temporaryPath, fullPath, backupPath, true);
                }
                else
                {
                    File.Replace(temporaryPath, fullPath, null);
                    if (File.Exists(backupPath))
                    {
                        try
                        {
                            File.Delete(backupPath);
                        }
                        catch (IOException)
                        {
                            // The replacement is committed; cleanup is best effort.
                        }
                        catch (UnauthorizedAccessException)
                        {
                            // The replacement is committed; cleanup is best effort.
                        }
                    }
                }
            }
            else
            {
                File.Move(temporaryPath, fullPath);
                wroteTemporaryFile = false;
            }

            document.SourcePath = fullPath;
            document.SourceEncodingName = encoding.Name;
        }
        finally
        {
            if (wroteTemporaryFile && File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
