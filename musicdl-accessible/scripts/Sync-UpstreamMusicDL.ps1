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

function Resolve-UpstreamTagCommit {
    param([Parameter(Mandatory = $true)][string] $TagName)

    # This script is manual local tooling and intentionally does not use or log tokens.
    [System.Net.ServicePointManager]::SecurityProtocol = [System.Net.ServicePointManager]::SecurityProtocol -bor [System.Net.SecurityProtocolType]::Tls12
    $headers = @{
        'User-Agent' = 'musicdl-accessible-local-sync'
        'Accept'     = 'application/vnd.github+json'
    }
    $reference = Invoke-RestMethod -Uri "https://api.github.com/repos/CharlesPikachu/musicdl/git/ref/tags/$TagName" -Headers $headers -TimeoutSec 30

    if ($null -eq $reference -or $null -eq $reference.object -or [System.String]::IsNullOrWhiteSpace($reference.object.sha)) {
        throw "GitHub did not return a Git object for tag $TagName."
    }

    $objectSha = $reference.object.sha
    $objectType = $reference.object.type

    if ($objectType -eq 'commit') {
        return $objectSha
    }

    if ($objectType -eq 'tag') {
        # An annotated tag points to a tag object; peel it to its commit.
        $tagObject = Invoke-RestMethod -Uri "https://api.github.com/repos/CharlesPikachu/musicdl/git/tags/$objectSha" -Headers $headers -TimeoutSec 30
        if ($null -eq $tagObject -or $null -eq $tagObject.object -or $tagObject.object.type -ne 'commit' -or [System.String]::IsNullOrWhiteSpace($tagObject.object.sha)) {
            throw "GitHub did not return a commit for annotated tag $TagName."
        }
        return $tagObject.object.sha
    }

    throw "GitHub returned an unsupported object type for tag $TagName`: $objectType"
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

if ([System.String]::IsNullOrWhiteSpace($Commit)) {
    $Commit = Resolve-UpstreamTagCommit -TagName "v$Version"
    if ($Commit -notmatch '^[0-9a-fA-F]{40}$') {
        throw "Upstream tag v$Version did not resolve to a full Git commit SHA."
    }
    $Commit = $Commit.ToLowerInvariant()
}

$requirementsBackup = "$requirementsPath.pre-sync"
$lockBackup = "$lockPath.pre-sync"
if ((Test-Path -LiteralPath $requirementsBackup) -or (Test-Path -LiteralPath $lockBackup)) {
    throw "A previous sync backup exists. Resolve or remove it before continuing."
}

# Keep byte backups in memory as well, so rollback remains possible even if one
# on-disk backup has just been removed during a rare success-path cleanup error.
$requirementsBackupBytes = [System.IO.File]::ReadAllBytes($requirementsPath)
$lockBackupBytes = [System.IO.File]::ReadAllBytes($lockPath)
Copy-Item -LiteralPath $requirementsPath -Destination $requirementsBackup
Copy-Item -LiteralPath $lockPath -Destination $lockBackup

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

function Invoke-EngineRegressionTests {
    param(
        [Parameter(Mandatory = $true)][string] $PythonPath,
        [Parameter(Mandatory = $true)][string] $EngineRoot,
        [Parameter(Mandatory = $true)][string] $RequestedVersion
    )

    # musicdl 2.x configures an import-time file logger under the user log
    # directory. Use platformdirs' supported Windows path override for tests
    # so this manual sync cannot be blocked by, or write into, the user's real log.
    $previousPathOverride = $env:WIN_PD_OVERRIDE_LOCAL_APPDATA
    $isolationRoot = Join-Path $EngineRoot '.sync-upstream-home'
    if (Test-Path -LiteralPath $isolationRoot) {
        Remove-Item -LiteralPath $isolationRoot -Recurse -Force
    }
    New-Item -ItemType Directory -Path $isolationRoot -Force | Out-Null
    $isolationLog = Join-Path $isolationRoot 'zcjin\musicdl\Logs\musicdl.log'
    New-Item -ItemType Directory -Path (Split-Path -Parent $isolationLog) -Force | Out-Null
    New-Item -ItemType File -Path $isolationLog -Force | Out-Null

    Push-Location $EngineRoot
    try {
        $env:WIN_PD_OVERRIDE_LOCAL_APPDATA = [System.IO.Path]::GetFullPath($isolationRoot)
        & $PythonPath -m pytest -q
        if ($LASTEXITCODE -ne 0) {
            throw "Engine regression tests failed for musicdl $RequestedVersion with pytest exit code $LASTEXITCODE."
        }
    }
    finally {
        $env:WIN_PD_OVERRIDE_LOCAL_APPDATA = $previousPathOverride
        Pop-Location
        if (Test-Path -LiteralPath $isolationRoot) {
            try {
                Remove-Item -LiteralPath $isolationRoot -Recurse -Force
            }
            catch {
                Write-Warning "Could not remove test isolation directory: $isolationRoot"
            }
        }
    }
}

try {
    & $venvPython -m pip install --disable-pip-version-check "musicdl==$Version"
    if ($LASTEXITCODE -ne 0) {
        throw "musicdl $Version installation failed with pip exit code $LASTEXITCODE."
    }

    if (-not $SkipTests) {
        Invoke-EngineRegressionTests -PythonPath $venvPython -EngineRoot $engineRoot -RequestedVersion $Version

    }
    Update-RequirementsFile -Path $requirementsPath -RequestedVersion $Version
    & $lockUpdater -LockPath $lockPath -Version $Version -Commit $Commit -SkipBackup

    Remove-Item -LiteralPath $requirementsBackup -Force
    Remove-Item -LiteralPath $lockBackup -Force

    Write-Host "musicdl $Version is now the tested local lock version (commit $Commit)."
}
catch {
    $restoreError = $null
    try {
        Restore-SourceFile -Path $requirementsPath -BackupPath $requirementsBackup -BackupBytes $requirementsBackupBytes
        Restore-SourceFile -Path $lockPath -BackupPath $lockBackup -BackupBytes $lockBackupBytes
    }
    catch {
        $restoreError = $_
    }

    if ($null -ne $restoreError) {
        throw ("Original failure: {0}. Rollback failure: {1}" -f $_.Exception.Message, $restoreError.Exception.Message)
    }

    throw
}
