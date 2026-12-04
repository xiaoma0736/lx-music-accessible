param(
    [Parameter(Mandatory = $true)][string]$Destination,
    [string]$QishuiApiSource = "",
    [string]$QishuiApiCommit = "e409c10",
    [string]$NodeVersion = "20.18.1",
    [string]$NodeMirror = "https://nodejs.org/dist"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

$resolvedDestination = [System.IO.Path]::GetFullPath($Destination)
$vendorRoot = [System.IO.Path]::GetFullPath((Join-Path $resolvedDestination "vendor\qishui"))
$destinationPrefix = $resolvedDestination.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
if (-not $vendorRoot.StartsWith($destinationPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "vendor root must stay inside destination: $vendorRoot"
}

$requiredFiles = @(
    "node.exe",
    ".env",
    "app.js",
    "server.js",
    "qishui-signer.cjs",
    "package.json",
    "LICENSE",
    "THIRD_PARTY_NOTICES.md",
    "QISHUI_API_VERSION",
    "module\api_capabilities.js",
    "module\audio_decrypt.js",
    "module\audio_info.js",
    "module\auth_me.js",
    "module\auth_qrcode.js",
    "module\auth_qrcode_status.js",
    "module\search_mixed.js",
    "module\track_detail.js",
    "src\audioDecryptor.js",
    "src\capabilities.js",
    "src\config.js",
    "src\http.js",
    "src\qishuiClient.js",
    "src\response.js",
    "node_modules\express\package.json",
    "node_modules\dotenv\package.json"
)

function Assert-File([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Qishui runtime staging failed, missing file: $Path"
    }
}

function Get-PackageRepositoryUrl($Repository) {
    if ($Repository -is [string]) { return $Repository }
    if ($Repository -and $Repository.url) { return [string]$Repository.url }
    return ""
}

# 1) Prepare a reproducible qishui-api source checkout.
$apiSource = $QishuiApiSource
if ([string]::IsNullOrWhiteSpace($apiSource)) {
    $apiSource = Join-Path $env:TEMP "lxmusic-qishui-api"
    if (Test-Path -LiteralPath (Join-Path $apiSource ".git")) {
        $commitArgument = "$QishuiApiCommit^" + "{commit}"
        git -C $apiSource cat-file -e $commitArgument 2>$null
        if ($LASTEXITCODE -ne 0) {
            git -C $apiSource fetch --quiet origin main
            if ($LASTEXITCODE -ne 0) { throw "git fetch failed for qishui-api." }
            git -C $apiSource cat-file -e $commitArgument 2>$null
            if ($LASTEXITCODE -ne 0) { throw "qishui-api commit is unavailable: $QishuiApiCommit." }
        }
        git -C $apiSource checkout --quiet --force $QishuiApiCommit
        if ($LASTEXITCODE -ne 0) { throw "git checkout failed for qishui-api commit $QishuiApiCommit." }
    }
    else {
        if (Test-Path -LiteralPath $apiSource) {
            Remove-Item -LiteralPath $apiSource -Recurse -Force
        }
        git clone --quiet https://github.com/guowenye/qishui-api $apiSource
        if ($LASTEXITCODE -ne 0) { throw "git clone failed for qishui-api." }
        git -C $apiSource checkout --quiet --force $QishuiApiCommit
        if ($LASTEXITCODE -ne 0) { throw "git checkout failed for qishui-api commit $QishuiApiCommit." }
    }
    $sourceCommit = git -C $apiSource rev-parse --verify ($QishuiApiCommit + "^0")
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($sourceCommit)) {
        throw "Unable to resolve qishui-api source commit: $QishuiApiCommit."
    }
}
else {
    if (-not (Test-Path -LiteralPath (Join-Path $apiSource ".git"))) {
        throw "QishuiApiSource must be a git checkout so its source commit can be verified: $apiSource"
    }
    $sourceCommit = git -C $apiSource rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($sourceCommit)) {
        throw "Unable to verify qishui-api source commit for $apiSource."
    }
    if ($sourceCommit -ne $QishuiApiCommit -and $sourceCommit -notmatch "^$QishuiApiCommit[0-9a-f]{0,40}$") {
        throw "qishui-api source commit mismatch. Expected $QishuiApiCommit; found $sourceCommit."
    }
}

if (-not (Test-Path -LiteralPath (Join-Path $apiSource "server.js") -PathType Leaf)) {
    throw "qishui-api source is invalid: $apiSource"
}
$licenseSource = Join-Path $apiSource "LICENSE"
if (-not (Test-Path -LiteralPath $licenseSource -PathType Leaf)) {
    throw "qishui-api LICENSE is missing; refusing to distribute vendored source."
}

# 2) Install production dependencies (build machine needs Node >= 18 and npm on PATH).
Push-Location $apiSource
try {
    npm ci --omit=dev --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw "npm ci failed for qishui-api." }
}
finally {
    Pop-Location
}

# 3) Download, verify, and cache node.exe (win-x64).
$nodeZipName = "node-v$NodeVersion-win-x64.zip"
$nodeCacheDir = Join-Path $env:TEMP "lxmusic-node-cache"
New-Item -ItemType Directory -Force -Path $nodeCacheDir | Out-Null
$nodeZipPath = Join-Path $nodeCacheDir $nodeZipName
if (-not (Test-Path -LiteralPath $nodeZipPath -PathType Leaf)) {
    Invoke-WebRequest -Uri "$NodeMirror/v$NodeVersion/$nodeZipName" -OutFile $nodeZipPath
}
$checksumText = Invoke-WebRequest -Uri "$NodeMirror/v$NodeVersion/SHASUMS256.txt" -UseBasicParsing
$checksumLine = ($checksumText.Content -split "\r?\n" |
    Where-Object { $_.EndsWith("  $nodeZipName") } |
    Select-Object -First 1)
if (-not $checksumLine) { throw "Official Node checksum was not found for $nodeZipName." }
$expectedNodeHash = ($checksumLine -split '\s+')[0].ToLowerInvariant()
if ($expectedNodeHash -notmatch '^[0-9a-f]{64}$') { throw "Invalid official Node checksum for $nodeZipName." }
$actualNodeHash = (Get-FileHash -LiteralPath $nodeZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actualNodeHash -ne $expectedNodeHash) {
    throw "Node archive checksum mismatch. Expected $expectedNodeHash; found $actualNodeHash."
}

# 4) Assemble vendor\qishui (rebuild the directory).
if (Test-Path -LiteralPath $vendorRoot) {
    Remove-Item -LiteralPath $vendorRoot -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $vendorRoot | Out-Null

Add-Type -AssemblyName System.IO.Compression.FileSystem
$nodeArchive = [System.IO.Compression.ZipFile]::OpenRead($nodeZipPath)
try {
    $entryPrefix = "node-v$NodeVersion-win-x64/"
    $nodeEntry = $nodeArchive.Entries |
        Where-Object { $_.FullName -eq ($entryPrefix + "node.exe") } |
        Select-Object -First 1
    if (-not $nodeEntry) { throw "node.exe not found in $nodeZipName" }
    [System.IO.Compression.ZipFileExtensions]::ExtractToFile($nodeEntry, (Join-Path $vendorRoot "node.exe"), $true)
}
finally {
    $nodeArchive.Dispose()
}

foreach ($item in @("server.js", "app.js", "package.json", "src", "module")) {
    $sourcePath = Join-Path $apiSource $item
    if (Test-Path -LiteralPath $sourcePath) {
        Copy-Item -LiteralPath $sourcePath -Destination $vendorRoot -Recurse -Force
    }
}
Copy-Item -LiteralPath (Join-Path $apiSource "node_modules") -Destination $vendorRoot -Recurse -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "qishui-signer\qishui-signer.cjs") -Destination (Join-Path $vendorRoot "qishui-signer.cjs") -Force
Copy-Item -LiteralPath $licenseSource -Destination (Join-Path $vendorRoot "LICENSE") -Force
Set-Content -LiteralPath (Join-Path $vendorRoot "QISHUI_API_VERSION") -Value $sourceCommit -Encoding ascii

# 5) Generate third-party notices from the production dependency tree.
$packageJsonPaths = @(
    Get-ChildItem -LiteralPath (Join-Path $apiSource "node_modules") -Recurse -Filter package.json -File |
        Where-Object { $_.FullName -notmatch '\\node_modules\\[^\\]+\\node_modules\\' } |
        Select-Object -ExpandProperty FullName
)
$noticeLines = @(
    "# qishui-api third-party notices",
    "",
    "Generated for qishui-api commit $sourceCommit at $((Get-Date).ToUniversalTime().ToString('u')).",
    ""
)
foreach ($packageJsonPath in ($packageJsonPaths | Sort-Object)) {
    try { $package = Get-Content -LiteralPath $packageJsonPath -Raw | ConvertFrom-Json } catch { continue }
    if (-not $package -or -not $package.name) { continue }
    $noticeLines += "## $($package.name) $($package.version)"
    $noticeLines += "- License: $($package.license)"
    $repositoryUrl = Get-PackageRepositoryUrl $package.repository
    if ($repositoryUrl) { $noticeLines += "- Repository: $repositoryUrl" }
    if ($package.homepage) { $noticeLines += "- Homepage: $($package.homepage)" }
    $noticeLines += ""
}
Set-Content -LiteralPath (Join-Path $vendorRoot "THIRD_PARTY_NOTICES.md") -Value $noticeLines -Encoding UTF8

# 6) Runtime .env (loopback only plus the playback fallback download allowlist).
$envLines = @(
    "HOST=127.0.0.1",
    "QISHUI_DOWNLOAD_ALLOWED_HOSTS=douyin.com,douyinvod.com,bytedance.com,bytecdn.cn,zjcdn.com,muscdn.com,snssdk.com"
)
Set-Content -LiteralPath (Join-Path $vendorRoot ".env") -Value $envLines -Encoding ascii

# 7) Assert critical files and source metadata.
foreach ($relativePath in $requiredFiles) {
    Assert-File (Join-Path $vendorRoot $relativePath)
}
$recordedCommit = Get-Content -LiteralPath (Join-Path $vendorRoot "QISHUI_API_VERSION") -Raw
if ($recordedCommit.Trim() -ne $sourceCommit) {
    throw "Qishui API version marker does not match resolved source commit."
}

Write-Host "Qishui runtime staged: $vendorRoot (commit $sourceCommit)"
