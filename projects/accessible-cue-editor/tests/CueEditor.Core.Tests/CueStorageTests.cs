using System.IO;
using System.Linq;
using System.Text;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueStorageTests
{
    [Fact]
    public void Load_detects_gb18030_and_parses_chinese_title()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
        try
        {
            File.WriteAllBytes(
                path,
                Encoding.GetEncoding("GB18030").GetBytes(@"FILE ""涓撹緫.flac"" FLAC
TRACK 01 AUDIO
TITLE 涓枃姝屽悕
INDEX 01 00:00:00
"));

            var loaded = CueStorage.Load(path);
            var track = loaded.Document.Files[0].Tracks[0];

            Assert.False(loaded.HasErrors);
            Assert.Equal("GB18030", loaded.SourceEncoding.Name);
            Assert.Equal("涓枃姝屽悕", CueModel.GetTrackText(track, "TITLE"));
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
                Encoding.GetEncoding("GB18030").GetBytes(@"TITLE 涓枃涓撹緫
FILE ""涓撹緫.flac"" FLAC
TRACK 01 AUDIO
TITLE 涓枃姝屽悕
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
            loaded.Document.Files[0].Command.RawText = "FILE \"new.flac\" FLAC\r\n";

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
            var document = CueParser.ParseText("TITLE 涓枃涓撹緫\r\nFILE \"涓撹緫.flac\" FLAC\r\n").Document;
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
}
