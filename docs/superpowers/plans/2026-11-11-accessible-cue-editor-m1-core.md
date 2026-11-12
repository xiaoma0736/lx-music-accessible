# Accessible CUE Editor Milestone 1 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox syntax for tracking.

**Goal:** Build the testable .NET Framework 4.8 core CUE engine that parses and rewrites CUE while preserving unknown content, detects Chinese text encodings, loads/saves files safely, and validates structural problems.

**Architecture:** Put all CUE, text-encoding, storage, and validation logic in a UI-independent `CueEditor.Core` class library. Keep a raw ordered node model so unrecognized commands, blank lines, comments, and line endings survive a load/save round trip. Add the WinForms UI in a later milestone after this engine passes unit tests.

**Tech Stack:** C#, .NET Framework 4.8, SDK-style projects, xUnit.

## Global Constraints

- Target framework is exactly `.NET Framework 4.8`, expressed in csproj as `<TargetFramework>net48</TargetFramework>`.
- `CueEditor.Core` must not reference WinForms.
- Preserve unrecognized CUE commands, `REM`, blank lines, comments, original encoding, and line endings.
- New CUE documents default to UTF-8 BOM; opened documents preserve their source encoding unless the caller chooses another encoding.
- Existing files are written through a temporary file and replaced atomically.
- Save optional backups as `<original-file>.bak`.
- Build command is `dotnet build --configuration Debug --nologo`.
- Test command is `dotnet test --configuration Debug --nologo`.
- Work inside `projects/accessible-cue-editor/`.
- This plan covers Milestone 1 only. WinForms UI, TagLib#/ffprobe audio support, and document import get separate plans after this milestone passes.

---

## File Structure

```text
projects/accessible-cue-editor/
  AccessibleCueEditor.sln
  global.json
  README.md
  src/CueEditor.Core/
    CueEditor.Core.csproj
    CueIssue.cs
    CueModel.cs
    CueParser.cs
    CueStorage.cs
    CueText.cs
    CueTextEncoding.cs
    CueTime.cs
    CueValidator.cs
    CueWriter.cs
  tests/CueEditor.Core.Tests/
    CueEditor.Core.Tests.csproj
    CueParserTests.cs
    CueStorageTests.cs
    CueTextEncodingTests.cs
    CueTextTests.cs
    CueTimeTests.cs
    CueValidatorTests.cs
    CueWriterTests.cs
```

`CueModel.cs` owns ordered raw nodes and structural collections. `CueParser.cs` converts text into those nodes. `CueWriter.cs` emits them without losing content. `CueStorage.cs` handles encoding and atomic file replacement. `CueValidator.cs` reports structural errors and warnings.

---

### Task 1: Create the .NET Framework 4.8 solution and test project

**Files:**
- Create: `projects/accessible-cue-editor/global.json`
- Create: `projects/accessible-cue-editor/AccessibleCueEditor.sln`
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/CueEditor.Core.csproj`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueEditor.Core.Tests.csproj`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueTimeTests.cs`

**Interfaces:**
- Consumes: none.
- Produces: buildable `CueEditor.Core` library and xUnit test project targeting `net48`.

- [ ] **Step 1: Create project folders and files**

Run from `D:\000\codex`:

```powershell
New-Item -ItemType Directory -Force -Path 'projects/accessible-cue-editor/src/CueEditor.Core' | Out-Null
New-Item -ItemType Directory -Force -Path 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests' | Out-Null
```

Create `projects/accessible-cue-editor/global.json`:

```json
{
  "sdk": {
    "version": "8.0.419",
    "rollForward": "latestFeature"
  }
}
```

Create `projects/accessible-cue-editor/src/CueEditor.Core/CueEditor.Core.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <GenerateDocumentationFile>false</GenerateDocumentationFile>
    <RootNamespace>CueEditor.Core</RootNamespace>
  </PropertyGroup>
</Project>
```

Create `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueEditor.Core.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <IsPackable>false</IsPackable>
    <RootNamespace>CueEditor.Core.Tests</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

- [ ] **Step 2: Create the solution and add projects**

Run from `D:\000\codex\projects\accessible-cue-editor`:

```powershell
dotnet new sln --name AccessibleCueEditor
dotnet sln add 'src/CueEditor.Core/CueEditor.Core.csproj'
dotnet sln add 'tests/CueEditor.Core.Tests/CueEditor.Core.Tests.csproj'
```

Expected: both projects are added to `AccessibleCueEditor.sln`.

- [ ] **Step 3: Write the first failing test**

Create `tests/CueEditor.Core.Tests/CueTimeTests.cs`:

```csharp
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueTimeTests
{
    [Fact]
    public void TryParse_reads_cdda_time()
    {
        var ok = CueTime.TryParse("04:12:33", out var value);

        Assert.True(ok);
        Assert.Equal(4, value.Minutes);
        Assert.Equal(12, value.Seconds);
        Assert.Equal(33, value.Frames);
    }

    [Fact]
    public void ToString_formats_two_digits()
    {
        Assert.Equal("04:02:03", new CueTime(4, 2, 3).ToString());
    }

    [Fact]
    public void TryParse_rejects_bad_frames()
    {
        Assert.False(CueTime.TryParse("04:12:75", out _));
    }
}
```

- [ ] **Step 4: Run test and verify failure**

Run from `D:\000\codex\projects\accessible-cue-editor`:

```powershell
dotnet test --configuration Debug --nologo
```

Expected: compilation fails with `The type or namespace name 'CueTime' could not be found`.

- [ ] **Step 5: Commit**

Run from `D:\000\codex`:

```powershell
git add -- 'projects/accessible-cue-editor'
git commit -m "chore: scaffold cue core and tests"
```

---

### Task 2: Implement CDDA time parsing and formatting

**Files:**
- Create: `src/CueEditor.Core/CueTime.cs`
- Modify: `tests/CueEditor.Core.Tests/CueTimeTests.cs`
- Modify: `tests/CueEditor.Core.Tests/CueEditor.Core.Tests.csproj`

**Interfaces:**
- Consumes: `CueEditor.Core.csproj` through a new `ProjectReference`.
- Produces: `CueTime`, `CueTime.TryParse(string?, out CueTime)`, comparison operators, subtraction, and `FromTotalFrames`.

- [ ] **Step 1: Add the core project reference**

In `tests/CueEditor.Core.Tests/CueEditor.Core.Tests.csproj`, add this item group immediately before the package references:

```xml
  <ItemGroup>
    <ProjectReference Include="..\..\src\CueEditor.Core\CueEditor.Core.csproj" />
  </ItemGroup>
```

- [ ] **Step 2: Add boundary tests**

Append to `CueTimeTests`:

```csharp
    [Theory]
    [InlineData("00:00:00", 0, 0, 0)]
    [InlineData("9:8:7", 9, 8, 7)]
    [InlineData("100:00:00", 100, 0, 0)]
    public void TryParse_accepts_valid_values(string text, int minutes, int seconds, int frames)
    {
        Assert.True(CueTime.TryParse(text, out var value));
        Assert.Equal(new CueTime(minutes, seconds, frames), value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1:2")]
    [InlineData("01:60:00")]
    [InlineData("-1:00:00")]
    public void TryParse_rejects_invalid_values(string? text)
    {
        Assert.False(CueTime.TryParse(text, out _));
    }

    [Fact]
    public void Times_compare_by_total_frames()
    {
        var earlier = new CueTime(1, 0, 0);
        var later = new CueTime(1, 0, 1);

        Assert.True(earlier < later);
        Assert.Equal(75, (later - earlier).TotalFrames);
    }
```

- [ ] **Step 3: Run tests and verify failure**

Run `dotnet test --configuration Debug --nologo`. Expected: compilation fails because comparison/subtraction members do not exist.

- [ ] **Step 4: Implement `CueTime`**

Create `src/CueEditor.Core/CueTime.cs`:

```csharp
using System;
using System.Globalization;

namespace CueEditor.Core;

public readonly struct CueTime : IEquatable<CueTime>, IComparable<CueTime>
{
    public const int FramesPerSecond = 75;
    public int Minutes { get; }
    public int Seconds { get; }
    public int Frames { get; }
    public long TotalFrames => ((Minutes * 60L) + Seconds) * FramesPerSecond + Frames;

    public CueTime(int minutes, int seconds, int frames)
    {
        if (minutes < 0) throw new ArgumentOutOfRangeException(nameof(minutes));
        if (seconds < 0 || seconds > 59) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (frames < 0 || frames >= FramesPerSecond) throw new ArgumentOutOfRangeException(nameof(frames));

        Minutes = minutes;
        Seconds = seconds;
        Frames = frames;
    }

    public static bool TryParse(string? text, out CueTime value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Split(':');
        if (parts.Length != 3) return false;

        var styles = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if (!int.TryParse(parts[0], styles, CultureInfo.InvariantCulture, out var minutes)) return false;
        if (!int.TryParse(parts[1], styles, CultureInfo.InvariantCulture, out var seconds)) return false;
        if (!int.TryParse(parts[2], styles, CultureInfo.InvariantCulture, out var frames)) return false;

        try
        {
            value = new CueTime(minutes, seconds, frames);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            value = default;
            return false;
        }
    }

    public int CompareTo(CueTime other) => TotalFrames.CompareTo(other.TotalFrames);
    public bool Equals(CueTime other) => TotalFrames == other.TotalFrames;
    public override bool Equals(object? obj) => obj is CueTime other && Equals(other);
    public override int GetHashCode() => TotalFrames.GetHashCode();

    public override string ToString() => string.Format(
        CultureInfo.InvariantCulture,
        "{0:00}:{1:00}:{2:00}",
        Minutes, Seconds, Frames);

    public static CueTime operator -(CueTime left, CueTime right)
    {
        var frames = left.TotalFrames - right.TotalFrames;
        if (frames < 0) throw new ArgumentOutOfRangeException(nameof(left));
        return FromTotalFrames(frames);
    }

    public static CueTime FromTotalFrames(long totalFrames)
    {
        if (totalFrames < 0) throw new ArgumentOutOfRangeException(nameof(totalFrames));

        var minutes = (int)(totalFrames / (60L * FramesPerSecond));
        var remainder = totalFrames % (60L * FramesPerSecond);
        var seconds = (int)(remainder / FramesPerSecond);
        var frames = (int)(remainder % FramesPerSecond);
        return new CueTime(minutes, seconds, frames);
    }

    public static bool operator ==(CueTime left, CueTime right) => left.Equals(right);
    public static bool operator !=(CueTime left, CueTime right) => !left.Equals(right);
    public static bool operator <(CueTime left, CueTime right) => left.CompareTo(right) < 0;
    public static bool operator <=(CueTime left, CueTime right) => left.CompareTo(right) <= 0;
    public static bool operator >(CueTime left, CueTime right) => left.CompareTo(right) > 0;
    public static bool operator >=(CueTime left, CueTime right) => left.CompareTo(right) >= 0;
}
```

- [ ] **Step 5: Run tests and verify pass**

Run `dotnet test --configuration Debug --nologo`. Expected: all tests pass.

- [ ] **Step 6: Commit**

```powershell
git add -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueTime.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueTimeTests.cs'
git add -f -- 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueEditor.Core.Tests.csproj'
git commit -m "feat: parse cue cdda times"
```

---

### Task 3: Implement quoted CUE argument parsing and formatting

**Files:**
- Create: `src/CueEditor.Core/CueText.cs`
- Create: `tests/CueEditor.Core.Tests/CueTextTests.cs`

**Interfaces:**
- Produces: `CueText.SplitArguments(string?) : IReadOnlyList<string>`, `CueText.FormatArgument(string?) : string`, and `CueText.FormatCommand(string, IReadOnlyList<string>)`.

- [ ] **Step 1: Write failing tests**

Create `tests/CueEditor.Core.Tests/CueTextTests.cs`:

```csharp
using System.Linq;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueTextTests
{
    [Fact]
    public void SplitArguments_reads_quoted_text_with_spaces()
    {
        var values = CueText.SplitArguments(@"TITLE ""My Best Song""");

        Assert.Equal(2, values.Count);
        Assert.Equal("TITLE", values[0]);
        Assert.Equal("My Best Song", values[1]);
    }

    [Fact]
    public void SplitArguments_reads_unquoted_words()
    {
        Assert.Equal(new[] { "FILE", "music.flac", "WAVE" }, CueText.SplitArguments("FILE music.flac WAVE"));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("title", "title")]
    [InlineData("my title", @"""my title""")]
    [InlineData("", @"""""")]
    public void FormatArgument_quotes_values_containing_spaces(string? value, string expected)
    {
        Assert.Equal(expected, CueText.FormatArgument(value));
    }

    [Fact]
    public void SplitArguments_preserves_empty_quoted_argument()
    {
        Assert.Equal(new[] { "TITLE", "" }, CueText.SplitArguments(@"TITLE """""));
    }

    [Fact]
    public void SplitArguments_does_not_split_spaces_inside_quotes()
    {
        var values = CueText.SplitArguments(@"FILE ""D:\Music Files\first disk.flac"" WAVE");

        Assert.Equal(
            new[] { "FILE", @"D:\Music Files\first disk.flac", "WAVE" },
            values.ToArray());
    }
}
```

- [ ] **Step 2: Run tests and verify failure**

Run `dotnet test --configuration Debug --nologo`. Expected: compilation fails because `CueText` does not exist.

- [ ] **Step 3: Implement `CueText`**

Create `src/CueEditor.Core/CueText.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Text;

namespace CueEditor.Core;

public static class CueText
{
    public static IReadOnlyList<string> SplitArguments(string? value)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        var hasCurrent = false;
        var insideQuotes = false;

        if (string.IsNullOrEmpty(value)) return tokens.ToArray();

        foreach (var character in value)
        {
            if (character == '"')
            {
                insideQuotes = !insideQuotes;
                hasCurrent = true;
                continue;
            }

            if (!insideQuotes && char.IsWhiteSpace(character))
            {
                if (hasCurrent)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    hasCurrent = false;
                }

                continue;
            }

            current.Append(character);
            hasCurrent = true;
        }

        if (hasCurrent) tokens.Add(current.ToString());
        return tokens.ToArray();
    }

    public static string FormatArgument(string? value)
    {
        value ??= string.Empty;

        if (value.Length == 0 ||
            value.IndexOf('"') >= 0 ||
            value.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) >= 0)
        {
            return "\"" + value + "\"";
        }

        return value;
    }

    public static string FormatCommand(string command, IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0) return command;
        return command + " " + string.Join(" ", arguments);
    }
}
```

- [ ] **Step 4: Run tests and verify pass**

Run `dotnet test --configuration Debug --nologo`. Expected: all tests pass.

- [ ] **Step 5: Commit**

```powershell
git add -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueText.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueTextTests.cs'
git commit -m "feat: tokenize quoted cue arguments"
```

---

### Task 4: Define the raw-preserving document model

**Files:**
- Create: `src/CueEditor.Core/CueIssue.cs`
- Create: `src/CueEditor.Core/CueModel.cs`

**Interfaces:**
- Consumes: `CueTime`.
- Produces: `CueIssueSeverity`, `CueIssue`, `CueNode`, `CueRawNode`, `CueCommandNode`, `CueFileNode`, `CueTrackNode`, `CueIndexNode`, `CueDocument`, and `CueModel` helpers.

- [ ] **Step 1: Build model types**

Create `src/CueEditor.Core/CueIssue.cs`:

```csharp
namespace CueEditor.Core;

public enum CueIssueSeverity
{
    Information = 0,
    Warning = 1,
    Error = 2
}

public sealed record CueIssue(
    int LineNumber,
    string Code,
    CueIssueSeverity Severity,
    string Message);
```

Create `src/CueEditor.Core/CueModel.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace CueEditor.Core;

public enum CueNodeKind
{
    Raw = 0,
    Command = 1,
    File = 2,
    Track = 3,
    Index = 4
}

public abstract class CueNode
{
    public abstract CueNodeKind Kind { get; }
    public int LineNumber { get; set; }
    public string RawText { get; set; } = string.Empty;
}

public sealed class CueRawNode : CueNode
{
    public override CueNodeKind Kind => CueNodeKind.Raw;
}

public sealed class CueCommandNode : CueNode
{
    private IReadOnlyList<string> arguments;

    public override CueNodeKind Kind => CueNodeKind.Command;
    public string Command { get; set; }
    public bool IsKnown { get; set; }

    public IReadOnlyList<string> Arguments
    {
        get => arguments;

        set
        {
            arguments = value.Count == 0 ? Array.Empty<string>() : value.ToArray();
            RawText = CueText.FormatCommand(Command, arguments);
        }
    }

    public CueCommandNode(
        int lineNumber,
        string rawText,
        string command,
        IReadOnlyList<string> arguments,
        bool isKnown)
    {
        LineNumber = lineNumber;
        RawText = rawText;
        Command = command;
        arguments = arguments.Count == 0 ? Array.Empty<string>() : arguments.ToArray();
        IsKnown = isKnown;
    }
}

public sealed class CueFileNode : CueNode
{
    public override CueNodeKind Kind => CueNodeKind.File;
    public CueCommandNode Command { get; }
    public bool IsSynthetic { get; set; }
    public string FilePath => Command.Arguments.Count > 0 ? Command.Arguments[0] : string.Empty;
    public string FileType => Command.Arguments.Count > 1 ? Command.Arguments[1] : string.Empty;
    public List<CueNode> HeaderNodes { get; } = new();
    public List<CueTrackNode> Tracks { get; } = new();
    public List<CueNode> TrailingNodes { get; } = new();

    public CueFileNode(CueCommandNode command)
    {
        Command = command;
        LineNumber = command.LineNumber;
        RawText = command.RawText;
    }
}

public sealed class CueTrackNode : CueNode
{
    public override CueNodeKind Kind => CueNodeKind.Track;
    public CueCommandNode Command { get; }

    public int TrackNumber =>
        Command.Arguments.Count > 0 && int.TryParse(Command.Arguments[0], out var number)
            ? number
            : 0;

    public string TrackType => Command.Arguments.Count > 1 ? Command.Arguments[1] : string.Empty;
    public List<CueNode> Entries { get; } = new();

    public CueTrackNode(CueCommandNode command)
    {
        Command = command;
        LineNumber = command.LineNumber;
        RawText = command.RawText;
    }
}

public sealed class CueIndexNode : CueNode
{
    public override CueNodeKind Kind => CueNodeKind.Index;
    public CueCommandNode Command { get; }

    public int IndexNumber =>
        Command.Arguments.Count > 1 && int.TryParse(Command.Arguments[1], out var number)
            ? number
            : 0;

    public CueTime Time =>
        Command.Arguments.Count > 2 && CueTime.TryParse(Command.Arguments[2], out var time)
            ? time
            : default;

    public bool HasValidTime =>
        Command.Arguments.Count > 2 && CueTime.TryParse(Command.Arguments[2], out _);

    public CueIndexNode(CueCommandNode command)
    {
        Command = command;
        LineNumber = command.LineNumber;
        RawText = command.RawText;
    }
}

public sealed class CueDocument
{
    public string NewLine { get; set; } = "\r\n";
    public bool EndsWithNewLine { get; set; }
    public string SourcePath { get; set; } = string.Empty;
    public string SourceEncodingName { get; set; } = string.Empty;
    public List<CueNode> PreambleNodes { get; } = new();
    public List<CueFileNode> Files { get; } = new();
    public List<CueIssue> Issues { get; } = new();
}

public static class CueModel
{
    private static readonly HashSet<string> KnownCommands = new(StringComparer.Ordinal)
    {
        "REM", "FILE", "TRACK", "INDEX", "TITLE", "PERFORMER", "SONGWRITER", "FLAGS", "PREGAP", "POSTGAP"
    };

    public static bool IsKnownCommand(string command) => KnownCommands.Contains(command.ToUpperInvariant());

    public static IEnumerable<CueNode> EnumerateNodes(CueDocument document)
    {
        foreach (var node in document.PreambleNodes) yield return node;

        foreach (var file in document.Files)
        {
            if (!file.IsSynthetic) yield return file;
            foreach (var node in file.HeaderNodes) yield return node;

            foreach (var track in file.Tracks)
            {
                yield return track;
                foreach (var node in track.Entries) yield return node;
            }

            foreach (var node in file.TrailingNodes) yield return node;
        }
    }

    public static string? GetTrackText(CueTrackNode track, string command)
    {
        return track.Entries
            .OfType<CueCommandNode>()
            .FirstOrDefault(candidate =>
                string.Equals(candidate.Command, command, StringComparison.OrdinalIgnoreCase) &&
                candidate.Arguments.Count > 0)
            ?.Arguments[0];
    }

    public static void SetTrackText(CueTrackNode track, string command, string? value)
    {
        var existing = track.Entries
            .OfType<CueCommandNode>()
            .FirstOrDefault(candidate =>
                string.Equals(candidate.Command, command, StringComparison.OrdinalIgnoreCase));

        if (existing != null)
        {
            existing.Arguments = new[] { value ?? string.Empty };
            return;
        }

        track.Entries.Add(new CueCommandNode(
            track.Command.LineNumber,
            string.Empty,
            command.ToUpperInvariant(),
            new[] { value ?? string.Empty },
            true));
    }

    public static CueIndexNode? GetIndex(CueTrackNode track, int indexNumber)
    {
        return track.Entries
            .OfType<CueIndexNode>()
            .FirstOrDefault(candidate => candidate.IndexNumber == indexNumber);
    }
}
```

- [ ] **Step 2: Build**

Run `dotnet build --configuration Debug --nologo`. Expected: build succeeds.

- [ ] **Step 3: Commit**

```powershell
git add -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueIssue.cs' 'projects/accessible-cue-editor/src/CueEditor.Core/CueModel.cs'
git commit -m "feat: add preserving cue document model"
```

---

### Task 5: Parse basic and multi-file CUE documents

**Files:**
- Create: `src/CueEditor.Core/CueParser.cs`
- Create: `tests/CueEditor.Core.Tests/CueParserTests.cs`

**Interfaces:**
- Produces: `CueParser.ParseText(string) : CueParseResult`, `CueParser.ParseLines(IEnumerable<string>) : CueParseResult`, `CueParseResult.Document`, `CueParseResult.Issues`, `CueParseResult.HasErrors`.

- [ ] **Step 1: Write failing parser tests**

Create `tests/CueEditor.Core.Tests/CueParserTests.cs`:

```csharp
using System.Linq;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueParserTests
{
    [Fact]
    public void ParseText_reads_file_track_title_and_index()
    {
        const string text = @"FILE ""first disk.flac"" WAVE
  TRACK 01 AUDIO
    TITLE ""First Song""
    PERFORMER First Artist
    INDEX 01 00:00:00";

        var result = CueParser.ParseText(text);
        var file = result.Document.Files.Single();
        var track = file.Tracks.Single();

        Assert.False(result.HasErrors);
        Assert.Equal("first disk.flac", file.FilePath);
        Assert.Equal("WAVE", file.FileType);
        Assert.Equal(1, track.TrackNumber);
        Assert.Equal("First Song", CueModel.GetTrackText(track, "TITLE"));
        Assert.Equal("First Artist", CueModel.GetTrackText(track, "PERFORMER"));
        Assert.Equal(new CueTime(), track.Entries.OfType<CueIndexNode>().Single().Time);
    }

    [Fact]
    public void ParseText_reads_multiple_files()
    {
        const string text = @"FILE ""disk one.flac"" WAVE
  TRACK 01 AUDIO
    INDEX 01 00:00:00
  TRACK 02 AUDIO
    INDEX 01 04:12:33
FILE ""disk two.flac"" WAVE
  TRACK 03 AUDIO
    INDEX 01 00:00:00";

        var result = CueParser.ParseText(text);

        Assert.Equal(2, result.Document.Files.Count);
        Assert.Equal("disk one.flac", result.Document.Files[0].FilePath);
        Assert.Equal(2, result.Document.Files[0].Tracks.Count);
        Assert.Equal("disk two.flac", result.Document.Files[1].FilePath);
    }

    [Fact]
    public void ParseText_reports_missing_file_and_unknown_command()
    {
        const string text = @"TRACK 01 AUDIO
  TITLE First
  UNKNOWNCOMMAND alpha beta";

        var result = CueParser.ParseText(text);

        Assert.True(result.HasErrors);
        Assert.Contains(result.Issues, issue => issue.Code == "CUE001");
        Assert.Contains(result.Issues, issue => issue.Code == "CUE004");
    }
}
```

- [ ] **Step 2: Run tests and verify failure**

Run `dotnet test --configuration Debug --nologo`. Expected: compilation fails because `CueParser` does not exist.

- [ ] **Step 3: Implement parser**

Create `src/CueEditor.Core/CueParser.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace CueEditor.Core;

public sealed class CueParseResult
{
    public CueDocument Document { get; }
    public IReadOnlyList<CueIssue> Issues => Document.Issues;
    public bool HasErrors => Issues.Any(issue => issue.Severity == CueIssueSeverity.Error);

    internal CueParseResult(CueDocument document)
    {
        Document = document;
    }
}

public static class CueParser
{
    public static CueParseResult ParseText(string text)
    {
        if (text == null) throw new ArgumentNullException(nameof(text));

        var newLine = DetectNewLine(text);
        var endsWithNewLine = text.EndsWith("\r\n", StringComparison.Ordinal) ||
            text.EndsWith("\n", StringComparison.Ordinal);

        var normalized = text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');
        var rawLines = normalized.Split('\n');
        if (endsWithNewLine && rawLines.Length > 0 && rawLines[^1].Length == 0)
        {
            rawLines = rawLines.Take(rawLines.Length - 1).ToArray();
        }

        var result = ParseLines(rawLines);
        result.Document.NewLine = newLine;
        result.Document.EndsWithNewLine = endsWithNewLine;
        return result;
    }

    public static CueParseResult ParseLines(IEnumerable<string> lines)
    {
        if (lines == null) throw new ArgumentNullException(nameof(lines));

        var document = new CueDocument();
        CueFileNode? currentFile = null;
        CueTrackNode? currentTrack = null;
        var lineNumber = 0;

        foreach (var rawLine in lines)
        {
            lineNumber++;
            var node = ParseNode(lineNumber, rawLine, document);

            if (node is CueFileNode fileNode)
            {
                currentFile = fileNode;
                currentTrack = null;
                document.Files.Add(fileNode);
                continue;
            }

            if (node is CueTrackNode trackNode)
            {
                if (currentFile == null)
                {
                    currentFile = new CueFileNode(new CueCommandNode(
                        lineNumber,
                        string.Empty,
                        "FILE",
                        Array.Empty<string>(),
                        true))
                    {
                        IsSynthetic = true
                    };
                    document.Files.Add(currentFile);
                    document.Issues.Add(new CueIssue(
                        lineNumber,
                        "CUE001",
                        CueIssueSeverity.Error,
                        "TRACK appears before FILE. A synthetic missing FILE section was created."));
                }

                currentTrack = trackNode;
                currentFile.Tracks.Add(trackNode);
                continue;
            }

            if (currentFile == null)
            {
                document.PreambleNodes.Add(node);
            }
            else if (currentTrack == null)
            {
                currentFile.HeaderNodes.Add(node);
            }
            else
            {
                currentTrack.Entries.Add(node);
            }
        }

        return new CueParseResult(document);
    }

    internal static CueNode ParseNode(int lineNumber, string rawLine, CueDocument document)
    {
        var arguments = CueText.SplitArguments(rawLine);
        if (arguments.Count == 0)
        {
            return new CueRawNode
            {
                LineNumber = lineNumber,
                RawText = rawLine
            };
        }

        var command = arguments[0].ToUpperInvariant();
        var commandArguments = arguments.Skip(1).ToArray();
        var isKnown = CueModel.IsKnownCommand(command);

        if (command == "FILE")
        {
            var commandNode = new CueCommandNode(lineNumber, rawLine, command, commandArguments, true);
            return new CueFileNode(commandNode);
        }

        if (command == "TRACK")
        {
            var commandNode = new CueCommandNode(lineNumber, rawLine, command, commandArguments, true);
            var track = new CueTrackNode(commandNode);

            if (commandArguments.Count != 2 || track.TrackNumber <= 0)
            {
                document.Issues.Add(new CueIssue(
                    lineNumber,
                    "CUE002",
                    CueIssueSeverity.Error,
                    "TRACK must have a positive track number and a track type."));
            }

            return track;
        }

        if (command == "INDEX")
        {
            var commandNode = new CueCommandNode(lineNumber, rawLine, command, commandArguments, true);
            var index = new CueIndexNode(commandNode);

            if (commandArguments.Count != 3 || index.IndexNumber < 0 || !index.HasValidTime)
            {
                document.Issues.Add(new CueIssue(
                    lineNumber,
                    "CUE003",
                    CueIssueSeverity.Error,
                    "INDEX must have a number and a valid CDDA time."));
                return commandNode;
            }

            return index;
        }

        var genericCommand = new CueCommandNode(lineNumber, rawLine, command, commandArguments, isKnown);
        if (!isKnown)
        {
            document.Issues.Add(new CueIssue(
                lineNumber,
                "CUE004",
                CueIssueSeverity.Warning,
                "Unrecognized command was preserved: " + command));
        }

        return genericCommand;
    }

    public static string DetectNewLine(string text)
    {
        if (string.IsNullOrEmpty(text)) return "\r\n";

        var lineFeed = text.IndexOf('\n');
        if (lineFeed > 0 && text[lineFeed - 1] == '\r') return "\r\n";
        return lineFeed >= 0 ? "\n" : "\r\n";
    }
}
```

- [ ] **Step 4: Run tests and verify pass**

Run `dotnet test --configuration Debug --nologo`. Expected: all tests pass.

- [ ] **Step 5: Commit**

```powershell
git add -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueParser.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueParserTests.cs'
git commit -m "feat: parse cue files into preserving model"
```

---

### Task 6: Rewrite CUE documents without losing raw content

**Files:**
- Create: `src/CueEditor.Core/CueWriter.cs`
- Create: `tests/CueEditor.Core.Tests/CueWriterTests.cs`

**Interfaces:**
- Consumes: `CueDocument`, `CueModel.EnumerateNodes(CueDocument)`.
- Produces: `CueWriter.Write(CueDocument) : string`.

- [ ] **Step 1: Write failing round-trip tests**

Create `tests/CueEditor.Core.Tests/CueWriterTests.cs`:

```csharp
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueWriterTests
{
    [Fact]
    public void Write_preserves_simple_document_exactly()
    {
        const string text = @"REM COMMENT ""source album""
FILE ""first disk.flac"" WAVE
  TRACK 01 AUDIO
    TITLE ""First Song""
    INDEX 01 00:00:00
";

        var parsed = CueParser.ParseText(text);

        Assert.Equal(text, CueWriter.Write(parsed.Document));
    }

    [Fact]
    public void Write_preserves_unknown_commands_blank_lines_and_line_endings()
    {
        const string text = "REM ONE\r\n\r\nUNKNOWN alpha\r\nFILE \"a.flac\" FLAC\r\n  TRACK 01 AUDIO\r\n    UNKNOWN inside beta\r\n    INDEX 01 00:02:03\r\n";

        var parsed = CueParser.ParseText(text);

        Assert.Equal(text, CueWriter.Write(parsed.Document));
    }

    [Fact]
    public void Write_respects_documents_without_final_newline()
    {
        const string text = "FILE \"a.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 00:00:00";

        var parsed = CueParser.ParseText(text);
        var written = CueWriter.Write(parsed.Document);

        Assert.Equal(text, written);
        Assert.False(parsed.Document.EndsWithNewLine);
    }
}
```

- [ ] **Step 2: Run tests and verify failure**

Run `dotnet test --configuration Debug --nologo`. Expected: compilation fails because `CueWriter` does not exist.

- [ ] **Step 3: Implement writer**

Create `src/CueEditor.Core/CueWriter.cs`:

```csharp
using System.Linq;
using System.Text;

namespace CueEditor.Core;

public static class CueWriter
{
    public static string Write(CueDocument document)
    {
        var builder = new StringBuilder();
        var nodes = CueModel.EnumerateNodes(document).ToArray();

        for (var index = 0; index < nodes.Length; index++)
        {
            if (index > 0) builder.Append(document.NewLine);
            builder.Append(nodes[index].RawText);
        }

        if (document.EndsWithNewLine) builder.Append(document.NewLine);
        return builder.ToString();
    }
}
```

- [ ] **Step 4: Run tests and verify pass**

Run `dotnet test --configuration Debug --nologo`. Expected: all tests pass.

- [ ] **Step 5: Commit**

```powershell
git add -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueWriter.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueWriterTests.cs'
git commit -m "feat: rewrite cue documents preserving raw content"
```

---

### Task 7: Detect text encodings

**Files:**
- Create: `src/CueEditor.Core/CueTextEncoding.cs`
- Create: `tests/CueEditor.Core.Tests/CueTextEncodingTests.cs`

**Interfaces:**
- Produces: `CueEncodingInfo(string Name, Encoding Encoding, bool HasBom)`, static `Utf8WithBom`, `Utf8WithoutBom`, `Gb18030`, `Ansi`, `CueTextEncoding.Detect(byte[])`, and `GetBytesWithoutBom(byte[], CueEncodingInfo)`.

- [ ] **Step 1: Write failing tests**

Create `tests/CueEditor.Core.Tests/CueTextEncodingTests.cs`:

```csharp
using System.Text;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueTextEncodingTests
{
    [Fact]
    public void Detect_recognizes_utf8_bom()
    {
        var bytes = new UTF8Encoding(true).GetBytes("FILE \"a.flac\" WAVE\r\n");
        var encoding = CueTextEncoding.Detect(bytes);

        Assert.Equal("UTF-8 BOM", encoding.Name);
        Assert.True(encoding.HasBom);
    }

    [Fact]
    public void Detect_reads_strict_utf8_without_bom()
    {
        var bytes = new UTF8Encoding(false).GetBytes("TITLE 中文歌名\r\n");
        var encoding = CueTextEncoding.Detect(bytes);

        Assert.Equal("UTF-8", encoding.Name);
        Assert.False(encoding.HasBom);
    }

    [Fact]
    public void Detect_falls_back_to_gb18030()
    {
        var bytes = Encoding.GetEncoding("GB18030").GetBytes("TITLE 中文歌名\r\n");
        var encoding = CueTextEncoding.Detect(bytes);

        Assert.Equal("GB18030", encoding.Name);
        Assert.False(encoding.HasBom);
    }

    [Fact]
    public void GetBytesWithoutBom_removes_recognized_bom()
    {
        var source = new UTF8Encoding(true).GetBytes("TITLE 中文歌名\r\n");
        var encoding = CueTextEncoding.Detect(source);
        var content = CueTextEncoding.GetBytesWithoutBom(source, encoding);

        Assert.Equal(source.Length - 3, content.Length);
    }
}
```

- [ ] **Step 2: Run tests and verify failure**

Run `dotnet test --configuration Debug --nologo`. Expected: compilation fails because `CueTextEncoding` does not exist.

- [ ] **Step 3: Implement encoding detection**

Create `src/CueEditor.Core/CueTextEncoding.cs`:

```csharp
using System;
using System.Linq;
using System.Text;

namespace CueEditor.Core;

public sealed record CueEncodingInfo(
    string Name,
    Encoding Encoding,
    bool HasBom)
{
    public static CueEncodingInfo Utf8WithBom { get; } =
        new("UTF-8 BOM", new UTF8Encoding(true), true);

    public static CueEncodingInfo Utf8WithoutBom { get; } =
        new("UTF-8", new UTF8Encoding(false), false);

    public static CueEncodingInfo Gb18030 { get; } =
        new("GB18030", Encoding.GetEncoding("GB18030"), false);

    public static CueEncodingInfo Ansi { get; } =
        new("Windows ANSI", Encoding.Default, false);
}

public static class CueTextEncoding
{
    public static CueEncodingInfo Detect(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return CueEncodingInfo.Utf8WithBom;
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return new CueEncodingInfo("UTF-16 LE", new UnicodeEncoding(false, true), true);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return new CueEncodingInfo("UTF-16 BE", new UnicodeEncoding(true, false), true);
        }

        try
        {
            var strictUtf8 = new UTF8Encoding(false, true);
            strictUtf8.GetString(bytes);
            return CueEncodingInfo.Utf8WithoutBom;
        }
        catch (DecoderFallbackException)
        {
            return CueEncodingInfo.Gb18030;
        }
    }

    public static byte[] GetBytesWithoutBom(byte[] bytes, CueEncodingInfo encoding)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));
        if (encoding == null) throw new ArgumentNullException(nameof(encoding));
        if (!encoding.HasBom) return bytes.ToArray();

        var preambleLength = encoding.Encoding.GetPreamble().Length;
        if (bytes.Length < preambleLength) return bytes.ToArray();

        var content = new byte[bytes.Length - preambleLength];
        Array.Copy(bytes, preambleLength, content, 0, content.Length);
        return content;
    }
}
```

- [ ] **Step 4: Run tests and verify pass**

Run `dotnet test --configuration Debug --nologo`. Expected: all tests pass.

- [ ] **Step 5: Commit**

```powershell
git add -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueTextEncoding.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueTextEncodingTests.cs'
git commit -m "feat: detect cue text encodings"
```

---

### Task 8: Load and atomically save CUE files

**Files:**
- Create: `src/CueEditor.Core/CueStorage.cs`
- Create: `tests/CueEditor.Core.Tests/CueStorageTests.cs`

**Interfaces:**
- Consumes: `CueParser.ParseText`, `CueWriter.Write`, `CueTextEncoding.Detect`, `CueEncodingInfo`.
- Produces: `CueLoadResult`, `CueStorage.Load(string path)`, and `CueStorage.Save(CueDocument, string, CueEncodingInfo, bool createBackup = true)`.

- [ ] **Step 1: Write failing storage tests**

Create `tests/CueEditor.Core.Tests/CueStorageTests.cs`:

```csharp
using System.IO;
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
}
```

- [ ] **Step 2: Run tests and verify failure**

Run `dotnet test --configuration Debug --nologo`. Expected: compilation fails because `CueStorage` and `CueLoadResult` do not exist.

- [ ] **Step 3: Implement storage**

Create `src/CueEditor.Core/CueStorage.cs`:

```csharp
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
            File.WriteAllBytes(temporaryPath, encoding.Encoding.GetBytes(text));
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
```

- [ ] **Step 4: Run tests and verify pass**

Run `dotnet test --configuration Debug --nologo`. Expected: all tests pass.

- [ ] **Step 5: Commit**

```powershell
git add -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueStorage.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueStorageTests.cs'
git commit -m "feat: load and save encoded cue files safely"
```

---

### Task 9: Validate CUE structure

**Files:**
- Create: `src/CueEditor.Core/CueValidator.cs`
- Create: `tests/CueEditor.Core.Tests/CueValidatorTests.cs`

**Interfaces:**
- Produces: `CueValidator.Validate(CueDocument, string cueFilePath) : IReadOnlyList<CueIssue>` and `CueValidator.ResolvePath(CueDocument, string cueFilePath, string referencedPath) : string`.

- [ ] **Step 1: Write failing validation tests**

Create `tests/CueEditor.Core.Tests/CueValidatorTests.cs`:

```csharp
using System.IO;
using System.Linq;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueValidatorTests
{
    private static string TemporaryCuePath()
    {
        return Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
    }

    [Fact]
    public void Validate_reports_missing_file_and_index()
    {
        const string text = "FILE \"missing.flac\" FLAC\r\nTRACK 01 AUDIO\r\nTITLE Broken\r\n";
        var result = CueValidator.Validate(CueParser.ParseText(text).Document, TemporaryCuePath());

        Assert.Contains(result, issue => issue.Code == "VAL001");
        Assert.Contains(result, issue => issue.Code == "VAL003");
    }

    [Fact]
    public void Validate_reports_duplicate_track_numbers()
    {
        const string text = @"FILE ""a.flac"" FLAC
TRACK 01 AUDIO
INDEX 01 00:00:00
TRACK 01 AUDIO
INDEX 01 01:00:00";

        var result = CueValidator.Validate(CueParser.ParseText(text).Document, TemporaryCuePath());

        Assert.Contains(result, issue => issue.Code == "VAL005");
    }

    [Fact]
    public void Validate_reports_reverse_index_times()
    {
        const string text = @"FILE ""a.flac"" FLAC
TRACK 01 AUDIO
INDEX 00 00:02:00
INDEX 01 00:01:00";

        var result = CueValidator.Validate(CueParser.ParseText(text).Document, TemporaryCuePath());

        Assert.Contains(result, issue => issue.Code == "VAL007");
    }

    [Fact]
    public void Validate_accepts_valid_track()
    {
        var audioPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".flac");
        File.WriteAllText(audioPath, "not audio");

        try
        {
            var text = $"FILE \"{Path.GetFileName(audioPath)}\" FLAC\r\nTRACK 01 AUDIO\r\nTITLE Good\r\nINDEX 01 00:00:00\r\n";
            var result = CueValidator.Validate(CueParser.ParseText(text).Document, TemporaryCuePath());

            Assert.DoesNotContain(result, issue => issue.Severity == CueIssueSeverity.Error);
        }
        finally
        {
            if (File.Exists(audioPath)) File.Delete(audioPath);
        }
    }
}
```

- [ ] **Step 2: Run tests and verify failure**

Run `dotnet test --configuration Debug --nologo`. Expected: compilation fails because `CueValidator` does not exist.

- [ ] **Step 3: Implement validator**

Create `src/CueEditor.Core/CueValidator.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CueEditor.Core;

public static class CueValidator
{
    public static IReadOnlyList<CueIssue> Validate(CueDocument document, string cueFilePath)
    {
        if (document == null) throw new ArgumentNullException(nameof(document));

        var issues = new List<CueIssue>();
        var tracks = document.Files.SelectMany(file => file.Tracks).ToArray();

        if (document.Files.Count == 0)
        {
            issues.Add(new CueIssue(0, "VAL000", CueIssueSeverity.Error, "The CUE document has no FILE section."));
        }

        if (tracks.Length == 0)
        {
            issues.Add(new CueIssue(0, "VAL002", CueIssueSeverity.Error, "The CUE document has no tracks."));
        }

        var seenTrackNumbers = new Dictionary<int, int>();
        var seenUnknownCommand = false;

        foreach (var file in document.Files)
        {
            var resolvedPath = ResolvePath(document, cueFilePath, file.FilePath);
            if (!file.IsSynthetic && !File.Exists(resolvedPath))
            {
                issues.Add(new CueIssue(
                    file.Command.LineNumber,
                    "VAL001",
                    CueIssueSeverity.Error,
                    "Audio file does not exist: " + file.FilePath));
            }

            if (file.IsSynthetic)
            {
                issues.Add(new CueIssue(
                    file.Command.LineNumber,
                    "VAL001",
                    CueIssueSeverity.Error,
                    "A TRACK appears before a FILE section."));
            }

            foreach (var node in file.HeaderNodes)
            {
                MarkUnknown(node, issues, ref seenUnknownCommand);
            }

            foreach (var track in file.Tracks)
            {
                ValidateTrack(track, seenTrackNumbers, issues, ref seenUnknownCommand);
            }

            foreach (var node in file.TrailingNodes)
            {
                MarkUnknown(node, issues, ref seenUnknownCommand);
            }
        }

        foreach (var node in document.PreambleNodes)
        {
            MarkUnknown(node, issues, ref seenUnknownCommand);
        }

        return issues;
    }

    public static string ResolvePath(
        CueDocument document,
        string cueFilePath,
        string referencedPath)
    {
        if (string.IsNullOrWhiteSpace(referencedPath)) return string.Empty;
        if (Path.IsPathRooted(referencedPath)) return Path.GetFullPath(referencedPath);

        var directory = string.IsNullOrWhiteSpace(cueFilePath) ? document?.SourcePath : cueFilePath;
        var parent = string.IsNullOrWhiteSpace(directory)
            ? Directory.GetCurrentDirectory()
            : Path.GetDirectoryName(Path.GetFullPath(directory));

        return Path.GetFullPath(Path.Combine(parent ?? Directory.GetCurrentDirectory(), referencedPath));
    }

    private static void ValidateTrack(
        CueTrackNode track,
        Dictionary<int, int> seenTrackNumbers,
        List<CueIssue> issues,
        ref bool seenUnknownCommand)
    {
        if (track.TrackNumber <= 0)
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL004",
                CueIssueSeverity.Error,
                "Track number is missing or invalid."));
        }
        else if (seenTrackNumbers.TryGetValue(track.TrackNumber, out var originalLine))
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL005",
                CueIssueSeverity.Error,
                $"Track number {track.TrackNumber} is repeated; first used on line {originalLine}."));
        }
        else
        {
            seenTrackNumbers.Add(track.TrackNumber, track.Command.LineNumber);
        }

        if (string.IsNullOrWhiteSpace(CueModel.GetTrackText(track, "TITLE")))
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL006",
                CueIssueSeverity.Warning,
                $"Track {track.TrackNumber} has no title."));
        }

        var indexes = track.Entries.OfType<CueIndexNode>().ToArray();
        if (!indexes.Any(index => index.IndexNumber == 1 && index.HasValidTime))
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL003",
                CueIssueSeverity.Error,
                $"Track {track.TrackNumber} has no valid INDEX 01."));
        }

        var validIndexes = indexes
            .Where(index => index.HasValidTime)
            .OrderBy(index => index.Command.LineNumber)
            .ToArray();

        for (var index = 1; index < validIndexes.Length; index++)
        {
            if (validIndexes[index].Time < validIndexes[index - 1].Time)
            {
                issues.Add(new CueIssue(
                    validIndexes[index].Command.LineNumber,
                    "VAL007",
                    CueIssueSeverity.Error,
                    "INDEX times are out of order."));
                break;
            }
        }

        var firstIndex = CueModel.GetIndex(track, 1);
        if (track.TrackNumber == 1 && firstIndex != null && firstIndex.HasValidTime && firstIndex.Time != new CueTime())
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL008",
                CueIssueSeverity.Warning,
                "The first track does not begin at 00:00:00."));
        }

        foreach (var node in track.Entries)
        {
            MarkUnknown(node, issues, ref seenUnknownCommand);
        }
    }

    private static void MarkUnknown(
        CueNode node,
        List<CueIssue> issues,
        ref bool seenUnknownCommand)
    {
        if (node is CueCommandNode command && !command.IsKnown && !seenUnknownCommand)
        {
            seenUnknownCommand = true;
            issues.Add(new CueIssue(
                command.LineNumber,
                "VAL009",
                CueIssueSeverity.Warning,
                "The document contains unrecognized commands. They will be preserved."));
        }
    }
}
```

- [ ] **Step 4: Run tests and verify pass**

Run `dotnet test --configuration Debug --nologo`. Expected: all tests pass.

- [ ] **Step 5: Commit**

```powershell
git add -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueValidator.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueValidatorTests.cs'
git commit -m "feat: validate cue structure"
```

---

### Task 10: Add README and final Milestone 1 verification

**Files:**
- Create: `projects/accessible-cue-editor/README.md`

**Interfaces:**
- Consumes: all public engine types.
- Produces: documentation and final build/test evidence.

- [ ] **Step 1: Write README**

Create `projects/accessible-cue-editor/README.md`:

```markdown
# Accessible CUE Editor

This project will build an accessible Windows CUE sheet editor for screen reader users.

## Current Milestone

Milestone 1 contains the UI-independent CUE engine only. It provides:

- CUE parsing with raw content preservation.
- Multiple `FILE` sections.
- Unknown command preservation.
- CDDA time parsing (`mm:ss:ff`, 75 frames per second).
- UTF-8 BOM, UTF-8, GB18030, and Windows ANSI support.
- Atomic saves and optional `.bak` backups.
- Structural validation.

The WinForms interface, audio duration support, and document importer are added in later milestones.

## Build and test

Run from this folder:

```powershell
dotnet build --configuration Debug --nologo
dotnet test --configuration Debug --nologo
```

## Planned accessibility rules

The future UI will use .NET Framework 4.8 WinForms, traditional menus, native lists, explicit keyboard actions, short accessible names, predictable focus, and screen-reader-visible status/errors.

## Engine example

```csharp
var loaded = CueStorage.Load(@"D:\Music\album.cue");
var issues = CueValidator.Validate(loaded.Document, loaded.Document.SourcePath);

if (!loaded.HasErrors)
{
    CueStorage.Save(
        loaded.Document,
        loaded.Document.SourcePath,
        loaded.SourceEncoding,
        true);
}
```
```

- [ ] **Step 2: Run full build and tests**

Run from `D:\000\codex\projects\accessible-cue-editor`:

```powershell
dotnet build --configuration Debug --nologo
dotnet test --configuration Debug --nologo
```

Expected: both commands complete with exit code 0 and all tests pass.

- [ ] **Step 3: Commit documentation**

Run from `D:\000\codex`:

```powershell
git add -- 'projects/accessible-cue-editor/README.md'
git commit -m "docs: document cue core milestone"
```

---

## Self-Review

### Scope check

This plan is deliberately limited to Milestone 1: the core engine. It is a complete, independently testable deliverable. The WinForms UI, TagLib#/ffprobe support, and document importer are larger independent milestones and will get their own plans after this engine is verified.

### Spec coverage

This plan implements the M1 foundation required by the design spec:

- raw-preserving CUE model and writer;
- multiple FILE sections;
- CDDA time parsing and validation;
- quoted titles and paths;
- unknown command preservation;
- UTF-8 BOM / UTF-8 / GB18030 / ANSI detection and encoding-preserving saves;
- atomic save and optional backup;
- missing files, missing indexes, duplicate track numbers, reverse index times, empty titles, and unknown command diagnostics.

### Placeholder scan

No task uses TBD, TODO, “implement later”, “add appropriate handling”, or an unspecified code step. Every implementation task contains concrete source or exact commands.

### Type consistency

- `CueTime` is used consistently by `CueIndexNode`, `CueValidator`, and tests.
- `CueIssue` and `CueIssueSeverity` are used consistently by parser, storage, and validator.
- `CueStorage.Load` returns `CueLoadResult`; `CueStorage.Save` consumes `CueEncodingInfo`.
- `CueWriter` uses `CueModel.EnumerateNodes`.
