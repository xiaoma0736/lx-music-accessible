# Launches the local Engine MVP and the Windows Core MVP together.
# Close MusicDLAccessible normally, or press Ctrl+C in this console, to stop both processes.
# The finally block closes the desktop app first and then stops the engine process.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

function Stop-LaunchProcess {
    param(
        [System.Diagnostics.Process] $Process
    )

    if ($null -eq $Process) {
        return
    }

    try {
        if (-not $Process.HasExited) {
            $null = $Process.CloseMainWindow()
            if (-not $Process.WaitForExit(3000)) {
                & taskkill.exe /PID $Process.Id /T /F | Out-Null
                $null = $Process.WaitForExit(3000)
            }
        }
    }
    catch {
        # Cleanup is best-effort; do not replace an earlier launch/build failure.
    }
    finally {
        $Process.Dispose()
    }
}

$engineToken = $env:ENGINE_TOKEN
if ([string]::IsNullOrWhiteSpace($engineToken)) {
    Write-Host 'ENGINE_TOKEN is not set. Enter a local access token for this launch.'
    $secureToken = Read-Host -Prompt 'ENGINE_TOKEN' -AsSecureString
    $tokenPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureToken)
    try {
        $engineToken = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($tokenPointer)
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($tokenPointer)
    }
}

if ([string]::IsNullOrWhiteSpace($engineToken)) {
    throw 'ENGINE_TOKEN cannot be empty.'
}

$engineDirectory = Join-Path -Path $PSScriptRoot -ChildPath '..\engine'
$engineDirectory = [System.IO.Path]::GetFullPath($engineDirectory)
$enginePython = Join-Path -Path $engineDirectory -ChildPath '.venv\Scripts\python.exe'
$solutionPath = Join-Path -Path $PSScriptRoot -ChildPath 'WindowsCore.sln'

if (-not (Test-Path -LiteralPath $engineDirectory -PathType Container)) {
    throw "Engine directory not found: $engineDirectory"
}

if (Test-Path -LiteralPath $enginePython -PathType Leaf) {
    $pythonPath = $enginePython
}
else {
    $pythonCommand = Get-Command -Name 'python' -ErrorAction Stop
    $pythonPath = $pythonCommand.Source
}

if (-not (Test-Path -LiteralPath $solutionPath -PathType Leaf)) {
    throw "Desktop solution not found: $solutionPath"
}

Write-Host "Checking engine runtime: $pythonPath"
& $pythonPath -c "import sys, uvicorn, musicdl; print(sys.version)"
if ($LASTEXITCODE -ne 0) {
    throw "The selected Python runtime cannot import sys, uvicorn, and musicdl. Create musicdl-accessible\engine\.venv and install musicdl-accessible\engine\requirements-local.txt."
}

Write-Host "Building $solutionPath..."
& dotnet build $solutionPath --configuration Debug
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE."
}

$engineProcess = $null
$uiProcess = $null
try {
    Write-Host 'Starting local engine with uvicorn on http://127.0.0.1:8765...'
    $processStart = New-Object -TypeName System.Diagnostics.ProcessStartInfo
    $processStart.FileName = $pythonPath
    $processStart.Arguments = '-m uvicorn "engine.app:create_app" --factory --host 127.0.0.1 --port 8765'
    $processStart.WorkingDirectory = $engineDirectory
    $processStart.UseShellExecute = $false
    $processStart.CreateNoWindow = $false
    $processStart.EnvironmentVariables['ENGINE_TOKEN'] = $engineToken

    $engineProcess = New-Object -TypeName System.Diagnostics.Process
    $engineProcess.StartInfo = $processStart
    if (-not $engineProcess.Start()) {
        throw 'The engine process could not be started.'
    }

    Write-Host "Engine process started with PID $($engineProcess.Id). Waiting for /health..."
    $headers = @{ 'X-Engine-Token' = $engineToken }
    $engineReady = $false
    for ($attempt = 1; $attempt -le 60; $attempt++) {
        if ($engineProcess.HasExited) {
            throw "The engine process exited during startup with code $($engineProcess.ExitCode)."
        }

        try {
            $health = Invoke-RestMethod -Uri 'http://127.0.0.1:8765/health' -Headers $headers -TimeoutSec 2
            if ($health.status -eq 'ok') {
                $engineReady = $true
                break
            }
        }
        catch {
            # Startup can take several seconds; the loop reports failure below.
        }

        Start-Sleep -Milliseconds 500
    }

    if (-not $engineReady) {
        throw 'The engine did not become healthy within 30 seconds.'
    }

$appPath = Join-Path -Path ([Environment]::GetFolderPath('LocalApplicationData')) -ChildPath 'MusicDLAccessible\build\Debug\net48\MusicDLAccessible.exe'
    if (-not (Test-Path -LiteralPath $appPath -PathType Leaf)) {
        throw "MusicDLAccessible.exe not found: $appPath"
    }

    $previousZoneCheck = [Environment]::GetEnvironmentVariable('SEE_MASK_NOZONECHECKS', 'Process')
    $env:SEE_MASK_NOZONECHECKS = '1'
    try {
        $uiProcess = Start-Process -FilePath $appPath -WorkingDirectory (Split-Path -Parent $appPath) -PassThru
    }
    finally {
        if ($null -eq $previousZoneCheck) {
            Remove-Item -Path 'Env:SEE_MASK_NOZONECHECKS' -ErrorAction SilentlyContinue
        }
        else {
            $env:SEE_MASK_NOZONECHECKS = $previousZoneCheck
        }
    }

    Write-Host "MusicDLAccessible started with PID $($uiProcess.Id)."
    Write-Host 'Close the Windows app or press Ctrl+C here to stop the launcher safely.'

    $uiProcess.WaitForExit()
    if ($uiProcess.ExitCode -ne 0) {
        Write-Warning "MusicDLAccessible exited with code $($uiProcess.ExitCode)."
    }
}
finally {
    Write-Host 'Stopping the desktop and engine processes...'
    Stop-LaunchProcess -Process $uiProcess
    Stop-LaunchProcess -Process $engineProcess
    Write-Host 'Cleanup complete.'
}

