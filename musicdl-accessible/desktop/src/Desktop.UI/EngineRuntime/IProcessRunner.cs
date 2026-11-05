using System;
using System.Diagnostics;

namespace Desktop.UI.EngineRuntime
{
    public interface IEngineProcessHandle
    {
        bool HasExited { get; }

        void Kill(bool entireProcessTree);
    }

    public interface IProcessRunner
    {
        void Run(ProcessStartInfo startInfo, Action<string> report);

        IEngineProcessHandle Start(ProcessStartInfo startInfo, Action<string> report);
    }

    public interface IHealthProber
    {
        bool IsHealthy(string baseUrl, string token);
    }
}
