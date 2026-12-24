using System.Diagnostics;

namespace Gamut;

public sealed class QuietApps
{
    static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "steamwebhelper", "EpicGamesLauncher", "EpicWebHelper",
        "EADesktop", "UbisoftConnect", "upc", "Battle.net", "GalaxyClient", "OneDrive", "Dropbox", "GoogleDriveFS"
    };

    readonly HashSet<int> lowered = [];
    DateTime? since;

    public void Start()
    {
        lock (lowered)
        {
            if (since is not null) return;
            since = DateTime.Now;
            ForEachApp(app =>
            {
                if (app.PriorityClass != ProcessPriorityClass.Normal) return;
                app.PriorityClass = ProcessPriorityClass.BelowNormal;
                lowered.Add(app.Id);
            });
        }
    }

    public void Stop()
    {
        lock (lowered)
        {
            if (since is not { } start) return;
            ForEachApp(app =>
            {
                if (app.PriorityClass != ProcessPriorityClass.BelowNormal) return;
                if (lowered.Contains(app.Id) || app.StartTime >= start) app.PriorityClass = ProcessPriorityClass.Normal;
            });
            lowered.Clear();
            since = null;
        }
    }

    static void ForEachApp(Action<Process> change)
    {
        foreach (var app in Process.GetProcesses())
        {
            using (app)
            {
                if (!Names.Contains(app.ProcessName)) continue;
                try { change(app); }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { Debug.WriteLine(error.Message); }
            }
        }
    }
}
