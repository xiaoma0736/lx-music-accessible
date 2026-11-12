using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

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
            throw new ArgumentException("Path cannot be empty.", nameof(path));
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
            throw new ArgumentException("Path cannot be empty.", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);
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
