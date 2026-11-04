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
        private IEngineProcessHandle _ownedProcess;

        public EngineProcessHost(AppSettings settings)
            : this(settings, new ProcessRunner())
        {
        }

        public EngineProcessHost(AppSettings settings, IProcessRunner runner)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (runner == null)
            {
                throw new ArgumentNullException(nameof(runner));
            }

            _settings = settings;
            _runner = runner;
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
            string engineRoot = GetEngineRoot();
            string venvPython = Path.Combine(engineRoot, ".venv", "Scripts", "python.exe");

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
            start.EnvironmentVariables["ENGINE_DOWNLOAD_DIR"] = _settings.DownloadDirectory;

            _ownedProcess = _runner.Start(start, report);

            WaitForEngineHealth(report);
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

        private void WaitForEngineHealth(Action<string> report)
        {
            bool ready = false;
            for (int attempt = 0; attempt < 60 && !ready; attempt++)
            {
                if (_ownedProcess.HasExited)
                {
                    throw new InvalidOperationException("The engine exited during startup.");
                }

                try
                {
                    HttpWebRequest request = (HttpWebRequest)WebRequest.Create(
                        _settings.BaseUrl.TrimEnd('/') + "/health");
                    request.Headers["X-Engine-Token"] = _settings.Token;
                    request.Timeout = 2000;
                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    {
                        ready = response.StatusCode == HttpStatusCode.OK;
                    }
                }
                catch (WebException)
                {
                    Thread.Sleep(500);
                }
            }

            if (!ready)
            {
                throw new InvalidOperationException(
                    "The engine did not become healthy within 30 seconds.");
            }

            if (report != null)
            {
                report("本地引擎已启动。");
            }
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

        private static string GetEngineRoot()
        {
            string result = AppDomain.CurrentDomain.BaseDirectory;
            for (int segment = 0; segment < 6; segment++)
            {
                result = Path.Combine(result, "..");
            }

            return Path.GetFullPath(Path.Combine(result, "engine"));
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
            _process.Kill();
        }
    }
}
