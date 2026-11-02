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
                Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue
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
    throw 'ENGINE_TOKEN environment variable is required.'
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

    Start-Sleep -Milliseconds 500
    if ($engineProcess.HasExited) {
        throw "The engine process exited during startup with code $($engineProcess.ExitCode)."
    }
    Write-Host "Engine process started with PID $($engineProcess.Id)."

    Write-Host "Building $solutionPath..."
    & dotnet build $solutionPath --configuration Debug
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build failed with exit code $LASTEXITCODE."
    }

    $appPath = Join-Path -Path $PSScriptRoot -ChildPath 'src\Desktop.UI\bin\Debug\net48\MusicDLAccessible.exe'
    if (-not (Test-Path -LiteralPath $appPath -PathType Leaf)) {
        throw "MusicDLAccessible.exe not found: $appPath"
    }

    $uiProcess = Start-Process -FilePath $appPath -WorkingDirectory (Split-Path -Parent $appPath) -PassThru
    Write-Host "MusicDLAccessible started with PID $($uiProcess.Id)."
    Write-Host 'Close the Windows app or press Ctrl+C here to stop the launcher safely.'

    $uiProcess.WaitForExit()
}
finally {
    Write-Host 'Stopping the desktop and engine processes...'
    Stop-LaunchProcess -Process $uiProcess
    Stop-LaunchProcess -Process $engineProcess
    Write-Host 'Cleanup complete.'
}
