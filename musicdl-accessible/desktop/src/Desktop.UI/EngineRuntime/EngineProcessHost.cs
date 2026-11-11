using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading;
using Desktop.UI.Settings;

namespace Desktop.UI.EngineRuntime
{
    public sealed class EngineProcessHost
    {
        private readonly AppSettings _settings;
        private readonly IProcessRunner _runner;
        private readonly IHealthProber _healthProber;
        private IEngineProcessHandle _ownedProcess;

        public bool DownloadDirectoryWasChanged { get; private set; }

        public EngineProcessHost(AppSettings settings)
            : this(settings, new ProcessRunner(), new HttpHealthProber())
        {
        }

        public EngineProcessHost(AppSettings settings, IProcessRunner runner)
            : this(settings, runner, new HttpHealthProber())
        {
        }

        public EngineProcessHost(AppSettings settings, IProcessRunner runner, IHealthProber healthProber)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (runner == null)
            {
                throw new ArgumentNullException(nameof(runner));
            }

            if (healthProber == null)
            {
                throw new ArgumentNullException(nameof(healthProber));
            }

            _settings = settings;
            _runner = runner;
            _healthProber = healthProber;
        }

        public void Prepare(Action<string> report)
        {
            string basePython = GetBasePythonPath();
            string engineRoot = GetEngineRoot();

            ProcessStartInfo prepare = new ProcessStartInfo
            {
                FileName = basePython,
                Arguments = "-m scripts.prepare_engine --base-python \"" + basePython
                    + "\" --engine-root \"" + engineRoot + "\"",
                WorkingDirectory = engineRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            _runner.Run(prepare, report);
        }

        public void StartOwned(Action<string> report)
        {
            if (_healthProber.IsHealthy(_settings.BaseUrl, _settings.Token))
            {
                report("检测到本地引擎已在运行，将复用该引擎。");
                return;
            }

            StopOwnedProcess();

            string engineRoot = GetEngineRoot();
            string venvPython = Path.Combine(engineRoot, ".venv", "Scripts", "python.exe");
            string downloadDirectory = ProbeDownloadDirectory(engineRoot, venvPython, report);

            ProcessStartInfo start = new ProcessStartInfo
            {
                FileName = venvPython,
                Arguments = "-m uvicorn \"engine.app:create_app\" --factory --host 127.0.0.1 --port 8765",
                WorkingDirectory = engineRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            start.EnvironmentVariables["ENGINE_TOKEN"] = _settings.Token;
            start.EnvironmentVariables["ENGINE_DOWNLOAD_DIR"] = downloadDirectory;

            _ownedProcess = _runner.Start(start, report);

            try
            {
                WaitForEngineHealth(report);
            }
            catch
            {
                StopOwnedProcess();
                throw;
            }
        }

        private string ProbeDownloadDirectory(
            string engineRoot,
            string venvPython,
            Action<string> report)
        {
            string configuredDirectory = _settings.DownloadDirectory;
            ProcessStartInfo probe = new ProcessStartInfo
            {
                FileName = venvPython,
                Arguments = "-c \"import os, pathlib; path = pathlib.Path(os.environ['MUSICDL_DOWNLOAD_PROBE']); path.parent.mkdir(parents=True, exist_ok=True); path.write_bytes(b'ok'); path.unlink()\"",
                WorkingDirectory = engineRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            probe.EnvironmentVariables["MUSICDL_DOWNLOAD_PROBE"] = configuredDirectory;

            try
            {
                _runner.Run(probe, report);
                return configuredDirectory;
            }
            catch (InvalidOperationException)
            {
                string fallbackDirectory = Path.Combine(engineRoot, "downloads");
                Directory.CreateDirectory(fallbackDirectory);
                _settings.DownloadDirectory = fallbackDirectory;
                DownloadDirectoryWasChanged = true;
                report("下载目录不可写，已切换到：" + fallbackDirectory);
                return fallbackDirectory;
            }
        }
        public void StopOwnedProcess()
        {
            IEngineProcessHandle process = _ownedProcess;
            _ownedProcess = null;
            if (process == null)
            {
                return;
            }

            try
            {
                process.Kill(true);
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
        }

        internal static string ResolveEngineRoot(string baseDirectory)
        {
            string fullPath = Path.GetFullPath(baseDirectory);

            // 1. Build manifest (written at build time for redirected outputs).
            string manifestPath = Path.Combine(fullPath, "engineroot.txt");
            if (File.Exists(manifestPath))
            {
                string manifestRoot = File.ReadAllText(manifestPath).Trim();
                if (!string.IsNullOrEmpty(manifestRoot) && Directory.Exists(manifestRoot))
                {
                    return Path.GetFullPath(manifestRoot);
                }
            }

            // 2. Standard/portable: six parents from the exe reaches the shared root.
            string candidate = Path.GetFullPath(baseDirectory);
            for (int segment = 0; segment < 6; segment++)
            {
                candidate = Path.Combine(candidate, "..");
            }

            candidate = Path.GetFullPath(Path.Combine(candidate, "engine"));
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            // 3. Fallback: walk upward looking for desktop+engine siblings.
            string current = Path.GetDirectoryName(Path.GetFullPath(baseDirectory));
            string root = Path.GetPathRoot(Path.GetFullPath(baseDirectory));
            while (!string.IsNullOrEmpty(current)
                && !string.Equals(current, root, StringComparison.OrdinalIgnoreCase))
            {
                string engineCandidate = Path.Combine(current, "engine");
                string desktopCandidate = Path.Combine(current, "desktop");
                if (Directory.Exists(engineCandidate) && Directory.Exists(desktopCandidate))
                {
                    return Path.GetFullPath(engineCandidate);
                }

                current = Path.GetDirectoryName(current);
            }

            return candidate;
        }

        private void WaitForEngineHealth(Action<string> report)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            bool ready = false;
            while (!ready && stopwatch.ElapsedMilliseconds < 30000L)
            {
                if (_ownedProcess.HasExited)
                {
                    throw new InvalidOperationException("The engine exited during startup.");
                }

                ready = _healthProber.IsHealthy(_settings.BaseUrl, _settings.Token);

                if (!ready)
                {
                    Thread.Sleep(500);
                }
            }

            if (!ready)
            {
                throw new InvalidOperationException(
                    "The engine did not become healthy within 30 seconds.");
            }

            if (_ownedProcess.HasExited)
            {
                throw new InvalidOperationException(
                    "The engine exited after the health check returned OK.");
            }

            if (report != null)
            {
                report("本地引擎已启动。");
            }
        }

        private static string GetEngineRoot()
        {
            return ResolveEngineRoot(AppDomain.CurrentDomain.BaseDirectory);
        }

        private static string GetBasePythonPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "Python",
                "Python313",
                "python.exe");
        }
    }

    public sealed class ProcessRunner : IProcessRunner
    {
        public void Run(ProcessStartInfo startInfo, Action<string> report)
        {
            using (Process process = Process.Start(startInfo))
            {
                if (process == null)
                {
                    throw new InvalidOperationException(
                        "The engine preparation process could not be started.");
                }

                StreamOutput(process, report);
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        "The engine preparation failed with exit code "
                        + process.ExitCode.ToString(CultureInfo.InvariantCulture) + ".");
                }
            }
        }

        public IEngineProcessHandle Start(ProcessStartInfo startInfo, Action<string> report)
        {
            Process process = Process.Start(startInfo);
            if (process == null)
            {
                throw new InvalidOperationException(
                    "The engine process could not be started.");
            }

            StreamOutput(process, report);
            return new EngineProcessHandle(process);
        }

        private static void StreamOutput(Process process, Action<string> report)
        {
            if (report == null)
            {
                return;
            }

            process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs args)
            {
                if (args.Data != null)
                {
                    report(args.Data);
                }
            };
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs args)
            {
                if (args.Data != null)
                {
                    report(args.Data);
                }
            };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
    }

    public sealed class HttpHealthProber : IHealthProber
    {
        public bool IsHealthy(string baseUrl, string token)
        {
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(
                    baseUrl.TrimEnd('/') + "/health");
                request.Headers["X-Engine-Token"] = token;
                request.Timeout = 2000;
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    return response.StatusCode == HttpStatusCode.OK;
                }
            }
            catch (WebException)
            {
                return false;
            }
        }
    }

    public sealed class EngineProcessHandle : IEngineProcessHandle
    {
        private readonly Process _process;

        public EngineProcessHandle(Process process)
        {
            _process = process;
        }

        public bool HasExited
        {
            get { return _process.HasExited; }
        }

        public void Kill(bool entireProcessTree)
        {
            if (_process.HasExited)
            {
                return;
            }

            if (!entireProcessTree)
            {
                _process.Kill();
                return;
            }

            // .NET Framework 4.8 does not expose Process.Kill(bool entireProcessTree).
            // Use taskkill /T /F for reliable tree termination. For the current single
            // Uvicorn process this is equivalent to Process.Kill(), but the /T flag
            // ensures any future child workers are also terminated.
            ProcessStartInfo kill = new ProcessStartInfo
            {
                FileName = "taskkill",
                Arguments = "/T /F /PID " + _process.Id.ToString(CultureInfo.InvariantCulture),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process killer = Process.Start(kill))
            {
                if (killer != null)
                {
                    killer.WaitForExit();
                }
            }
        }
    }
}
