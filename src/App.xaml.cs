using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace FarmLog;

public partial class App : Application
{
    private Mutex? _mutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Необязательный аргумент: путь к другому файлу с записями.
        var path = Path.GetFullPath(e.Args.Length > 0 ? e.Args[0] : Store.DefaultPath);

        // Два окна с одним файлом затирали бы записи друг друга.
        var key = Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(path.ToLowerInvariant()));
        _mutex = new Mutex(true, "FarmLog-" + key[^Math.Min(key.Length, 200)..], out var isFirst);
        if (!isFirst)
        {
            FocusRunningWindow();
            Shutdown();
            return;
        }

        try
        {
            // Другой файл с записями открывают для проверок, в общий учёт он не попадает.
            var server = e.Args.Length == 0 && Shared.Server.Length > 0 ? Shared.Server : null;
            new MainWindow(new MainViewModel(new Store(path), server)).Show();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"{Loc.T("Не получилось открыть файл с записями:")}\n{path}\n\n{ex.Message}", Loc.T("Журнал фарма"));
            Shutdown();
        }
    }

    private static void FocusRunningWindow()
    {
        using var current = Process.GetCurrentProcess();
        foreach (var process in Process.GetProcessesByName(current.ProcessName))
        {
            if (process.Id == current.Id || process.MainWindowHandle == IntPtr.Zero)
                continue;
            if (IsIconic(process.MainWindowHandle))
                ShowWindow(process.MainWindowHandle, 9);
            SetForegroundWindow(process.MainWindowHandle);
            return;
        }
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
}
