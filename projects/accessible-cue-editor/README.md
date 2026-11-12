# Accessible CUE Editor

This project will build an accessible Windows CUE sheet editor for screen reader users.

## Current Milestone

Milestone 1 contains the UI-independent CUE engine only. It provides:

- CUE parsing with raw content and exact line-ending preservation.
- Multiple `FILE` sections.
- Unknown command preservation.
- CDDA time parsing (`mm:ss:ff`, 75 frames per second).
- Strict UTF-8, GB18030, and Windows ANSI detection; UTF-16 LE/BE BOM support.
- Atomic saves and optional `.bak` backups.
- Structural validation, including global track-number continuity warnings.
- Explicit UTF-8 BOM default for new documents (`CueStorage.NewDocumentEncoding`).

The WinForms interface, audio duration support, and document importer are added in later milestones.

## Build and test

Build from this folder; run tests from the repository root:

```powershell
# In projects/accessible-cue-editor
dotnet build --configuration Debug --nologo

# In the repository root (direct D-drive `dotnet test` can falsely find zero tests)
.superpowers/sdd/run-tests-on-clean-c.ps1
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
