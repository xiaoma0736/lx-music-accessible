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
            Application.Run(new MainForm(new ApiClient.EngineClient(settings.BaseUrl, settings.Token), settings, settingsStore));
        }
    }
}
