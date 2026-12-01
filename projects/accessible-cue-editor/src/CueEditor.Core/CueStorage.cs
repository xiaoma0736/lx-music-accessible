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
                    + $"程序位置：{AppContext.BaseDirectory}。"
                    + "常见原因：目标文件被设为只读；目标目录禁止新建文件；或未签名程序被杀毒软件拦截。"
                    + "网盘同步客户端（如 115、百度网盘）也可能临时占用文件。"
                    + "请先确认 CUE 及同名 .bak 文件没有只读属性；如仍失败，请把本程序完整复制到常规目录"
                    + "（如 C:\\Tools\\CueEditor）后从那里运行，或在火绒等安全软件中把 CueEditor.exe 加入信任区。"
                    + "管理员身份只有在权限确实不足时才有帮助，不能替代安全软件信任设置。",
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
        try
        {
            SaveAtomically(document, fullPath, encoding, createBackup);
        }
        catch (UnauthorizedAccessException)
        {
            // 某些安全软件、网盘客户端或最小权限目录只拦截“新建 .tmp 文件”，
            // 但仍允许修改已存在的 CUE。先保留原子替换；被拒绝时才降低为
            // 直接覆盖，并尽可能先更新现有 .bak。
            SaveDirectly(document, fullPath, encoding, createBackup);
        }
    }

    private static void SaveAtomically(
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
            var outputBytes = Encode(document, encoding);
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

    private static void SaveDirectly(
        CueDocument document,
        string fullPath,
        CueEncodingInfo encoding,
        bool createBackup)
    {
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory)) directory = Directory.GetCurrentDirectory();

        Directory.CreateDirectory(directory);
        var outputBytes = Encode(document, encoding);
        var oldBytes = File.Exists(fullPath) ? File.ReadAllBytes(fullPath) : null;
        var backupPath = fullPath + ".bak";

        if (createBackup && oldBytes != null)
        {
            // 这里不允许先删除旧备份：目录可能只允许改写已有文件而不允许新建。
            File.WriteAllBytes(backupPath, oldBytes);
        }

        try
        {
            File.WriteAllBytes(fullPath, outputBytes);
        }
        catch
        {
            // 直接写入可能在截断后失败。若备份成功，至少把原内容恢复回来。
            if (oldBytes != null)
            {
                try
                {
                    File.WriteAllBytes(fullPath, oldBytes);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            throw;
        }

        document.SourcePath = fullPath;
        document.SourceEncodingName = encoding.Name;
    }

    private static byte[] Encode(CueDocument document, CueEncodingInfo encoding)
    {
        var text = CueWriter.Write(document);
        var contentBytes = encoding.Encoding.GetBytes(text);
        var preamble = encoding.Encoding.GetPreamble();
        return preamble.Length == 0
            ? contentBytes
            : preamble.Concat(contentBytes).ToArray();
    }
}
