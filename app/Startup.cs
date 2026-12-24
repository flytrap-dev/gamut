using Microsoft.Win32;

namespace Gamut;

public static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string Name = "Gamut";

    static string Command => $"\"{Environment.ProcessPath}\" --tray";

    public static bool IsOn
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (!string.Equals(run?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase)) return false;
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return approved?.GetValue(Name) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0;
        }
    }

    public static void Set(bool on)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        using var approved = Registry.CurrentUser.CreateSubKey(ApprovedKey);
        approved.DeleteValue(Name, false);
        if (on) run.SetValue(Name, Command);
        else run.DeleteValue(Name, false);
    }

    public static void RepairMovedFolder()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (run?.GetValue(Name) is not string saved || saved.Split('"') is not ["", var exe, ..] || File.Exists(exe)) return;
        run.SetValue(Name, Command);
    }
}

public sealed class SafeStart(string folder)
{
    readonly string path = Path.Combine(folder, "starting.flag");

    public bool LastStartFailed { get; private set; }

    public void Begin()
    {
        LastStartFailed = File.Exists(path);
        File.WriteAllText(path, "");
    }

    public void Finish() => File.Delete(path);
}
