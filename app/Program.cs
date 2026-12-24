using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Gamut;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var dataIndex = Array.IndexOf(args, "--data");
        var folder = dataIndex >= 0 && dataIndex + 1 < args.Length
            ? Path.GetFullPath(args[dataIndex + 1])
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gamut");

        var single = new Mutex(true, "Gamut.SingleInstance", out var first);
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Gamut.Wake");
        using var leave = new EventWaitHandle(false, EventResetMode.AutoReset, "Gamut.Quit");
        if (!first) { wake.Set(); single.Dispose(); return 0; }

        var form = new MainForm(folder, args.Contains("--tray"));
        var waiting = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => { if (form.IsHandleCreated) form.BeginInvoke(form.Reveal); }, null, -1, false);
        var leaving = ThreadPool.RegisterWaitForSingleObject(leave, (_, _) => { if (form.IsHandleCreated) form.BeginInvoke(form.Quit); }, null, -1, false);
        Application.Run(form);
        waiting.Unregister(null);
        leaving.Unregister(null);
        var restart = form.RestartRequested;
        var hidden = form.RestartHidden;
        form.Dispose();
        single.ReleaseMutex();
        single.Dispose();
        if (restart)
        {
            var again = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!);
            foreach (var argument in args.Where(a => a != "--tray")) again.ArgumentList.Add(argument);
            if (hidden) again.ArgumentList.Add("--tray");
            System.Diagnostics.Process.Start(again)?.Dispose();
        }
        return 0;
    }
}
