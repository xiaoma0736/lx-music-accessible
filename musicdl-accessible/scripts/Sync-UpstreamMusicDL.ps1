[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string] $Version,
    [string] $Commit,
    [switch] $SkipTests
)

$ErrorActionPreference = 'Stop'

if ($Version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
    throw "Version must be semantic MAJOR.MINOR.PATCH (for example 2.14.0): $Version"
}

if (-not [System.String]::IsNullOrWhiteSpace($Commit)) {
    if ($Commit -notmatch '^[0-9a-fA-F]{40}$') {
        throw "Commit must be a full 40-character Git SHA: $Commit"
    }
    $Commit = $Commit.ToLowerInvariant()
}

$root = Split-Path -Parent $PSScriptRoot
$engineRoot = Join-Path $root 'engine'
$requirementsPath = Join-Path $engineRoot 'requirements-local.txt'
$lockPath = Join-Path $engineRoot 'UPSTREAM.md'
$venvPython = Join-Path $engineRoot '.venv\Scripts\python.exe'
$lockUpdater = Join-Path $PSScriptRoot 'Update-UpstreamLock.ps1'

if (-not (Test-Path -LiteralPath $venvPython -PathType Leaf)) {
    throw "Engine virtual environment not found: $venvPython"
}
if (-not (Test-Path -LiteralPath $requirementsPath -PathType Leaf)) {
    throw "Engine requirements file not found: $requirementsPath"
}
if (-not (Test-Path -LiteralPath $lockPath -PathType Leaf)) {
    throw "Engine upstream lock file not found: $lockPath"
}
if (-not (Test-Path -LiteralPath $lockUpdater -PathType Leaf)) {
    throw "Upstream lock updater not found: $lockUpdater"
}

[System.Net.ServicePointManager]::SecurityProtocol = [System.Net.ServicePointManager]::SecurityProtocol -bor [System.Net.SecurityProtocolType]::Tls12

function Get-GitHubHeaders {
    # Manual local tooling intentionally does not use or log tokens.
    @{
        'User-Agent' = 'musicdl-accessible-local-sync'
        'Accept'     = 'application/vnd.github+json'
    }
}

function Test-GitHubNotFound {
    param([Parameter(Mandatory = $true)]$ErrorRecord)

    $response = $ErrorRecord.Exception.Response
    if ($null -ne $response -and $null -ne $response.StatusCode) {
        return ([int]$response.StatusCode -eq 404)
    }
    return ($ErrorRecord.Exception.Message -match '\(404\)')
}

function Get-CommittedSourceVersion {
    param([Parameter(Mandatory = $true)][string] $CommitSha)

    $source = Invoke-RestMethod -Uri "https://raw.githubusercontent.com/CharlesPikachu/musicdl/$CommitSha/musicdl/__init__.py" -Headers (Get-GitHubHeaders) -TimeoutSec 30
    $match = [regex]::Match([System.String]$source, '(?m)^\s*__version__\s*=\s*[''"]([^''"]+)[''"]\s*$')
    if (-not $match.Success) {
        throw "musicdl/__init__.py at commit $CommitSha does not contain a readable __version__ value."
    }
    return $match.Groups[1].Value
}

function Confirm-UpstreamCommitVersion {
    param(
        [Parameter(Mandatory = $true)][string] $CommitSha,
        [Parameter(Mandatory = $true)][string] $RequestedVersion
    )

    # This request also proves that the explicit SHA exists upstream.
    $commit = Invoke-RestMethod -Uri "https://api.github.com/repos/CharlesPikachu/musicdl/commits/$CommitSha" -Headers (Get-GitHubHeaders) -TimeoutSec 30
    if ($null -eq $commit -or [System.String]::IsNullOrWhiteSpace($commit.sha)) {
        throw "GitHub did not return commit $CommitSha."
    }

    $sourceVersion = Get-CommittedSourceVersion -CommitSha $CommitSha
    if ($sourceVersion -ne $RequestedVersion) {
        throw "Upstream commit $CommitSha reports musicdl version $sourceVersion, not the requested $RequestedVersion."
    }
}

function Get-GitHubCommitDetail {
    param(
        [Parameter(Mandatory = $true)][string] $CommitSha,
        [Parameter(Mandatory = $true)][System.Collections.Hashtable] $Cache
    )

    if (-not $Cache.ContainsKey($CommitSha)) {
        $Cache[$CommitSha] = Invoke-RestMethod -Uri "https://api.github.com/repos/CharlesPikachu/musicdl/commits/$CommitSha" -Headers (Get-GitHubHeaders) -TimeoutSec 30
    }
    return $Cache[$CommitSha]
}

function Find-UntaggedReleaseCommit {
    param([Parameter(Mandatory = $true)][string] $RequestedVersion)

    # Identify a release by its version-bump diff, not by an assumed Git tag.
    # Cache commit details because repeated patch/raw inspection would otherwise
    # consume avoidable GitHub API quota.
    $encodedPath = [System.Uri]::EscapeDataString('musicdl/__init__.py')
    $candidates = New-Object System.Collections.Generic.List[object]
    $commitCache = @{}

    for ($page = 1; $page -le 10; $page++) {
        $pageCommits = Invoke-RestMethod -Uri "https://api.github.com/repos/CharlesPikachu/musicdl/commits?path=$encodedPath&per_page=100&page=$page" -Headers (Get-GitHubHeaders) -TimeoutSec 30
        if ($null -eq $pageCommits) {
            $pageCommits = @()
        }

        foreach ($candidate in $pageCommits) {
            if ($null -eq $candidate -or [System.String]::IsNullOrWhiteSpace($candidate.sha)) {
                continue
            }
            if (-not @($candidates | Where-Object { $_.sha -eq $candidate.sha })) {
                $message = ''
                if ($null -ne $candidate.commit -and $null -ne $candidate.commit.message) {
                    $message = [System.String]$candidate.commit.message
                }
                [void]$candidates.Add([pscustomobject]@{
                    Sha = $candidate.sha
                    Message = $message
                })
            }
        }

        if ($pageCommits.Count -lt 100) {
            break
        }
    }

    if ($candidates.Count -eq 0) {
        throw "No upstream commits were found for musicdl/__init__.py while resolving untagged musicdl $RequestedVersion."
    }

    # Inspect likely release-bump commits before spending requests on the full list.
    $messagePattern = '(?i)bump to musicdl\s+v' + [regex]::Escape($RequestedVersion) + '(?![0-9])'
    $orderedCandidates = New-Object System.Collections.Generic.List[object]
    foreach ($candidate in $candidates) {
        if ($candidate.Message -match $messagePattern) {
            [void]$orderedCandidates.Add($candidate)
        }
    }
    foreach ($candidate in $candidates) {
        if (-not @($orderedCandidates | Where-Object { $_.sha -eq $candidate.sha })) {
            [void]$orderedCandidates.Add($candidate)
        }
    }

    $addedPattern = '(?m)^\+__version__\s*=\s*[''"]' + [regex]::Escape($RequestedVersion) + '[''"]\s*$'
    $removedPattern = '(?m)^-__version__\s*=\s*[''"]([^''"\r\n]+)[''"]\s*$'

    foreach ($candidate in $orderedCandidates) {
        $detail = Get-GitHubCommitDetail -CommitSha $candidate.Sha -Cache $commitCache
        if ($null -eq $detail.files) {
            continue
        }

        $versionFile = $detail.files | Where-Object { $_.filename -eq 'musicdl/__init__.py' } | Select-Object -First 1
        if ($null -eq $versionFile -or [System.String]::IsNullOrWhiteSpace($versionFile.patch)) {
            continue
        }

        $removedMatch = [regex]::Match([System.String]$versionFile.patch, $removedPattern)
        $oldVersion = if ($removedMatch.Success) { $removedMatch.Groups[1].Value } else { '' }
        if ([System.String]::IsNullOrEmpty($oldVersion) -or $oldVersion -eq $RequestedVersion) {
            continue
        }
        if ([regex]::IsMatch([System.String]$versionFile.patch, $addedPattern)) {
            $sourceVersion = Get-CommittedSourceVersion -CommitSha $candidate.Sha
            if ($sourceVersion -eq $RequestedVersion) {
                return $candidate.Sha
            }
        }
    }

    throw ("No verified upstream commit changes musicdl/__init__.py __version__ to exactly {0}. Inspected {1} commit(s); provide a verified -Commit or retry when GitHub access is available." -f $RequestedVersion, $orderedCandidates.Count)
}

function Resolve-UpstreamSource {
    param([Parameter(Mandatory = $true)][string] $RequestedVersion)

    # Prefer an actual Git tag. Only a 404 falls through to release metadata and
    # then to the version-bump commit search; other HTTP errors are surfaced.
    $tagLookupNotFound = $false
    try {
        $reference = Invoke-RestMethod -Uri "https://api.github.com/repos/CharlesPikachu/musicdl/git/ref/tags/v$RequestedVersion" -Headers (Get-GitHubHeaders) -TimeoutSec 30
        if ($null -eq $reference -or $null -eq $reference.object -or [System.String]::IsNullOrWhiteSpace($reference.object.sha)) {
            throw "GitHub did not return a Git object for tag v$RequestedVersion."
        }

        $commitSha = $reference.object.sha
        if ($reference.object.type -eq 'tag') {
            $tagObject = Invoke-RestMethod -Uri "https://api.github.com/repos/CharlesPikachu/musicdl/git/tags/$commitSha" -Headers (Get-GitHubHeaders) -TimeoutSec 30
            if ($null -eq $tagObject -or $null -eq $tagObject.object -or $tagObject.object.type -ne 'commit' -or [System.String]::IsNullOrWhiteSpace($tagObject.object.sha)) {
                throw "GitHub did not return a commit for annotated tag v$RequestedVersion."
            }
            $commitSha = $tagObject.object.sha
        }
        elseif ($reference.object.type -ne 'commit') {
            throw "GitHub returned an unsupported object type for tag v$RequestedVersion`: $($reference.object.type)"
        }

        return [pscustomobject]@{
            Commit = $commitSha.ToLowerInvariant()
            SourceTag = "v$RequestedVersion"
        }
    }
    catch {
        if (-not (Test-GitHubNotFound -ErrorRecord $_)) {
            throw
        }
        $tagLookupNotFound = $true
    }

    # Some projects model releases without retaining conventional Git tag refs.
    if ($tagLookupNotFound) {
        try {
            $release = Invoke-RestMethod -Uri "https://api.github.com/repos/CharlesPikachu/musicdl/releases/tags/v$RequestedVersion" -Headers (Get-GitHubHeaders) -TimeoutSec 30
            $releaseSha = [System.String]$release.target_commitish
            if ($releaseSha -match '^[0-9a-fA-F]{40}$') {
                return [pscustomobject]@{
                    Commit = $releaseSha.ToLowerInvariant()
                    SourceTag = [System.String]$release.tag_name
                }
            }
        }
        catch {
            if (-not (Test-GitHubNotFound -ErrorRecord $_)) {
                throw
            }
        }
    }

    $commitSha = Find-UntaggedReleaseCommit -RequestedVersion $RequestedVersion
    return [pscustomobject]@{
        Commit = $commitSha.ToLowerInvariant()
        SourceTag = 'not tagged'
    }
}

function Update-RequirementsFile {
    param(
        [Parameter(Mandatory = $true)][string] $Path,
        [Parameter(Mandatory = $true)][string] $RequestedVersion
    )

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $lines = [System.IO.File]::ReadAllLines($Path)
    $updated = New-Object System.Collections.Generic.List[string]
    $pinPattern = '^(?<indent>\s*)musicdl\s*==\s*(?<spec>[^\s#]+)(?<suffix>\s*(?:#.*)?)$'
    $foundPin = $false

    foreach ($line in $lines) {
        if (-not $foundPin -and $line -match $pinPattern) {
            $updated.Add(($Matches['indent'] + "musicdl==$RequestedVersion" + $Matches['suffix']))
            $foundPin = $true
        }
        else {
            $updated.Add($line)
        }
    }

    if (-not $foundPin) {
        $updated.Add("musicdl==$RequestedVersion")
    }

    [System.IO.File]::WriteAllLines($Path, $updated, $utf8NoBom)
}

function Get-EngineSyncArtifacts {
    param([Parameter(Mandatory = $true)][string] $EnginePath)

    $patterns = @('*.pre-sync', '*.tmp-sync', '.sync-upstream-home', 'pytest-of-*')
    $items = @(Get-ChildItem -LiteralPath $EnginePath -Force)
    return @($items | Where-Object {
        $name = $_.Name
        @($patterns | Where-Object { $name -like $_ }).Count -gt 0
    })
}

function Assert-EngineArtifactsAbsent {
    param([Parameter(Mandatory = $true)][string] $EnginePath)

    $artifacts = Get-EngineSyncArtifacts -EnginePath $EnginePath
    if ($artifacts.Count -gt 0) {
        $names = ($artifacts | ForEach-Object { $_.Name }) -join ', '
        throw "Sync artifacts remain inside the engine directory: $names"
    }
}

function Invoke-EngineRegressionTests {
    param(
        [Parameter(Mandatory = $true)][string] $PythonPath,
        [Parameter(Mandatory = $true)][string] $EnginePath,
        [Parameter(Mandatory = $true)][string] $WorkRoot,
        [Parameter(Mandatory = $true)][string] $RequestedVersion
    )

    # Keep pytest's basetemp and musicdl's import-time log directory outside the
    # engine checkout. The platformdirs override avoids writing the user's real log.
    $pytestBase = Join-Path $WorkRoot 'pytest'
    $isolationRoot = Join-Path $WorkRoot 'platformdirs'
    $previousPathOverride = $env:WIN_PD_OVERRIDE_LOCAL_APPDATA
    $previousPytestTempRoot = $env:PYTEST_DEBUG_TEMPROOT

    New-Item -ItemType Directory -Path $pytestBase -Force | Out-Null
    New-Item -ItemType Directory -Path $isolationRoot -Force | Out-Null
    $isolationLog = Join-Path $isolationRoot 'zcjin\musicdl\Logs\musicdl.log'
    New-Item -ItemType Directory -Path (Split-Path -Parent $isolationLog) -Force | Out-Null
    New-Item -ItemType File -Path $isolationLog -Force | Out-Null

    Push-Location $EnginePath
    try {
        $env:WIN_PD_OVERRIDE_LOCAL_APPDATA = [System.IO.Path]::GetFullPath($isolationRoot)
        $env:PYTEST_DEBUG_TEMPROOT = [System.IO.Path]::GetFullPath($WorkRoot)
        & $PythonPath -m pytest -q --basetemp $pytestBase
        if ($LASTEXITCODE -ne 0) {
            throw "Engine regression tests failed for musicdl $RequestedVersion with pytest exit code $LASTEXITCODE."
        }
    }
    finally {
        $env:WIN_PD_OVERRIDE_LOCAL_APPDATA = $previousPathOverride
        $env:PYTEST_DEBUG_TEMPROOT = $previousPytestTempRoot
        Pop-Location
        if (Test-Path -LiteralPath $WorkRoot) {
            Remove-Item -LiteralPath $WorkRoot -Recurse -Force
        }
    }
}

if ([System.String]::IsNullOrWhiteSpace($Commit)) {
    $source = Resolve-UpstreamSource -RequestedVersion $Version
    $Commit = $source.Commit
    $SourceTag = [System.String]$source.SourceTag
}
else {
    $SourceTag = 'not tagged'
}

if ($Commit -notmatch '^[0-9a-fA-F]{40}$') {
    throw "Upstream resolution did not produce a full Git commit SHA for v$Version."
}
$Commit = $Commit.ToLowerInvariant()

# This covers both explicit commits and commits selected by the resolver.
Confirm-UpstreamCommitVersion -CommitSha $Commit -RequestedVersion $Version

$requirementsBackup = "$requirementsPath.pre-sync"
$lockBackup = "$lockPath.pre-sync"
$preExistingArtifacts = Get-EngineSyncArtifacts -EnginePath $engineRoot
if ($preExistingArtifacts.Count -gt 0) {
    $names = ($preExistingArtifacts | ForEach-Object { $_.Name }) -join ', '
    throw "Remove existing engine sync artifacts before syncing: $names"
}
if ((Test-Path -LiteralPath $requirementsBackup) -or (Test-Path -LiteralPath $lockBackup)) {
    throw "A previous sync backup exists. Resolve or remove it before continuing."
}

# Keep byte backups in memory as well, so rollback remains possible even if one
# on-disk backup has just been removed during the success-path artifact check.
$requirementsBackupBytes = [System.IO.File]::ReadAllBytes($requirementsPath)
$lockBackupBytes = [System.IO.File]::ReadAllBytes($lockPath)
Copy-Item -LiteralPath $requirementsPath -Destination $requirementsBackup
Copy-Item -LiteralPath $lockPath -Destination $lockBackup

function Restore-PreviousEngineDependency {
    param(
        [Parameter(Mandatory = $true)][string] $RequirementsPath
    )

    # Tests may have installed a candidate in the venv. The source files above
    # describe the previous stable lock, so make the installed package match it.
    & $venvPython -m pip install --disable-pip-version-check -r $RequirementsPath
    if ($LASTEXITCODE -ne 0) {
        throw "Could not restore the previous pinned musicdl version."
    }
}

function Restore-SourceFile {
    param(
        [Parameter(Mandatory = $true)][string] $Path,
        [Parameter(Mandatory = $true)][string] $BackupPath,
        [AllowNull()][byte[]] $BackupBytes
    )

    if (Test-Path -LiteralPath $BackupPath -PathType Leaf) {
        Copy-Item -LiteralPath $BackupPath -Destination $Path -Force
    }
    elseif ($null -ne $BackupBytes) {
        [System.IO.File]::WriteAllBytes($Path, $BackupBytes)
    }
}

try {
    & $venvPython -m pip install --disable-pip-version-check "musicdl==$Version"
    if ($LASTEXITCODE -ne 0) {
        throw "musicdl $Version installation failed with pip exit code $LASTEXITCODE."
    }

    if (-not $SkipTests) {
        $syncWorkRoot = Join-Path $root ('.sync-upstream-work-' + [Guid]::NewGuid().ToString('N'))
        Invoke-EngineRegressionTests -PythonPath $venvPython -EnginePath $engineRoot -WorkRoot $syncWorkRoot -RequestedVersion $Version
        if (Test-Path -LiteralPath $syncWorkRoot) {
            throw "Sync temporary work root was not removed: $syncWorkRoot"
        }
    }

    Update-RequirementsFile -Path $requirementsPath -RequestedVersion $Version
    & $lockUpdater -LockPath $lockPath -Version $Version -Commit $Commit -SourceTag $SourceTag -SkipBackup

    Remove-Item -LiteralPath $requirementsBackup -Force
    Remove-Item -LiteralPath $lockBackup -Force
    Assert-EngineArtifactsAbsent -EnginePath $engineRoot

    if ($SourceTag -eq 'not tagged') {
        Write-Host "musicdl $Version is now the tested local lock version (untagged commit $Commit)."
    }
    else {
        Write-Host "musicdl $Version is now the tested local lock version (tag $($SourceTag), commit $Commit)."
    }
}
catch {
    $restoreError = $null
    try {
        Restore-SourceFile -Path $requirementsPath -BackupPath $requirementsBackup -BackupBytes $requirementsBackupBytes
        Restore-SourceFile -Path $lockPath -BackupPath $lockBackup -BackupBytes $lockBackupBytes
        Restore-PreviousEngineDependency -RequirementsPath $requirementsPath
    }
    catch {
        $restoreError = $_
    }

    if ($null -ne $restoreError) {
        throw ("Original failure: {0}. Rollback failure: {1}" -f $_.Exception.Message, $restoreError.Exception.Message)
    }

    throw
}
