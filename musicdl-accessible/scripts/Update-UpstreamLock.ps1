[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string] $LockPath,
    [Parameter(Mandatory = $true)][string] $Version,
    [Parameter(Mandatory = $true)][string] $Commit,
    [string] $SourceTag = 'not tagged',
    [switch] $SkipBackup
)

$ErrorActionPreference = 'Stop'

# Semantic version: three numeric components without leading zeroes.
if ($Version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
    throw "Version must be semantic MAJOR.MINOR.PATCH (for example 2.14.0): $Version"
}

if ($Commit -notmatch '^[0-9a-fA-F]{40}$') {
    throw "Commit must be a full 40-character Git SHA: $Commit"
}
$Commit = $Commit.ToLowerInvariant()

# An empty marker would fabricate a reference. The resolver supplies either an
# existing tag name or this explicit not-tagged marker.
if ($SourceTag -ne 'not tagged' -and $SourceTag -notmatch '^[A-Za-z0-9][A-Za-z0-9./_-]*$') {
    throw "SourceTag must be 'not tagged' or a valid tag name: $SourceTag"
}
$SourceTagIsGitReference = ($SourceTag -ne 'not tagged')
if ($SourceTagIsGitReference) {
    $sourceUrl = "https://github.com/CharlesPikachu/musicdl/tree/$SourceTag"
}
else {
    $sourceUrl = "https://github.com/CharlesPikachu/musicdl/tree/$Commit"
}

if (-not (Test-Path -LiteralPath $LockPath -PathType Leaf)) {
    throw "Lock file not found: $LockPath"
}

$lockFilePath = (Resolve-Path -LiteralPath $LockPath).ProviderPath
$backupPath = "$lockFilePath.pre-sync"
$tempPath = "$lockFilePath.tmp-sync"
$madeBackup = $false

if (-not $SkipBackup) {
    if (Test-Path -LiteralPath $backupPath) {
        throw "Backup already exists; resolve or remove it before continuing: $backupPath"
    }

    Copy-Item -LiteralPath $lockFilePath -Destination $backupPath
    $madeBackup = $true
}

try {
    $sourceBytes = [System.IO.File]::ReadAllBytes($lockFilePath)
    $hasUtf8Bom = ($sourceBytes.Length -ge 3 -and $sourceBytes[0] -eq 239 -and $sourceBytes[1] -eq 187 -and $sourceBytes[2] -eq 191)
    $lockEncoding = New-Object System.Text.UTF8Encoding($hasUtf8Bom)
    $lines = [System.IO.File]::ReadAllLines($lockFilePath)
    $updated = New-Object System.Collections.Generic.List[string]
    $insertAfterTagIndex = -1

    # Accept any casing, indentation, bullet marker, and spacing around the key or colon.
    $fieldPattern = '^(?<prefix>\s*(?:[-*+]\s+)?)(?<key>Project|Stable\s+version|Stable\s+source\s+tag|Commit|Source\s+URL|Last\s+reviewed)\s*:(?<value>.*)$'

    foreach ($line in $lines) {
        $newLine = $line
        $isTagLine = $false
        if ($line -match $fieldPattern) {
            $key = ($Matches['key'] -replace '\s+', ' ').ToLowerInvariant()
            $prefix = $Matches['prefix']
            $isTagLine = ($key -eq 'stable source tag')

            if ($key -eq 'project') {
                $newLine = "$prefix" + 'Project: ' + 'CharlesPikachu/musicdl'
            }
            elseif ($key -eq 'stable version') {
                $newLine = "$prefix" + 'Stable version: ' + $Version
            }
            elseif ($key -eq 'stable source tag') {
                $newLine = "$prefix" + 'Stable source tag: ' + $SourceTag
            }
            elseif ($key -eq 'commit') {
                $newLine = "$prefix" + 'Commit: ' + $Commit
            }
            elseif ($key -eq 'source url') {
                $newLine = "$prefix" + 'Source URL: ' + $sourceUrl
            }
            elseif ($key -eq 'last reviewed') {
                $newLine = "$prefix" + 'Last reviewed: ' + [System.DateTime]::UtcNow.ToString('yyyy-MM-dd', [System.Globalization.CultureInfo]::InvariantCulture)
            }
        }

        [void]$updated.Add($newLine)

        if ($isTagLine) {
            # The next list index is immediately after the stable source tag.
            $insertAfterTagIndex = $updated.Count
        }
    }

    $missingMetadata = @()
    $updatedText = $updated -join "`n"
    if ($updatedText -notmatch '(?m)^\s*(?:[-*+]\s+)?Commit\s*:') { $missingMetadata += 'Commit' }
    if ($updatedText -notmatch '(?m)^\s*(?:[-*+]\s+)?Source\s+URL\s*:') { $missingMetadata += 'Source URL' }

    if ($missingMetadata.Count -gt 0) {
        $newMetadata = @()
        foreach ($fieldName in $missingMetadata) {
            if ($fieldName -eq 'Commit') {
                $newMetadata += "- Commit: $Commit"
            }
            else {
                $newMetadata += "- Source URL: $sourceUrl"
            }
        }

        # Insert closest to the stable source tag. Add in reverse at the same index so
        # Commit precedes Source URL when both fields are absent.
        if ($insertAfterTagIndex -ge 0) {
            for ($index = $newMetadata.Count - 1; $index -ge 0; $index--) {
                $updated.Insert($insertAfterTagIndex, $newMetadata[$index])
            }
        }
        else {
            foreach ($line in $newMetadata) {
                $updated.Add($line)
            }
        }
    }

    if ([System.IO.File]::Exists($tempPath)) {
        Remove-Item -LiteralPath $tempPath -Force
    }
    [System.IO.File]::WriteAllLines($tempPath, $updated, $lockEncoding)
    Move-Item -LiteralPath $tempPath -Destination $lockFilePath -Force

    if ($madeBackup) {
        Remove-Item -LiteralPath $backupPath -Force
    }
}
catch {
    if ($madeBackup -and (Test-Path -LiteralPath $backupPath)) {
        Copy-Item -LiteralPath $backupPath -Destination $lockFilePath -Force
    }
    if ([System.IO.File]::Exists($tempPath)) {
        Remove-Item -LiteralPath $tempPath -Force
    }
    throw
}
