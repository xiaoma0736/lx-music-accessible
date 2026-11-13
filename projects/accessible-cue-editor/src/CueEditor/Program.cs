using System;
using System.Threading;
using System.Windows.Forms;

namespace CueEditor;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += OnThreadException;
        Application.Run(new MainForm());
    }

    private static void OnThreadException(object? sender, ThreadExceptionEventArgs e)
    {
        MessageBox.Show(
            e.Exception.Message,
            "Unexpected Error",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}

