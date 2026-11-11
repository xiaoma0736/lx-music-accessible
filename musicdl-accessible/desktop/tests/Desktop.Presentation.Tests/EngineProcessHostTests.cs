using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Desktop.UI.EngineRuntime;
using Desktop.UI.Settings;
using Xunit;

public sealed class EngineProcessHostTests
{
    private sealed class FakeHandle : IEngineProcessHandle
    {
        public bool HasExited { get; private set; }

        public int KillCallCount { get; private set; }

        public bool LastKillEntireProcessTree { get; private set; }

        public FakeHandle()
            : this(false)
        {
        }

        public FakeHandle(bool hasExited)
        {
            HasExited = hasExited;
        }

        public void Kill(bool entireProcessTree)
        {
            KillCallCount++;
            LastKillEntireProcessTree = entireProcessTree;
            HasExited = true;
        }
    }

    private sealed class TransientExitHandle : IEngineProcessHandle
    {
        private bool _exited;
        public int KillCallCount { get; private set; }
        public bool HasExited { get { return _exited; } }
        public void MarkExited() { _exited = true; }
        public void Kill(bool entireProcessTree) { KillCallCount++; _exited = true; }
    }

    private sealed class FakeHealthProber : IHealthProber
    {
        public bool IsHealthyResult { get; set; }

        public Queue<bool> IsHealthyResults { get; } = new Queue<bool>();

        public int ProbeCallCount { get; private set; }

        public Action OnProbe { get; set; }

        public bool IsHealthy(string baseUrl, string token)
        {
            ProbeCallCount++;
            if (IsHealthyResults.Count > 0)
            {
                IsHealthyResult = IsHealthyResults.Dequeue();
            }

            if (OnProbe != null)
            {
                OnProbe();
            }

            return IsHealthyResult;
        }
    }

    private sealed class RecordingRunner : IProcessRunner
    {
        public List<ProcessStartInfo> Started { get; } = new List<ProcessStartInfo>();

        public Queue<int> RunExitCodes { get; } = new Queue<int>();

        public List<IEngineProcessHandle> HandlesToReturn { get; } = new List<IEngineProcessHandle>();

        public IEngineProcessHandle HandleToReturn { get; set; }

        public void Run(ProcessStartInfo startInfo, Action<string> report)
        {
            Started.Add(startInfo);
            int exitCode = RunExitCodes.Count > 0 ? RunExitCodes.Dequeue() : 0;
            if (exitCode != 0)
            {
                throw new InvalidOperationException("Download probe failed with exit code " + exitCode + ".");
            }
        }

        public IEngineProcessHandle Start(ProcessStartInfo startInfo, Action<string> report)
        {
            Started.Add(startInfo);
            if (HandlesToReturn.Count > 0)
            {
                IEngineProcessHandle handle = HandlesToReturn[0];
                HandlesToReturn.RemoveAt(0);
                return handle;
            }

            if (HandleToReturn != null)
            {
                return HandleToReturn;
            }

            return new FakeHandle(true);
        }
    }

    [Fact]
    public void Prepare_RunsPortablePythonPreparation()
    {
        RecordingRunner runner = new RecordingRunner();
        AppSettings settings = new AppSettings();
        EngineProcessHost host = new EngineProcessHost(settings, runner);

        host.Prepare(message => { });

        Assert.EndsWith("python.exe", runner.Started[0].FileName, StringComparison.Ordinal);
        Assert.Contains("scripts.prepare_engine", runner.Started[runner.Started.Count - 1].Arguments);
    }

    [Fact]
    public void StartOwned_ReusesHealthyExistingEngineWithoutStartingAnother()
    {
        RecordingRunner runner = new RecordingRunner();
        AppSettings settings = new AppSettings
        {
            BaseUrl = "http://127.0.0.1:8765",
            Token = "secret-token"
        };
        FakeHealthProber prober = new FakeHealthProber();
        prober.IsHealthyResults.Enqueue(true);
        runner.HandleToReturn = new FakeHandle(false);
        EngineProcessHost host = new EngineProcessHost(settings, runner, prober);

        List<string> reported = new List<string>();
        host.StartOwned(reported.Add);

        Assert.Equal(1, prober.ProbeCallCount);
        Assert.DoesNotContain(
            runner.Started,
            startInfo => startInfo.Arguments.IndexOf("uvicorn", StringComparison.Ordinal) >= 0);
        Assert.Contains("本地引擎已在运行", string.Join(Environment.NewLine, reported));
    }
    [Fact]
    public void StartOwned_PassesTokenThroughEnvironmentNotArguments()
    {
        RecordingRunner runner = new RecordingRunner();
        AppSettings settings = new AppSettings { Token = "secret-token" };
        EngineProcessHost host = new EngineProcessHost(settings, runner);

        Assert.Throws<InvalidOperationException>(() => host.StartOwned(message => { }));

        Assert.DoesNotContain("secret-token", runner.Started[runner.Started.Count - 1].Arguments);
        Assert.Equal("secret-token", runner.Started[runner.Started.Count - 1].EnvironmentVariables["ENGINE_TOKEN"]);
    }

    [Fact]
    public void StartOwned_SetsDownloadDirectoryEnvironment()
    {
        RecordingRunner runner = new RecordingRunner();
        AppSettings settings = new AppSettings
        {
            Token = "secret-token",
            DownloadDirectory = "C:\\MusicDLTest"
        };
        EngineProcessHost host = new EngineProcessHost(settings, runner);

        Assert.Throws<InvalidOperationException>(() => host.StartOwned(message => { }));

        Assert.Equal("C:\\MusicDLTest", runner.Started[runner.Started.Count - 1].EnvironmentVariables["ENGINE_DOWNLOAD_DIR"]);
    }

    [Fact]
    public void StartOwned_ReportsSuccessOnlyAfterHealthGatePasses()
    {
        RecordingRunner runner = new RecordingRunner();
        FakeHandle handle = new FakeHandle(false);
        runner.HandleToReturn = handle;
        FakeHealthProber prober = new FakeHealthProber();
        prober.IsHealthyResults.Enqueue(false);
        prober.IsHealthyResults.Enqueue(true);
        List<string> reported = new List<string>();
        AppSettings settings = new AppSettings { Token = "secret-token" };
        EngineProcessHost host = new EngineProcessHost(settings, runner, prober);

        host.StartOwned(reported.Add);

        Assert.Equal(2, prober.ProbeCallCount);
        Assert.Contains("本地引擎已启动。", reported);
    }

    [Fact]
    public void StartOwned_ThrowsWhenProcessExitsAfterHealthy()
    {
        RecordingRunner runner = new RecordingRunner();
        TransientExitHandle handle = new TransientExitHandle();
        runner.HandleToReturn = handle;
        FakeHealthProber prober = new FakeHealthProber();
        prober.OnProbe = delegate { if (prober.IsHealthyResult) handle.MarkExited(); };
        prober.IsHealthyResults.Enqueue(false);
        prober.IsHealthyResults.Enqueue(true);
        AppSettings settings = new AppSettings { Token = "secret-token" };
        EngineProcessHost host = new EngineProcessHost(settings, runner, prober);

        Assert.Throws<InvalidOperationException>(() => host.StartOwned(message => { }));

        Assert.Equal(2, prober.ProbeCallCount);
        Assert.Equal(1, handle.KillCallCount);
    }

    [Fact]
    public void StartOwned_CleansUpOwnedProcessOnFailure()
    {
        RecordingRunner runner = new RecordingRunner();
        FakeHandle handle = new FakeHandle(true);
        runner.HandleToReturn = handle;
        FakeHealthProber prober = new FakeHealthProber { IsHealthyResult = false };
        AppSettings settings = new AppSettings { Token = "secret-token" };
        EngineProcessHost host = new EngineProcessHost(settings, runner, prober);

        Assert.Throws<InvalidOperationException>(() => host.StartOwned(message => { }));

        Assert.Equal(1, handle.KillCallCount);
    }

    [Fact]
    public void StartOwned_StopsPriorOwnedProcessBeforeStartingNew()
    {
        RecordingRunner runner = new RecordingRunner();
        FakeHandle firstHandle = new FakeHandle(false);
        FakeHandle secondHandle = new FakeHandle(true);
        runner.HandlesToReturn.Add(firstHandle);
        runner.HandlesToReturn.Add(secondHandle);
        FakeHealthProber prober = new FakeHealthProber();
        prober.IsHealthyResults.Enqueue(false);
        prober.IsHealthyResults.Enqueue(true);
        AppSettings settings = new AppSettings { Token = "secret-token" };
        EngineProcessHost host = new EngineProcessHost(settings, runner, prober);

        host.StartOwned(message => { });

        Assert.Equal(0, firstHandle.KillCallCount);
        Assert.Equal(0, secondHandle.KillCallCount);

        prober.IsHealthyResult = false;
        prober.OnProbe = null;
        Assert.Throws<InvalidOperationException>(() => host.StartOwned(message => { }));

        Assert.Equal(1, firstHandle.KillCallCount);
        Assert.Equal(1, secondHandle.KillCallCount);
    }

    [Fact]
    public void StopOwnedProcess_KillsOwnedHandle()
    {
        RecordingRunner runner = new RecordingRunner();
        FakeHandle handle = new FakeHandle(true);
        runner.HandleToReturn = handle;
        AppSettings settings = new AppSettings { Token = "secret-token" };
        EngineProcessHost host = new EngineProcessHost(settings, runner);

        Assert.Throws<InvalidOperationException>(() => host.StartOwned(message => { }));
        host.StopOwnedProcess();

        Assert.Equal(1, handle.KillCallCount);
        Assert.True(handle.LastKillEntireProcessTree);
    }

    [Fact]
    public void StopOwnedProcess_ToleratesRepeatedCalls()
    {
        RecordingRunner runner = new RecordingRunner();
        FakeHandle handle = new FakeHandle(true);
        runner.HandleToReturn = handle;
        AppSettings settings = new AppSettings { Token = "secret-token" };
        EngineProcessHost host = new EngineProcessHost(settings, runner);

        Assert.Throws<InvalidOperationException>(() => host.StartOwned(message => { }));
        host.StopOwnedProcess();
        host.StopOwnedProcess();

        Assert.Equal(1, handle.KillCallCount);
    }

    [Fact]
    public void StopOwnedProcess_NoOwnedProcessIsSafe()
    {
        EngineProcessHost host = new EngineProcessHost(new AppSettings(), new RecordingRunner());

        host.StopOwnedProcess();
    }

    [Fact]
    public void StartOwned_FallsBackToEngineDownloadsWhenConfiguredDirectoryIsDenied()
    {
        RecordingRunner runner = new RecordingRunner();
        runner.RunExitCodes.Enqueue(1);
        runner.HandlesToReturn.Add(new FakeHandle(false));
        AppSettings settings = new AppSettings
        {
            Token = "secret-token",
            DownloadDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MusicDLAccessible",
                "DeniedDownloads")
        };
        FakeHealthProber prober = new FakeHealthProber();
        prober.IsHealthyResults.Enqueue(false);
        prober.IsHealthyResults.Enqueue(true);
        runner.HandleToReturn = new FakeHandle(false);
        EngineProcessHost host = new EngineProcessHost(settings, runner, prober);

        List<string> reported = new List<string>();
        host.StartOwned(reported.Add);

        string engineRoot = EngineProcessHost.ResolveEngineRoot(AppContext.BaseDirectory);
        string expected = Path.Combine(engineRoot, "downloads");

        Assert.True(host.DownloadDirectoryWasChanged);
        Assert.Equal(expected, settings.DownloadDirectory);
        Assert.EndsWith(
            Path.Combine("engine", "downloads"),
            settings.DownloadDirectory,
            StringComparison.OrdinalIgnoreCase);

        ProcessStartInfo engineStart = runner.Started[runner.Started.Count - 1];
        Assert.Equal(expected, engineStart.EnvironmentVariables["ENGINE_DOWNLOAD_DIR"]);
        Assert.Contains("下载目录不可写", string.Join(Environment.NewLine, reported));
        Assert.Contains("downloads", string.Join(Environment.NewLine, reported), StringComparison.OrdinalIgnoreCase);
    }


    [Fact]
    public void StartOwned_PreservesDownloadDirectoryWhenProbeSucceeds()
    {
        RecordingRunner runner = new RecordingRunner();
        runner.RunExitCodes.Enqueue(0);
        runner.RunExitCodes.Enqueue(0);
        runner.HandlesToReturn.Add(new FakeHandle(false));
        string configured = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MusicDLAccessible",
            "AllowedDownloads");
        AppSettings settings = new AppSettings
        {
            Token = "secret-token",
            DownloadDirectory = configured
        };
        FakeHealthProber prober = new FakeHealthProber();
        prober.IsHealthyResults.Enqueue(false);
        prober.IsHealthyResults.Enqueue(true);
        EngineProcessHost host = new EngineProcessHost(settings, runner, prober);

        host.StartOwned(message => { });

        Assert.False(host.DownloadDirectoryWasChanged);
        Assert.Equal(configured, settings.DownloadDirectory);

        ProcessStartInfo engineStart = runner.Started[runner.Started.Count - 1];
        Assert.Equal(configured, engineStart.EnvironmentVariables["ENGINE_DOWNLOAD_DIR"]);
    }

    [Fact]
    public void ResolveEngineRoot_ResolvesFromStandardDebugBuildLayout()
    {
        string baseDirectory = Path.Combine(
            Path.GetTempPath(), "project", "musicdl-accessible", "desktop",
            "src", "Desktop.UI", "bin", "Debug", "net48");

        string result = EngineProcessHost.ResolveEngineRoot(baseDirectory);

        Assert.EndsWith(
            Path.Combine("musicdl-accessible", "engine"),
            result,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ResolveEngineRoot_SupportsPortableSiblingLayout()
    {
        string baseDirectory = "C:\\MusicDLAccessible\\desktop\\src\\Desktop.UI\\bin\\Debug\\net48";

        string result = EngineProcessHost.ResolveEngineRoot(baseDirectory);

        Assert.Equal(
            "C:\\MusicDLAccessible\\engine",
            result);
    }
}
