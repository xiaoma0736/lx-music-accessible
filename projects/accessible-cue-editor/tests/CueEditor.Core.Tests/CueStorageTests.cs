using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueStorageTests
{
    private const string ValidCue = "TITLE 专辑\r\n"
        + "FILE \"album.flac\" WAVE\r\n"
        + "  TRACK 01 AUDIO\r\n"
        + "    TITLE First\r\n"
        + "    INDEX 01 00:00:00\r\n"
        + "  TRACK 02 AUDIO\r\n"
        + "    TITLE Second\r\n"
        + "    INDEX 01 00:02:00\r\n";

    [Fact]
    public void Load_detects_gb18030_and_parses_chinese_title()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
        try
        {
            File.WriteAllBytes(
                path,
                Encoding.GetEncoding("GB18030").GetBytes(@"FILE ""专辑.flac"" FLAC
TRACK 01 AUDIO
TITLE 中文歌名
INDEX 01 00:00:00
"));

            var loaded = CueStorage.Load(path);
            var track = loaded.Document.Files[0].Tracks[0];

            Assert.False(loaded.HasErrors);
            Assert.Equal("GB18030", loaded.SourceEncoding.Name);
            Assert.Equal("中文歌名", CueModel.GetTrackText(track, "TITLE"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Save_preserves_source_encoding_by_default()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
        try
        {
            File.WriteAllBytes(
                path,
                Encoding.GetEncoding("GB18030").GetBytes(@"TITLE 中文专辑
FILE ""专辑.flac"" FLAC
TRACK 01 AUDIO
TITLE 中文歌名
INDEX 01 00:00:00
"));

            var loaded = CueStorage.Load(path);
            CueStorage.Save(loaded.Document, path, loaded.SourceEncoding, true);
            var bytes = File.ReadAllBytes(path);

            Assert.Equal("GB18030", CueTextEncoding.Detect(bytes).Name);
            Assert.Equal(loaded.Document.SourceEncodingName, CueStorage.Load(path).Document.SourceEncodingName);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void Save_creates_backup_when_replacing_existing_file()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
        try
        {
            File.WriteAllText(path, "FILE \"old.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n");
            var loaded = CueStorage.Load(path);
            loaded.Document.Files[0].RawText = "FILE \"new.flac\" FLAC\r\n";

            CueStorage.Save(loaded.Document, path, CueEncodingInfo.Utf8WithoutBom, true);

            Assert.Contains("new.flac", File.ReadAllText(path));
            Assert.Contains("old.flac", File.ReadAllText(path + ".bak"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void Save_new_document_uses_utf8_bom_when_requested()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
        try
        {
            var document = CueParser.ParseText("TITLE 中文专辑\r\nFILE \"专辑.flac\" FLAC\r\n").Document;
            CueStorage.Save(document, path, CueEncodingInfo.Utf8WithBom, true);
            var bytes = File.ReadAllBytes(path);

            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
            Assert.Equal("UTF-8 BOM", CueTextEncoding.Detect(bytes).Name);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Theory]
    [InlineData("UTF-16 LE")]
    [InlineData("UTF-16 BE")]
    public void Load_and_save_preserve_utf16_bom_and_non_ascii(string encodingName)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
        const string text = "TITLE \u4e2d\u6587\u4e13\u8f91\r\nFILE \"\u4e13\u8f91.flac\" FLAC\r\nTRACK 01 AUDIO\r\nTITLE \u4e2d\u6587\u6b4c\u540d\r\nINDEX 01 00:00:00\r\n";
        var encoding = encodingName == "UTF-16 LE"
            ? new CueEncodingInfo("UTF-16 LE", Encoding.Unicode, true)
            : new CueEncodingInfo("UTF-16 BE", Encoding.BigEndianUnicode, true);

        try
        {
            var contentBytes = encoding.Encoding.GetBytes(text);
            File.WriteAllBytes(path, encoding.Encoding.GetPreamble().Concat(contentBytes).ToArray());
            var loaded = CueStorage.Load(path);

            Assert.Equal(encodingName, loaded.SourceEncoding.Name);
            Assert.True(loaded.SourceEncoding.HasBom);
            Assert.Equal(
                "\u4e2d\u6587\u6b4c\u540d",
                CueModel.GetTrackText(loaded.Document.Files[0].Tracks[0], "TITLE"));

            CueStorage.Save(loaded.Document, path, loaded.SourceEncoding, false);
            var savedBytes = File.ReadAllBytes(path);

            Assert.Equal(encoding.Encoding.GetPreamble(), savedBytes.Take(2).ToArray());
            var reloaded = CueStorage.Load(path);

            Assert.Equal(encodingName, reloaded.SourceEncoding.Name);
            Assert.Equal(text, CueWriter.Write(reloaded.Document));
            Assert.Equal(
                "\u4e2d\u6587\u6b4c\u540d",
                CueModel.GetTrackText(reloaded.Document.Files[0].Tracks[0], "TITLE"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
    [Fact]
    public void New_document_save_has_explicit_utf8_bom_default()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");

        try
        {
            Assert.Same(CueEncodingInfo.Utf8WithBom, CueStorage.NewDocumentEncoding);
            CueStorage.Save(
                CueParser.ParseText("FILE \"\u4e13\u8f91.flac\" FLAC\r\n").Document,
                path,
                CueStorage.NewDocumentEncoding,
                false);
            var bytes = File.ReadAllBytes(path);

            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
    [Fact]
    public void Save_without_backup_succeeds_when_stale_backup_cleanup_fails()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");

        try
        {
            File.WriteAllText(path, "FILE \"old.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n");
            File.WriteAllText(path + ".bak", "FILE \"stale.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n");
            var loaded = CueStorage.Load(path);
            loaded.Document.Files[0].RawText = "FILE \"new.flac\" FLAC\r\n";

            using (File.Open(path + ".bak", FileMode.Open, FileAccess.Read, FileShare.None))
            {
                CueStorage.Save(loaded.Document, path, loaded.SourceEncoding, false);
            }

            Assert.Contains("new.flac", File.ReadAllText(path));
            Assert.Contains("stale.flac", File.ReadAllText(path + ".bak"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void Save_without_backup_removes_stale_backup()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");

        try
        {
            File.WriteAllText(path, "FILE \"old.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n");
            File.WriteAllText(path + ".bak", "FILE \"stale.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n");
            var loaded = CueStorage.Load(path);
            loaded.Document.Files[0].RawText = "FILE \"new.flac\" FLAC\r\n";

            CueStorage.Save(loaded.Document, path, loaded.SourceEncoding, false);

            Assert.Contains("new.flac", File.ReadAllText(path));
            Assert.False(File.Exists(path + ".bak"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void Save_retries_transient_file_locks()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
        var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var content = new UTF8Encoding(false).GetBytes(ValidCue);
            stream.Write(content, 0, content.Length);
            stream.Dispose();

            var workspace = CueWorkspace.Load(path);
            workspace.SetAlbumInfo("重试后保存", string.Empty);

            // 前约 700 毫秒内独占锁定目标文件，模拟网盘客户端/杀毒软件的瞬时锁。
            stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var lockThread = new Thread(() =>
            {
                Thread.Sleep(700);
                stream.Dispose();
            });
            lockThread.Start();

            workspace.Save();
            lockThread.Join();

            Assert.False(workspace.IsDirty);
            Assert.Equal("重试后保存", CueWorkspace.Load(path).AlbumTitle);
        }
        finally
        {
            stream.Dispose();
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void Save_falls_back_to_writable_existing_files_when_temporary_creation_is_denied()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var path = Path.Combine(directory, "album.cue");
        Directory.CreateDirectory(directory);

        var identity = WindowsIdentity.GetCurrent().Name!;
        FileSystemAccessRule? denyRule = null;
        try
        {
            File.WriteAllText(path, ValidCue.Replace("album.flac", "old-target.flac"), new UTF8Encoding(false));
            File.WriteAllText(
                path + ".bak",
                "FILE \"older.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n",
                new UTF8Encoding(false));

            var acl = new DirectoryInfo(directory).GetAccessControl();
            denyRule = new FileSystemAccessRule(
                identity,
                FileSystemRights.CreateFiles,
                InheritanceFlags.None,
                PropagationFlags.None,
                AccessControlType.Deny);
            acl.AddAccessRule(denyRule);
            new DirectoryInfo(directory).SetAccessControl(acl);

            var workspace = CueWorkspace.Load(path);
            workspace.SetAlbumInfo("直接回退", string.Empty);
            workspace.Save();

            Assert.Equal("直接回退", CueWorkspace.Load(path).AlbumTitle);
            Assert.Contains("old-target.flac", File.ReadAllText(path + ".bak"));
            Assert.DoesNotContain(".tmp", string.Join("|", Directory.GetFiles(directory)));
        }
        finally
        {
            if (denyRule != null)
            {
                var acl = new DirectoryInfo(directory).GetAccessControl();
                acl.RemoveAccessRule(denyRule);
                new DirectoryInfo(directory).SetAccessControl(acl);
            }

            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Save_readonly_destination_reports_actionable_guidance()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
        try
        {
            File.WriteAllText(path, ValidCue, new UTF8Encoding(false));
            File.SetAttributes(path, FileAttributes.ReadOnly);
            var workspace = CueWorkspace.Load(path);
            workspace.SetAlbumInfo("只读目标", string.Empty);

            var error = Assert.Throws<UnauthorizedAccessException>(() => workspace.Save());
            Assert.Contains("只读", error.Message, StringComparison.Ordinal);
            Assert.Contains("网盘", error.Message, StringComparison.Ordinal);
            Assert.Contains("程序位置", error.Message, StringComparison.Ordinal);
            Assert.Contains(AppContext.BaseDirectory, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }
}
