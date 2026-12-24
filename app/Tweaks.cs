using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace Gamut;

public sealed record TweakState(string Id, bool On, bool NeedsAdmin, bool NeedsRestart, bool PendingRestart);

public sealed class Tweaks(string folder)
{
    sealed record Entry(RegistryKey Root, string Path, string Name, object On, object? Off, object? Missing);
    sealed record Tweak(string Id, bool Admin, bool Restart, Entry[] Entries);
    public sealed record Saved(bool Existed, string? Value);

    static readonly Tweak[] All =
    [
        new("gameMode", false, false, [new(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, 0, 1)]),
        new("captures", false, false,
        [
            new(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0, 1, 1),
            new(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, 1, 1)
        ]),
        new("transparency", false, false, [new(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, 1, 1)]),
        new("suggestions", false, false,
        [
            new(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0, 1, 1),
            new(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SoftLandingEnabled", 0, 1, 1),
            new(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0, 1, 1),
            new(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0, 1, 1)
        ]),
        new("sharing", true, false, [new(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0, null, null)]),
        new("hags", true, true, [new(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, 1, null)]),
        new("colorRange", true, true, [new(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM", "GdiICMGammaRange", 256, null, null)])
    ];

    const string WindowedPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
    const string WindowedName = "DirectXUserGlobalSettings";
    const string WindowedSwap = "SwapEffectUpgradeEnable", WindowedSync = "VRROptimizeEnable";
    const int ShortcutActive = 0x4;
    static readonly (string Name, uint Read, int Size)[] Shortcuts = [("sticky", 0x3A, 8), ("toggle", 0x34, 8), ("filter", 0x32, 24)];
    readonly string backupPath = Path.Combine(folder, "tweaks-backup.json");
    readonly HashSet<string> pending = [];

    public TweakState[] List() =>
    [
        .. All.Select(t => new TweakState(t.Id, IsOn(t), t.Admin, t.Restart, pending.Contains(t.Id))),
        new("mouse", MouseIsRaw(), false, false, false),
        new("windowed", ReadWindowed(WindowedSwap), false, false, false),
        new("vrr", ReadWindowed(WindowedSync), false, false, false),
        new("shortcuts", Shortcuts.All(s => (ReadShortcut(s)[1] & ShortcutActive) == 0), false, false, false),
        .. ShaderCache()
    ];

    static bool IsOn(Tweak tweak) => tweak.Entries.All(e => Equals(Read(e) ?? e.Missing, e.On));

    static object? Read(Entry entry)
    {
        using var key = entry.Root.OpenSubKey(entry.Path);
        return key?.GetValue(entry.Name);
    }

    public async Task Set(string id, bool on)
    {
        if (id == "mouse") { SetMouse(on); return; }
        if (id == "windowed") { SetWindowed(WindowedSwap, on); return; }
        if (id == "vrr") { SetWindowed(WindowedSync, on); return; }
        if (id == "shortcuts") { SetShortcuts(on); return; }
        if (id == "shaderCache") { await Task.Run(() => SetShaderCache(on)); return; }
        var tweak = All.First(t => t.Id == id);
        if (on) Remember(tweak);
        if (!tweak.Admin) Write(tweak, on ? "on" : OffValue(tweak));
        else await RunElevated(tweak, on ? "on" : OffValue(tweak));
        if (!on) Forget(tweak);
        if (tweak.Restart && !pending.Remove(id)) pending.Add(id);
    }

    string OffValue(Tweak tweak)
    {
        var backup = LoadBackup();
        return tweak.Entries.All(e => backup.TryGetValue(Key(e), out var saved) && !saved.Existed) ? "remove" : "off";
    }

    static void Write(Tweak tweak, string action)
    {
        foreach (var entry in tweak.Entries)
        {
            using var key = entry.Root.CreateSubKey(entry.Path);
            var value = action == "on" ? entry.On : entry.Off;
            if (action == "remove" || value is null) key.DeleteValue(entry.Name, false);
            else key.SetValue(entry.Name, value, RegistryValueKind.DWord);
        }
    }

    static async Task RunElevated(Tweak tweak, string action)
    {
        var tool = Path.Combine(Environment.SystemDirectory, "reg.exe");
        foreach (var entry in tweak.Entries)
        {
            var value = action == "on" ? entry.On : action == "off" ? entry.Off : null;
            if (Equals(Read(entry), value)) continue;
            var target = $"\"HKLM\\{entry.Path}\" /v \"{entry.Name}\" /f";
            var arguments = value is null ? $"delete {target}" : $"add {target} /t REG_DWORD /d {value}";
            try
            {
                using var process = Process.Start(new ProcessStartInfo(tool, arguments) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
                await process!.WaitForExitAsync();
                if (process.ExitCode != 0 || !Equals(Read(entry), value)) throw new InvalidOperationException("Windows did not save this change.");
            }
            catch (System.ComponentModel.Win32Exception)
            {
                throw new InvalidOperationException("Nothing changed. This one needs administrator approval.");
            }
        }
    }

    static string Key(Entry e) => $@"{e.Path}\{e.Name}";

    Dictionary<string, Saved> LoadBackup() =>
        File.Exists(backupPath) ? JsonSerializer.Deserialize<Dictionary<string, Saved>>(File.ReadAllText(backupPath), Json.Options) ?? [] : [];

    void SaveBackup(Dictionary<string, Saved> backup) => File.WriteAllText(backupPath, JsonSerializer.Serialize(backup, Json.Options));

    void Remember(Tweak tweak)
    {
        var backup = LoadBackup();
        foreach (var entry in tweak.Entries)
        {
            var current = Read(entry);
            backup.TryAdd(Key(entry), new Saved(current is not null, current?.ToString()));
        }
        SaveBackup(backup);
    }

    void Forget(Tweak tweak)
    {
        var backup = LoadBackup();
        foreach (var entry in tweak.Entries) backup.Remove(Key(entry));
        SaveBackup(backup);
    }

    static bool MouseIsRaw()
    {
        var values = new int[3];
        Native.SystemParametersInfoW(3, 0, values, 0);
        return values[2] == 0;
    }

    void SetMouse(bool raw)
    {
        var backup = LoadBackup();
        int[] values = [0, 0, 0];
        if (raw)
        {
            var current = new int[3];
            Native.SystemParametersInfoW(3, 0, current, 0);
            backup["mouse"] = new Saved(true, string.Join(',', current));
        }
        else
        {
            values = backup.TryGetValue("mouse", out var saved) && saved.Value is { } text ? [.. text.Split(',').Select(int.Parse)] : [6, 10, 1];
            backup.Remove("mouse");
        }
        SaveBackup(backup);
        Native.SystemParametersInfoW(4, 0, values, 3);
    }

    static Dictionary<string, string> WindowedValues()
    {
        using var key = Registry.CurrentUser.OpenSubKey(WindowedPath);
        return (key?.GetValue(WindowedName) as string ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
    }

    static bool ReadWindowed(string name) => WindowedValues().GetValueOrDefault(name) == "1";

    static void SetWindowed(string name, bool on)
    {
        var values = WindowedValues();
        values[name] = on ? "1" : "0";
        using var key = Registry.CurrentUser.CreateSubKey(WindowedPath);
        key.SetValue(WindowedName, string.Concat(values.Select(v => $"{v.Key}={v.Value};")));
    }

    static int[] ReadShortcut((string Name, uint Read, int Size) shortcut)
    {
        var values = new int[shortcut.Size / 4];
        values[0] = shortcut.Size;
        Native.SystemParametersInfoW(shortcut.Read, (uint)shortcut.Size, values, 0);
        return values;
    }

    void SetShortcuts(bool quiet)
    {
        var backup = LoadBackup();
        foreach (var shortcut in Shortcuts)
        {
            var values = ReadShortcut(shortcut);
            var wasActive = (values[1] & ShortcutActive) != 0;
            if (quiet) backup.TryAdd(shortcut.Name, new Saved(wasActive, null));
            var active = !quiet && (!backup.Remove(shortcut.Name, out var saved) || saved.Existed);
            values[1] = active ? values[1] | ShortcutActive : values[1] & ~ShortcutActive;
            Native.SystemParametersInfoW(shortcut.Read + 1, (uint)shortcut.Size, values, 3);
        }
        SaveBackup(backup);
    }

    static TweakState[] ShaderCache()
    {
        if (!NvApi.Available) return [];
        try { return [new("shaderCache", NvApi.GetShaderCache() >= NvApi.LargeShaderCache, false, false, false)]; }
        catch (InvalidOperationException) { return []; }
    }

    void SetShaderCache(bool large)
    {
        var backup = LoadBackup();
        if (large)
        {
            var current = NvApi.GetShaderCache();
            backup["shaderCache"] = new Saved(current is not null, current?.ToString());
            NvApi.SetShaderCache(NvApi.LargeShaderCache);
        }
        else
        {
            NvApi.SetShaderCache(backup.Remove("shaderCache", out var saved) && uint.TryParse(saved.Value, out var before) ? before : null);
        }
        SaveBackup(backup);
    }
}

public sealed class PowerBoost(string folder)
{
    const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    readonly string restorePath = Path.Combine(folder, "power-restore.txt");

    public void Start()
    {
        if (File.Exists(restorePath)) return;
        var current = Active();
        if (current is null || current == HighPerformance) return;
        File.WriteAllText(restorePath, current);
        Run($"/setactive {HighPerformance}");
    }

    public void Stop()
    {
        if (!File.Exists(restorePath)) return;
        if (Guid.TryParse(File.ReadAllText(restorePath), out var previous)) Run($"/setactive {previous}");
        File.Delete(restorePath);
    }

    static string? Active()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes");
        return (key?.GetValue("ActivePowerScheme") as string)?.ToLowerInvariant();
    }

    static void Run(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), arguments) { CreateNoWindow = true, UseShellExecute = false });
        process?.WaitForExit(3000);
    }
}
