using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Desktop.UI.EngineRuntime;
using Desktop.UI.Forms;
using Desktop.UI.Settings;
using Xunit;

public sealed class StartupFormTests
{
    [Fact]
    public async Task Startup_runs_prepare_and_health_on_background_thread()
    {
        int currentThread = Thread.CurrentThread.ManagedThreadId;
        RecordingRunner runner = new RecordingRunner();
        FakeHandle handle = new FakeHandle(false);
        runner.HandleToReturn = handle;
        EngineProcessHost host = new EngineProcessHost(new AppSettings(), runner, new FakeHealthProber { IsHealthyResult = true });
        StartupForm form = new StartupForm(host);

        try
        {
            await form.StartEngineForTestsAsync();

            Assert.NotEqual(currentThread, runner.RunThreadId);
            Assert.NotEqual(currentThread, runner.StartThreadId);
            Assert.Contains("preparing on background", form.OutputTextForTests);
            Assert.True(form.SuccessForTests);
            Assert.False(form.IsStartingForTests);
        }
        finally
        {
            form.Dispose();
        }
    }

    [Fact]
    public async Task Startup_disables_retry_and_blocks_concurrent_starts_until_finished()
    {
        TaskCompletionSource<bool> prepareGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        RecordingRunner runner = new RecordingRunner
        {
            PrepareGate = prepareGate.Task
        };
        FakeHandle handle = new FakeHandle(false);
        runner.HandleToReturn = handle;
        EngineProcessHost host = new EngineProcessHost(new AppSettings(), runner, new FakeHealthProber { IsHealthyResult = true });
        StartupForm form = new StartupForm(host);

        try
        {
            Task first = form.StartEngineForTestsAsync();
            Task second = form.StartEngineForTestsAsync();

            Assert.False(first.IsCompleted);
            Assert.True(second.IsCompleted);
            Assert.False(form.RetryEnabledForTests);
            Assert.True(form.IsStartingForTests);

            prepareGate.TrySetResult(true);
            await first;

            Assert.False(form.IsStartingForTests);
            Assert.False(form.RetryEnabledForTests);
        }
        finally
        {
            prepareGate.TrySetResult(true);
            form.Dispose();
        }
    }

    [Fact]
    public async Task Startup_failure_enables_retry_and_reports_readable_state()
    {
        RecordingRunner runner = new RecordingRunner
        {
            PrepareException = new InvalidOperationException("environment missing")
        };
        EngineProcessHost host = new EngineProcessHost(new AppSettings(), runner, new FakeHealthProber());
        StartupForm form = new StartupForm(host);

        try
        {
            await form.StartEngineForTestsAsync();

            Assert.Equal("启动失败：environment missing", form.StageTextForTests);
            Assert.Contains("environment missing", form.OutputTextForTests);
            Assert.True(form.RetryEnabledForTests);
            Assert.False(form.IsStartingForTests);
            Assert.NotEqual(DialogResult.OK, form.DialogResult);
        }
        finally
        {
            form.Dispose();
        }
    }

    [Fact]
    public async Task Late_success_after_close_stops_owned_process_and_does_not_report_success()
    {
        RecordingRunner runner = new RecordingRunner();
        FakeHandle handle = new FakeHandle(false);
        runner.HandleToReturn = handle;
        FakeHealthProber prober = new FakeHealthProber();
        prober.IsHealthyResults.Enqueue(false);
        prober.IsHealthyResults.Enqueue(true);
        EngineProcessHost host = new EngineProcessHost(new AppSettings(), runner, prober);
        StartupForm form = new StartupForm(host);
        prober.OnProbe = delegate { if (prober.IsHealthyResult) form.MarkClosedForTests(); };

        try
        {
            await form.StartEngineForTestsAsync();

            Assert.True(handle.KillCallCount == 1, $"closed={form.CloseRequestedForTests} success={form.SuccessForTests} output={form.OutputTextForTests}");
            Assert.True(handle.LastKillEntireProcessTree);
            Assert.NotEqual(DialogResult.OK, form.DialogResult);
            Assert.False(form.SuccessForTests);
        }
        finally
        {
            form.Dispose();
        }
    }

    private sealed class FakeHealthProber : IHealthProber
    {
        public bool IsHealthyResult { get; set; }

        public Queue<bool> IsHealthyResults { get; } = new Queue<bool>();

        public Action OnProbe { get; set; }

        public bool IsHealthy(string baseUrl, string token)
        {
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

    private sealed class FakeHandle : IEngineProcessHandle
    {
        public FakeHandle(bool hasExited)
        {
            HasExited = hasExited;
        }

        public bool HasExited { get; }

        public int KillCallCount { get; private set; }

        public bool LastKillEntireProcessTree { get; private set; }

        public void Kill(bool entireProcessTree)
        {
            KillCallCount++;
            LastKillEntireProcessTree = entireProcessTree;
        }
    }

    private sealed class RecordingRunner : IProcessRunner
    {
        public Task PrepareGate { get; set; }

        public Exception PrepareException { get; set; }

        public IEngineProcessHandle HandleToReturn { get; set; }

        public int RunThreadId { get; private set; }

        public int StartThreadId { get; private set; }

        public void Run(ProcessStartInfo startInfo, Action<string> report)
        {
            RunThreadId = Thread.CurrentThread.ManagedThreadId;
            if (PrepareGate != null)
            {
                PrepareGate.Wait();
            }

            if (PrepareException != null)
            {
                throw PrepareException;
            }

            report("preparing on background");
        }

        public IEngineProcessHandle Start(ProcessStartInfo startInfo, Action<string> report)
        {
            StartThreadId = Thread.CurrentThread.ManagedThreadId;
            report("engine process launched");
            return HandleToReturn;
        }
    }
}
