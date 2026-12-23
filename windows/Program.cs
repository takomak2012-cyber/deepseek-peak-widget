// DeepSeek Peak Widget — точка входа (один экземпляр, WinForms UI).
using System.Threading;

namespace DeepSeekPeakWidget;

internal static class Program
{
    public const string InstanceMutexName = @"Local\DeepSeekPeakWidget_SingleInstance";
    public const string ShowSettingsEventName = @"Local\DeepSeekPeakWidget_ShowSettings";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, InstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            // Второй экземпляр: попросить первый открыть настройки и выйти.
            try
            {
                using var ev = EventWaitHandle.OpenExisting(ShowSettingsEventName);
                ev.Set();
            }
            catch (Exception)
            {
                // ignore
            }
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Application.ThreadException += (_, e) => ShowFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) ShowFatal(ex);
        };

        try
        {
            using var controller = new AppController();
            Application.Run(controller);
        }
        catch (Exception ex)
        {
            ShowFatal(ex);
        }
    }

    private static void ShowFatal(Exception ex)
    {
        try
        {
            MessageBox.Show(
                "Ошибка DeepSeek Peak Widget:\n" + ex.Message,
                AppInfo.Name + " " + AppInfo.Version,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch (Exception)
        {
            // ignore
        }
    }
}
