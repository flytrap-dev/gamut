using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace Gamut;

public sealed class MainForm : Form
{
    const int DesignWidth = 1120, DesignHeight = 732;

    readonly Store store;
    readonly ColorEngine color;
    readonly Tweaks tweaks;
    readonly Engine engine;
    readonly SafeStart safeStart;
    readonly ConcurrentDictionary<string, byte[]> icons = [];
    Telemetry? telemetry;
    WebView2? view;
    TrayMenu? trayMenu;
    readonly NotifyIcon tray = new();
    readonly System.Windows.Forms.Timer sampler = new() { Interval = 1000 };
    readonly System.Windows.Forms.Timer saver = new() { Interval = 400 };
    readonly System.Windows.Forms.Timer unloader = new() { Interval = 30_000 };
    readonly System.Windows.Forms.Timer updateCheck = new() { Interval = 60_000 };
    readonly Updater updater = new();
    readonly bool startHidden;
    bool quitting, revealed, wantsSamples, resting;
    int openRequests;
    (string? Page, string? Profile)? shown, resume;
    public bool RestartRequested { get; private set; }
    public bool RestartHidden { get; private set; }
    List<DisplayInfo> displays = [];

    public MainForm(string folder, bool startHidden)
    {
        this.startHidden = startHidden;
        store = new Store(folder);
        color = new ColorEngine(folder);
        tweaks = new Tweaks(folder);
        safeStart = new SafeStart(folder);
        NvApi.Initialize();
        color.Load();
        engine = new Engine(store, color, new PowerBoost(folder));
        if (store.IsNew)
        {
            store.Global.Look.Saturation = color.CurrentSaturation(engine.Target);
            store.Save();
        }

        Text = "Gamut";
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.FromArgb(18, 18, 18);
        StartPosition = FormStartPosition.Manual;
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        BuildTray();

        engine.Changed += PushState;
        engine.Notice += message => Push("notice", message);
        sampler.Tick += (_, _) => PushSample();
        unloader.Tick += (_, _) => UnloadView();
        saver.Tick += (_, _) => { saver.Stop(); store.Save(); };
        updater.Changed += OnUpdateChanged;
        updateCheck.Tick += async (_, _) => await CheckOnItsOwn();
        updateCheck.Start();
        tray.BalloonTipClicked += (_, _) => { if (updater.State.Phase == "available") OpenPage("settings"); };
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        SystemEvents.PowerModeChanged += OnPowerChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    async Task CheckOnItsOwn()
    {
        if (updateCheck.Interval < 3_600_000)
        {
            updateCheck.Interval = 3_600_000;
            _ = Task.Run(Updater.RemoveOldDownloads);
        }
        if (!store.Data.Settings.CheckUpdates || !updater.IsDue || engine.Running.Count > 0) return;
        await updater.Check(true);
        if (quitting || updater.State is not { Phase: "available", Version: { } version } || store.Data.AnnouncedVersion == version) return;
        store.Data.AnnouncedVersion = version;
        store.Save();
        if (!Visible) tray.ShowBalloonTip(8000, $"Gamut {version} is ready", "Click here to see what changed, or update from the tray menu.", ToolTipIcon.Info);
    }

    void OnUpdateChanged()
    {
        if (quitting) return;
        if (!resting) Push("update", updater.State);
        trayMenu?.ShowUpdate(updater.State);
    }

    async Task ContinueUpdate()
    {
        if (updater.State.Phase == "available") await updater.Install(!Visible);
        else await updater.Check(false);
    }

    void OpenPage(string page)
    {
        if (view is null) resume = (page, null);
        else Push("open", page);
        Reveal();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.Style |= 0x20000 | 0x80000;
            return parameters;
        }
    }

    protected override void SetVisibleCore(bool value)
    {
        if (startHidden && !revealed)
        {
            if (!IsHandleCreated) { CreateHandle(); OnLoad(EventArgs.Empty); }
            value = false;
        }
        base.SetVisibleCore(value);
    }

    bool loaded;
    protected override async void OnLoad(EventArgs e)
    {
        if (loaded) return;
        loaded = true;
        base.OnLoad(e);
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
        var border = 0x00333333;
        Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
        Place();
        engine.MainWindow = Handle;
        if (startHidden) safeStart.Begin();
        engine.Start(safeStart.LastStartFailed);
        RegisterHotkeys();
        Startup.RepairMovedFolder();
        if (startHidden) await SettleQuietly();
        else
        {
            await LoadView();
            await Rescan();
        }
    }

    async Task SettleQuietly()
    {
        SetBackground(true);
        if (safeStart.LastStartFailed)
            tray.ShowBalloonTip(8000, "Color is paused", "The last startup did not finish, so Gamut left your screen alone. Right-click the tray icon to turn color back on.", ToolTipIcon.Info);
        await Task.Delay(5000);
        if (quitting) return;
        engine.Refresh();
        await Task.Delay(5000);
        if (quitting) return;
        safeStart.Finish();
        engine.Refresh();
        if (engine.Games.Count == 0) await Rescan();
        if (!quitting && view is null) FreeMemory();
    }

    static void FreeMemory() => GC.Collect(2, GCCollectionMode.Aggressive, true, true);

    static void SetBackground(bool on)
    {
        using var process = Process.GetCurrentProcess();
        process.PriorityClass = on ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
    }

    void UnloadView()
    {
        if (openRequests > 0 || engine.IsTryingMode) return;
        unloader.Stop();
        if ((Visible && !resting) || view is null) return;
        resume = resting ? shown : null;
        wantsSamples = false;
        engine.SetEditing(null, null);
        Controls.Remove(view);
        view.Dispose();
        view = null;
        icons.Clear();
        FreeMemory();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        var minimized = WindowState == FormWindowState.Minimized;
        if (minimized == resting) return;
        resting = minimized;
        if (resting) Rest();
        else Wake();
    }

    void Rest()
    {
        sampler.Stop();
        SetBackground(true);
        unloader.Start();
    }

    async void Wake()
    {
        unloader.Stop();
        SetBackground(false);
        if (view is null) { await LoadView(); return; }
        PushState();
        if (wantsSamples) sampler.Start();
    }

    void Place()
    {
        var screen = Screen.PrimaryScreen!;
        var scale = DeviceDpi / 96.0;
        var area = screen.WorkingArea;
        Size = new Size(Math.Min((int)(DesignWidth * scale), area.Width), Math.Min((int)(DesignHeight * scale), area.Height));
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
    }

    async Task LoadView()
    {
        if (view is not null) return;
        var readDisplays = Task.Run(Displays.List);
        var readHardware = telemetry is null ? Task.Run(() => new Telemetry()) : Task.FromResult(telemetry);
        view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(18, 18, 18) };
        Controls.Add(view);
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(store.Folder, "webview"), new CoreWebView2EnvironmentOptions { IsCustomCrashReportingEnabled = true });
            await view.EnsureCoreWebView2Async(environment);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show("Gamut needs the Microsoft Edge WebView2 Runtime. Install it from microsoft.com, then open Gamut again.", "Gamut");
            Quit();
            return;
        }
        displays = await readDisplays;
        telemetry = await readHardware;
        if (quitting || view is null) return;
        var core = view.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsNonClientRegionSupportEnabled = true;
        core.SetVirtualHostNameToFolderMapping("app.gamut", Path.Combine(AppContext.BaseDirectory, "wwwroot"), CoreWebView2HostResourceAccessKind.DenyCors);
        core.AddWebResourceRequestedFilter("https://art.gamut/*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += ServeArt;
        core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith("https://app.gamut/", StringComparison.Ordinal);
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.WebMessageReceived += OnMessage;
        core.Navigate("https://app.gamut/index.html");
    }

    async void ServeArt(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var core = (CoreWebView2)sender!;
        var parts = new Uri(e.Request.Uri).AbsolutePath.Trim('/').Split('/');
        var game = parts.Length == 2 ? engine.Games.FirstOrDefault(g => g.Id == Uri.UnescapeDataString(parts[1])) : null;
        var type = parts[0] == "icon" ? "image/png" : "image/jpeg";
        try
        {
            using var waiting = e.GetDeferral();
            var data = game is null ? null : await Task.Run(() => ReadArt(parts[0], game));
            if (quitting || view?.CoreWebView2 != core) return;
            e.Response = data is null
                ? core.Environment.CreateWebResourceResponse(null, 404, "Not Found", "")
                : core.Environment.CreateWebResourceResponse(new MemoryStream(data), 200, "OK", $"Content-Type: {type}\nCache-Control: max-age=86400");
        }
        catch (Exception error) when (error is COMException or InvalidOperationException) { Debug.WriteLine(error); }
    }

    byte[]? ReadArt(string kind, Game game) => kind switch
    {
        "cover" => ReadFile(game.CoverPath),
        "hero" => ReadFile(game.HeroPath),
        "icon" => FindIcon(game.Exe),
        _ => null
    };

    static byte[]? ReadFile(string? path)
    {
        try { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    byte[]? FindIcon(string exe)
    {
        if (icons.TryGetValue(exe, out var known)) return known;
        var data = ReadIcon(exe);
        if (data is not null) icons[exe] = data;
        return data;
    }

    static byte[]? ReadIcon(string exe)
    {
        try
        {
            using var icon = Icon.ExtractIcon(exe, 0, 256);
            if (icon is null) return null;
            using var bitmap = icon.ToBitmap();
            using var stream = new MemoryStream();
            bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            return stream.ToArray();
        }
        catch (Exception error) when (error is IOException or ArgumentException or ExternalException) { return null; }
    }

    async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith("https://app.gamut/", StringComparison.Ordinal)) return;
        using var message = JsonDocument.Parse(e.WebMessageAsJson);
        var id = message.RootElement.GetProperty("id").GetInt32();
        openRequests++;
        try
        {
            var method = message.RootElement.GetProperty("method").GetString()!;
            var result = await Respond(method, message.RootElement.GetProperty("params"));
            Post(new { id, result });
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            Post(new { id, error = error is InvalidOperationException ? error.Message : $"That did not work: {error.Message}" });
        }
        finally { openRequests--; }
    }

    static T Arg<T>(JsonElement args, string name) => args.GetProperty(name).Deserialize<T>(Json.Options)!;
    static string? Optional(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    Game FindGame(JsonElement args) =>
        engine.Games.FirstOrDefault(g => g.Id == Arg<string>(args, "gameId")) ?? throw new InvalidOperationException("That game is no longer installed.");

    async Task<object?> Respond(string method, JsonElement args)
    {
        switch (method)
        {
            case "state": return State();
            case "window.minimize": WindowState = FormWindowState.Minimized; return null;
            case "window.close": Close(); return null;
            case "editing": shown = (Optional(args, "page"), Optional(args, "profileId")); engine.SetEditing(shown?.Page, shown?.Profile); SetSampling(Optional(args, "page") == "monitor"); return null;
            case "compare": engine.Compare(Arg<bool>(args, "on")); return null;
            case "look.toggle": engine.ToggleLook(); return State();
            case "crosshair.toggle": engine.ToggleCrosshair(); return State();
            case "profile.save":
                store.Replace(Arg<Profile>(args, "profile"));
                engine.Update();
                QueueSave();
                return color.Limited;
            case "profile.create": return CreateProfile(args);
            case "profile.delete": return DeleteProfile(Arg<string>(args, "id"));
            case "profile.assign": return Assign(Arg<string>(args, "gameId"), Optional(args, "profileId"));
            case "profile.export": return Export(Arg<string>(args, "id"));
            case "profile.import": return Import();
            case "settings.save": return SaveSettings(Arg<AppSettings>(args, "settings"));
            case "autostart": Startup.Set(Arg<bool>(args, "on")); return State();
            case "mode.try": await engine.TryMode(Arg<ScreenMode>(args, "mode")); return Refreshed();
            case "mode.keep": await engine.KeepMode(); return Refreshed();
            case "mode.revert": await engine.RevertMode(); return Refreshed();
            case "mode.forget":
            {
                var (width, height) = (Arg<int>(args, "width"), Arg<int>(args, "height"));
                var now = Displays.Current(engine.Target);
                if (now.Width == width && now.Height == height) throw new InvalidOperationException("Switch to another resolution first, then remove this one.");
                if (!NvApi.RemoveCustomMode(engine.Target, width, height)) throw new InvalidOperationException("The NVIDIA driver would not remove that size.");
                return Refreshed();
            }
            case "update": _ = ContinueUpdate(); return null;
            case "games.scan": await Rescan(); return State();
            case "games.add": await AddGame(); return State();
            case "games.hide": return await HideGame(Arg<string>(args, "gameId"));
            case "games.unhide": store.Data.HiddenGames.Clear(); store.Save(); await Rescan(); return State();
            case "games.launch": await engine.Launch(FindGame(args)); return State();
            case "games.folder": using (Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{FindGame(args).Exe}\"")) return null;
            case "tweaks": return await Task.Run(tweaks.List);
            case "tweaks.set": await tweaks.Set(Arg<string>(args, "id"), Arg<bool>(args, "on")); return await Task.Run(tweaks.List);
            case "driver": { var game = FindGame(args); return await Task.Run(() => NvApi.GetDriver(game.Exe)); }
            case "driver.set": { var game = FindGame(args); var wanted = Arg<DriverSettings>(args, "values"); return await Task.Run(() => NvApi.SetDriver(game.Name, game.Exe, wanted)); }
            case "driver.reset": { var game = FindGame(args); return await Task.Run(() => NvApi.ResetDriver(game.Exe)); }
            case "hardware": { var device = engine.Target; return await Task.Run(() => ReadHardware(device)); }
            case "hardware.set":
            {
                var device = engine.Target;
                var code = Arg<string>(args, "control") == "contrast" ? (byte)0x12 : (byte)0x10;
                var value = Arg<int>(args, "value");
                return await Task.Run(() => Displays.SetHardware(device, code, value));
            }
            default: throw new InvalidOperationException($"Unknown request {method}.");
        }
    }

    static object ReadHardware(string device)
    {
        var brightness = Displays.GetHardware(device, 0x10);
        var contrast = Displays.GetHardware(device, 0x12);
        return new
        {
            brightness = brightness is { } b ? new { b.value, b.max } : null,
            contrast = contrast is { } c ? new { c.value, c.max } : null
        };
    }

    object State()
    {
        var active = engine.Active;
        return new
        {
            version = Application.ProductVersion.Split('+')[0],
            update = updater.State,
            displays,
            target = engine.Target,
            windowDisplay = Screen.FromControl(this).DeviceName,
            games = engine.Games.Select(g => new { g.Id, g.Name, g.Source, g.Folder, g.Exe, g.HasCover, g.HasHero, running = engine.Running.Contains(g.Id) }),
            profiles = store.Data.Profiles,
            assignments = store.Data.Assignments,
            settings = store.Data.Settings,
            resumePage = resume?.Page,
            resumeProfile = resume?.Profile,
            hiddenCount = store.Data.HiddenGames.Count,
            autostart = Startup.IsOn,
            activeProfile = active.Id,
            foreground = engine.Foreground?.Id,
            lookPaused = engine.LookPaused,
            crosshairForced = engine.CrosshairForced,
            limited = color.Limited,
            nvidia = NvApi.Available,
            gpu = telemetry?.GpuName,
            cpu = telemetry?.CpuName
        };
    }

    object Refreshed()
    {
        displays = Displays.List();
        return State();
    }

    void Post(object message)
    {
        if (view?.CoreWebView2 is null || IsDisposed) return;
        view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message, Json.Compact));
    }

    void Push(string name, object data) => Post(new { @event = name, data });
    void PushState()
    {
        if (view?.CoreWebView2 is not null && !resting) Push("state", State());
    }

    void QueueSave()
    {
        saver.Stop();
        saver.Start();
    }

    void SetSampling(bool on)
    {
        wantsSamples = on;
        if (on) { sampler.Start(); PushSample(); }
        else sampler.Stop();
    }

    void PushSample()
    {
        if (telemetry is not null) Push("sample", telemetry.Read());
    }

    async Task Rescan()
    {
        var data = store.Data;
        var done = new TaskCompletionSource<List<Game>>();
        new Thread(() =>
        {
            try { done.SetResult(GameScanner.Scan(data)); }
            catch (Exception error) { done.SetException(error); }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        try { engine.Games = await done.Task; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Push("notice", $"The game scan stopped early: {error.Message}"); }
        PushState();
    }

    object CreateProfile(JsonElement args)
    {
        var source = store.Find(Optional(args, "from")) ?? store.Loaded;
        var copy = JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(source, Json.Options), Json.Options)!;
        copy.Id = Guid.NewGuid().ToString("N")[..12];
        copy.Name = Arg<string>(args, "name");
        store.Data.Profiles.Add(Store.Clean(copy));
        if (Optional(args, "gameId") is { } gameId) store.Data.Assignments[gameId] = copy.Id;
        store.Save();
        return new { copy.Id, state = State() };
    }

    object DeleteProfile(string id)
    {
        if (id == Store.GlobalId) throw new InvalidOperationException("The Global config stays, so there is always one to fall back to.");
        store.Data.Profiles.RemoveAll(p => p.Id == id);
        foreach (var game in store.Data.Assignments.Where(a => a.Value == id).Select(a => a.Key).ToList()) store.Data.Assignments.Remove(game);
        if (store.Data.Settings.LoadedProfile == id) store.Data.Settings.LoadedProfile = Store.GlobalId;
        store.Save();
        engine.Refresh();
        return State();
    }

    object Assign(string gameId, string? profileId)
    {
        if (string.IsNullOrEmpty(profileId)) store.Data.Assignments.Remove(gameId);
        else if (store.Find(profileId) is not null) store.Data.Assignments[gameId] = profileId;
        store.Save();
        engine.Refresh();
        return State();
    }

    bool Export(string id)
    {
        var profile = store.Find(id) ?? throw new InvalidOperationException("That config no longer exists.");
        var name = string.Concat(profile.Name.Split(Path.GetInvalidFileNameChars()));
        using var dialog = new SaveFileDialog { Filter = "Gamut config|*.gamut", FileName = $"{name}.gamut" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;
        File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(profile, Json.Options));
        return true;
    }

    object? Import()
    {
        using var dialog = new OpenFileDialog { Filter = "Gamut config|*.gamut" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return null;
        if (new FileInfo(dialog.FileName).Length > 100_000) throw new InvalidOperationException("That file is not a Gamut config.");
        Profile profile;
        try { profile = JsonSerializer.Deserialize<Profile>(File.ReadAllText(dialog.FileName), Json.Options)!; }
        catch (JsonException) { throw new InvalidOperationException("That file is not a Gamut config."); }
        if (profile?.Look is null || profile.Mode is null || profile.Crosshair is null) throw new InvalidOperationException("That file is not a Gamut config.");
        profile.Id = Guid.NewGuid().ToString("N")[..12];
        store.Data.Profiles.Add(Store.Clean(profile));
        store.Save();
        return new { profile.Id, state = State() };
    }

    async Task AddGame()
    {
        using var dialog = new OpenFileDialog { Filter = "Programs|*.exe", Title = "Choose the game's .exe" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var product = FileVersionInfo.GetVersionInfo(dialog.FileName).ProductName;
        var name = string.IsNullOrWhiteSpace(product) ? Path.GetFileNameWithoutExtension(dialog.FileName) : product.Trim();
        store.Data.ManualGames.Add(new ManualGame("added-" + Guid.NewGuid().ToString("N")[..8], name, dialog.FileName));
        store.Save();
        await Rescan();
    }

    async Task<object> HideGame(string id)
    {
        if (store.Data.ManualGames.RemoveAll(m => m.Id == id) == 0) store.Data.HiddenGames.Add(id);
        store.Data.Assignments.Remove(id);
        store.Save();
        await Rescan();
        return State();
    }

    object SaveSettings(AppSettings settings)
    {
        var before = store.Data.Settings;
        store.Data.Settings = settings;
        if (before.LookHotkey != settings.LookHotkey || before.CrosshairHotkey != settings.CrosshairHotkey)
        {
            if (!RegisterHotkeys())
            {
                store.Data.Settings = settings with { LookHotkey = before.LookHotkey, CrosshairHotkey = before.CrosshairHotkey };
                RegisterHotkeys();
                store.Save();
                throw new InvalidOperationException("Another app already uses that shortcut. Try a different one.");
            }
        }
        store.Save();
        engine.Refresh();
        if (before.QuietApps != settings.QuietApps) engine.SyncQuietApps();
        return State();
    }

    bool RegisterHotkeys()
    {
        Native.UnregisterHotKey(Handle, 1);
        Native.UnregisterHotKey(Handle, 2);
        return Register(1, store.Data.Settings.LookHotkey) & Register(2, store.Data.Settings.CrosshairHotkey);
    }

    bool Register(int id, string combination)
    {
        uint modifiers = 0x4000;
        var key = Keys.None;
        foreach (var part in combination.Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "Ctrl") modifiers |= 2;
            else if (part == "Alt") modifiers |= 1;
            else if (part == "Shift") modifiers |= 4;
            else if (part.Length == 1 && char.IsDigit(part[0])) key = Keys.D0 + (part[0] - '0');
            else if (!Enum.TryParse(part, true, out key)) return false;
        }
        return key == Keys.None || Native.RegisterHotKey(Handle, id, modifiers, (uint)key);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312)
        {
            if (m.WParam == 1) engine.ToggleLook();
            if (m.WParam == 2) engine.ToggleCrosshair();
        }
        base.WndProc(ref m);
    }

    void BuildTray()
    {
        tray.Text = "Gamut";
        tray.Icon = Icon;
        tray.Visible = true;
        tray.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) Reveal();
            if (e.Button == MouseButtons.Right) ShowTrayMenu(Cursor.Position);
        };
    }

    bool WantsAnimation => store.Data.Settings.Motion switch { "full" => true, "reduced" => false, _ => SystemInformation.IsMenuAnimationEnabled };

    void ShowTrayMenu(Point at)
    {
        trayMenu?.Dismiss();
        var settings = store.Data.Settings;
        var screen = "Display " + new string(engine.Target.Where(char.IsDigit).ToArray());
        var state = new TrayState(
            engine.LookPaused ? "Color is paused" : $"{store.Loaded.Name} on {screen}",
            !engine.LookPaused, engine.CrosshairForced, store.Loaded.Look.Saturation, store.Loaded.Id,
            [.. store.Data.Profiles.Select(p => new TrayConfig(p.Id, p.Name))], ColorTranslator.FromHtml(settings.Accent), WantsAnimation, updater.State);
        var menu = new TrayMenu(state, at);
        menu.ColorChanged += _ => engine.ToggleLook();
        menu.CrosshairChanged += _ => engine.ToggleCrosshair();
        menu.SaturationChanged += value =>
        {
            store.Loaded.Look.Saturation = value;
            engine.Update();
            QueueSave();
        };
        menu.ConfigChosen += id =>
        {
            settings = store.Data.Settings;
            settings.LoadedProfile = id;
            store.Save();
            engine.Refresh();
            PushState();
            var saturation = store.Loaded.Look.Saturation;
            menu.ShowLoaded(engine.LookPaused ? "Color is paused" : $"{store.Loaded.Name} on {screen}", saturation);
        };
        menu.UpdateChosen += () => _ = ContinueUpdate();
        menu.OpenChosen += Reveal;
        menu.RestartChosen += Restart;
        menu.QuitChosen += Quit;
        menu.FormClosed += (_, _) =>
        {
            if (trayMenu == menu) trayMenu = null;
            menu.Dispose();
            PushState();
        };
        trayMenu = menu;
        menu.Popup();
    }

    public async void Reveal()
    {
        revealed = true;
        unloader.Stop();
        SetBackground(false);
        if (!Visible && view is null) Place();
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        if (wantsSamples) sampler.Start();
        if (view is not null) return;
        await LoadView();
        if (engine.Games.Count == 0) await Rescan();
    }

    void Restart()
    {
        RestartRequested = true;
        RestartHidden = !Visible;
        Quit();
    }

    public void Quit()
    {
        quitting = true;
        Close();
    }

    protected override void OnActivated(EventArgs e) { base.OnActivated(e); engine.SyncWindowActive(); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!quitting) engine.SyncWindowActive(); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!quitting && e.CloseReason == CloseReason.UserClosing && store.Data.Settings.CloseToTray)
        {
            e.Cancel = true;
            sampler.Stop();
            Hide();
            SetBackground(true);
            unloader.Start();
            engine.SyncWindowActive();
            return;
        }
        quitting = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        SystemEvents.PowerModeChanged -= OnPowerChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        safeStart.Finish();
        updateCheck.Stop();
        sampler.Stop();
        saver.Stop();
        store.Save();
        tray.Visible = false;
        engine.Dispose();
        base.OnFormClosing(e);
    }

    void OnPowerChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) ReapplySoon();
    }

    void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect) ReapplySoon();
    }

    void ReapplySoon() => BeginInvoke(async () =>
    {
        await Task.Delay(1500);
        if (!quitting) engine.Refresh();
    });

    void OnDisplaysChanged(object? sender, EventArgs e) => BeginInvoke(async () =>
    {
        await Task.Delay(250);
        if (quitting) return;
        if (view is not null) displays = await Task.Run(Displays.List);
        engine.Refresh();
        if (WindowState != FormWindowState.Minimized) KeepOnScreen();
        PushState();
    });

    void KeepOnScreen()
    {
        var area = Screen.FromControl(this).WorkingArea;
        var scale = DeviceDpi / 96.0;
        Size = new Size(Math.Min((int)(DesignWidth * scale), area.Width), Math.Min((int)(DesignHeight * scale), area.Height));
        Location = new Point(Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width)), Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
    }
}
