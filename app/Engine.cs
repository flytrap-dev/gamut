using System.Diagnostics;

namespace Gamut;

public sealed class Engine : IDisposable
{
    readonly Store store;
    readonly ColorEngine color;
    readonly PowerBoost power;
    readonly QuietApps quietApps = new();
    readonly CrosshairOverlay overlay = new();
    const int QuickCheck = 600, CalmCheck = 3000, ChecksAfterSwitch = 4;

    readonly System.Windows.Forms.Timer timer = new() { Interval = QuickCheck };
    readonly Native.WindowEvent frontChanged;
    readonly uint[] processIds = new uint[4096];
    readonly HashSet<uint> alive = [];
    readonly Dictionary<uint, Game?> processGames = [];
    List<Game>? matchedAgainst;
    readonly Dictionary<string, DateTime> launching = [];

    readonly string modeRestorePath;

    nint frontHook;
    int quickChecks = ChecksAfterSwitch;
    string? editingId;
    string? editingPage;
    bool windowActive, comparing, scanning, trialIsCustom;
    string? modeOwner;
    string? modeDevice;
    CancellationTokenSource? trial;
    (string Device, ScreenMode Mode)? trialMode;

    public List<Game> Games { get; set; } = [];
    public Game? Foreground { get; private set; }
    public HashSet<string> Running { get; private set; } = [];
    public nint MainWindow { get; set; }
    public bool IsTryingMode => trial is not null;
    public bool LookPaused { get; private set; }
    public bool CrosshairForced { get; private set; }
    public event Action? Changed;
    public event Action<string>? Notice;

    public Engine(Store store, ColorEngine color, PowerBoost power)
    {
        this.store = store;
        this.color = color;
        this.power = power;
        modeRestorePath = Path.Combine(store.Folder, "mode-restore.txt");
        timer.Tick += async (_, _) => { SlowDown(); await Tick(); };
        frontChanged = async (_, _, _, _, _, _, _) => { SpeedUp(); await Tick(); };
    }

    public void Start(bool paused)
    {
        LookPaused = paused;
        power.Stop();
        if (File.Exists(modeRestorePath))
        {
            Displays.RestoreSaved(File.ReadAllText(modeRestorePath));
            File.Delete(modeRestorePath);
        }
        Refresh();
        frontHook = Native.WatchFrontWindow(frontChanged);
        timer.Start();
    }

    void SpeedUp()
    {
        quickChecks = ChecksAfterSwitch;
        if (timer.Interval != QuickCheck) timer.Interval = QuickCheck;
    }

    void SlowDown()
    {
        if (frontHook == 0 || quickChecks == 0 || --quickChecks > 0) return;
        timer.Interval = CalmCheck;
    }

    public string Target
    {
        get
        {
            var screens = Screen.AllScreens;
            var wanted = store.Data.Settings.Display;
            return screens.FirstOrDefault(s => s.DeviceName == wanted)?.DeviceName ?? Screen.PrimaryScreen!.DeviceName;
        }
    }

    public Profile Active
    {
        get
        {
            if (windowActive && editingId is not null && store.Find(editingId) is { } editing) return editing;
            return Foreground is not null && store.Data.Settings.AutoSwitch ? store.ForGame(Foreground.Id) : store.Loaded;
        }
    }

    public void SetEditing(string? page, string? profileId)
    {
        editingPage = page;
        editingId = page is "display" or "crosshair" ? profileId : null;
        Update();
    }

    static uint FrontProcess()
    {
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var front);
        return front;
    }

    public void SyncWindowActive()
    {
        var active = MainWindow != 0 && Native.GetForegroundWindow() == MainWindow;
        if (windowActive == active) return;
        windowActive = active;
        if (!active) comparing = false;
        Refresh();
    }

    public void Compare(bool on)
    {
        comparing = on;
        Refresh();
    }

    public void ToggleLook()
    {
        LookPaused = !LookPaused;
        Refresh();
        Changed?.Invoke();
    }

    public void ToggleCrosshair()
    {
        CrosshairForced = !CrosshairForced;
        Refresh();
        Changed?.Invoke();
    }

    public void Refresh() => Show(true);

    public void Update() => Show(false);

    void Show(bool rewrite)
    {
        if (LookPaused || comparing) color.Restore(Target);
        else color.Apply(Target, Active.Look, rewrite);
        RefreshCrosshair();
    }

    void RefreshCrosshair()
    {
        var crosshair = Active.Crosshair;
        var editing = windowActive && editingPage == "crosshair";
        var visible = CrosshairForced || (crosshair.Enabled && (editing || Foreground is not null));
        if (!visible) { if (overlay.Visible) overlay.Hide(); return; }
        var screen = Screen.AllScreens.First(s => s.DeviceName == Target);
        overlay.Show(crosshair, screen.Bounds);
    }

    async Task Tick()
    {
        if (scanning) return;
        scanning = true;
        try
        {
            SyncWindowActive();
            var (running, foreground) = await Task.Run(FindRunning);
            var before = Foreground;
            var started = running.Except(Running).ToList();
            var stopped = Running.Except(running).ToList();
            Running = running;
            Foreground = foreground;
            foreach (var id in started) launching.Remove(id);

            if (started.Count > 0 && store.Data.Settings.AutoSwitch) await GameStarted(started[0]);
            if (modeOwner is not null && !running.Contains(modeOwner) && !IsLaunching(modeOwner)) await RestoreMode();
            if (running.Count == 0 && stopped.Count > 0) await Task.Run(() => { power.Stop(); quietApps.Stop(); });

            if (before?.Id != foreground?.Id || started.Count > 0 || stopped.Count > 0) { Refresh(); Changed?.Invoke(); }
            else RefreshCrosshair();
        }
        finally { scanning = false; }
    }

    public void SyncQuietApps()
    {
        var wanted = store.Data.Settings.QuietApps && store.Data.Settings.AutoSwitch && Running.Count > 0;
        _ = Task.Run(wanted ? quietApps.Start : quietApps.Stop);
    }

    bool IsLaunching(string id)
    {
        if (!launching.TryGetValue(id, out var until)) return false;
        if (until > DateTime.UtcNow) return true;
        launching.Remove(id);
        return false;
    }

    async Task GameStarted(string gameId)
    {
        if (store.Data.Settings.BoostPower) await Task.Run(power.Start);
        if (store.Data.Settings.QuietApps) await Task.Run(quietApps.Start);
        await ApplyGameMode(gameId);
    }

    async Task ApplyGameMode(string gameId)
    {
        var mode = store.ForGame(gameId).Mode;
        if (!mode.Enabled || modeOwner is not null || trial is not null) return;
        var device = Target;
        var current = Displays.Current(device);
        if (current.Width == mode.Width && current.Height == mode.Height && current.Frequency == mode.Hz) return;
        try
        {
            await Task.Run(() => Displays.Apply(device, mode, false));
            File.WriteAllText(modeRestorePath, device);
            (modeOwner, modeDevice) = (gameId, device);
        }
        catch (InvalidOperationException error) { Notice?.Invoke(error.Message); }
    }

    async Task RestoreMode()
    {
        var device = modeDevice;
        (modeOwner, modeDevice) = (null, null);
        if (device is not null) await Task.Run(() => Displays.RestoreSaved(device));
        File.Delete(modeRestorePath);
        Refresh();
        Changed?.Invoke();
    }

    (HashSet<string>, Game?) FindRunning()
    {
        var games = Games;
        if (matchedAgainst != games) { processGames.Clear(); matchedAgainst = games; }
        ReadAlive();
        foreach (var pid in processGames.Keys) if (!alive.Contains(pid)) processGames.Remove(pid);
        var front = FrontProcess();
        var running = new HashSet<string>();
        HashSet<uint>? windowed = null;
        foreach (var pid in alive)
        {
            if (!processGames.TryGetValue(pid, out var game))
                processGames[pid] = game = Native.ProcessPath(pid) is { } path ? Match(games, path) : null;
            if (game is not null && (pid == front || (windowed ??= Native.ProcessesWithWindows()).Contains(pid))) running.Add(game.Id);
        }
        return (running, processGames.GetValueOrDefault(front));
    }

    void ReadAlive()
    {
        Native.EnumProcesses(processIds, (uint)processIds.Length * 4, out var bytes);
        alive.Clear();
        foreach (var pid in processIds.AsSpan(0, (int)bytes / 4)) alive.Add(pid);
    }

    static Game? Match(List<Game> games, string path) =>
        games.FirstOrDefault(g => string.Equals(g.Exe, path, StringComparison.OrdinalIgnoreCase))
        ?? (GameScanner.IsHelper(path) ? null
            : games.FirstOrDefault(g => GameScanner.IsInside(path, g.Folder)
                && string.Equals(Path.GetFileName(g.Exe), Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)));

    public async Task Launch(Game game)
    {
        launching[game.Id] = DateTime.UtcNow.AddSeconds(120);
        await ApplyGameMode(game.Id);
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(game.Launch ?? game.Exe, game.LaunchArgs ?? "")
            {
                UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(game.Exe)
            });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            launching.Remove(game.Id);
            throw new InvalidOperationException($"{game.Name} did not start. Open it from {game.Source} instead.");
        }
    }

    public async Task TryMode(ScreenMode mode)
    {
        if (trial is not null) await RevertMode();
        var device = Target;
        trialIsCustom = false;
        if (Displays.Supports(device, mode.Width, mode.Height, mode.Hz)) await Task.Run(() => Displays.Apply(device, mode, false));
        else await TryCustom(device, mode);
        trialMode = (device, mode);
        trial = new CancellationTokenSource();
        Refresh();
        _ = RevertLater(trial.Token);
    }

    async Task TryCustom(string device, ScreenMode mode)
    {
        var display = Displays.List().First(d => d.Device == device);
        if (!display.Nvidia) throw new InvalidOperationException($"This display does not offer {mode.Width} × {mode.Height} at {mode.Hz} Hz. Custom sizes need an NVIDIA card.");
        if (mode.Width is < 640 or > 7680 || mode.Height is < 480 or > 4320) throw new InvalidOperationException("Use a width from 640 to 7680 and a height from 480 to 4320.");
        var status = await Task.Run(() => NvApi.TryCustomMode(device, mode.Width, mode.Height, display.NativeWidth, display.NativeHeight, mode.Hz));
        if (status != 0) throw new InvalidOperationException($"The NVIDIA driver refused {mode.Width} × {mode.Height} at {mode.Hz} Hz (code {status}).");
        trialIsCustom = true;
    }

    async Task RevertLater(CancellationToken token)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(16), token); }
        catch (TaskCanceledException) { return; }
        await RevertMode();
    }

    public async Task KeepMode()
    {
        if (trialMode is not { } kept) return;
        EndTrial();
        if (trialIsCustom)
        {
            var status = await Task.Run(() => NvApi.KeepCustomMode(kept.Device));
            if (status != 0) throw new InvalidOperationException($"The NVIDIA driver would not save this size (code {status}).");
            for (var i = 0; i < 10 && !Displays.Supports(kept.Device, kept.Mode.Width, kept.Mode.Height, kept.Mode.Hz); i++) await Task.Delay(200);
        }
        await Task.Run(() => Displays.Apply(kept.Device, kept.Mode, true));
        Refresh();
        Changed?.Invoke();
    }

    public async Task RevertMode()
    {
        if (trialMode is not { } tried) return;
        EndTrial();
        if (trialIsCustom) await Task.Run(() => NvApi.RevertCustomMode(tried.Device));
        await Task.Run(() => Displays.RestoreSaved(tried.Device));
        Refresh();
        Changed?.Invoke();
    }

    void EndTrial()
    {
        trial?.Cancel();
        trial = null;
        trialMode = null;
    }

    public void Dispose()
    {
        timer.Dispose();
        if (frontHook != 0) Native.UnhookWinEvent(frontHook);
        if (trialMode is { } tried)
        {
            EndTrial();
            if (trialIsCustom) NvApi.RevertCustomMode(tried.Device);
            Displays.RestoreSaved(tried.Device);
        }
        if (modeDevice is { } device)
        {
            Displays.RestoreSaved(device);
            File.Delete(modeRestorePath);
        }
        overlay.Dispose();
        color.RestoreAll();
        power.Stop();
        quietApps.Stop();
    }
}
