using System;
using System.Windows.Forms;
using Desktop.UI.Forms;
using Desktop.UI.Settings;

namespace Desktop.UI
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            AppSettingsStore settingsStore = new AppSettingsStore();
            AppSettings settings = settingsStore.Load();
            EngineRuntime.EngineProcessHost host = new EngineRuntime.EngineProcessHost(settings);

            using (Forms.StartupForm startupForm = new Forms.StartupForm(host))
            {
                if (startupForm.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                if (host.DownloadDirectoryWasChanged)
                {
                    settingsStore.Save(settings);
                }
            }

            try
            {
                Application.Run(new Forms.MainForm(
                    new ApiClient.EngineClient(settings.BaseUrl, settings.Token),
                    settings,
                    settingsStore));
            }
            finally
            {
                host.StopOwnedProcess();
            }
        }
    }
}
