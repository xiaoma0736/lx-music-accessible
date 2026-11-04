using System;
using System.Collections.Generic;
using System.Diagnostics;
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

    private sealed class RecordingRunner : IProcessRunner
    {
        public List<ProcessStartInfo> Started { get; } = new List<ProcessStartInfo>();

        public IEngineProcessHandle HandleToReturn { get; set; }

        public void Run(ProcessStartInfo startInfo, Action<string> report)
        {
            Started.Add(startInfo);
        }

        public IEngineProcessHandle Start(ProcessStartInfo startInfo, Action<string> report)
        {
            Started.Add(startInfo);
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
        Assert.Contains("scripts.prepare_engine", runner.Started[0].Arguments);
    }

    [Fact]
    public void StartOwned_PassesTokenThroughEnvironmentNotArguments()
    {
        RecordingRunner runner = new RecordingRunner();
        AppSettings settings = new AppSettings { Token = "secret-token" };
        EngineProcessHost host = new EngineProcessHost(settings, runner);

        Assert.Throws<InvalidOperationException>(() => host.StartOwned(message => { }));

        Assert.DoesNotContain("secret-token", runner.Started[0].Arguments);
        Assert.Equal("secret-token", runner.Started[0].EnvironmentVariables["ENGINE_TOKEN"]);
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

        Assert.Equal("C:\\MusicDLTest", runner.Started[0].EnvironmentVariables["ENGINE_DOWNLOAD_DIR"]);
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
}

