using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gamut;

public sealed record Look
{
    public int Saturation { get; set; } = 50;
    public int Brightness { get; set; } = 50;
    public int Contrast { get; set; } = 50;
    public double Gamma { get; set; } = 1.0;
    public int Shadows { get; set; }
    public int Temperature { get; set; }
    public int Hue { get; set; }
    public int Red { get; set; } = 100;
    public int Green { get; set; } = 100;
    public int Blue { get; set; } = 100;
}

public sealed record ScreenMode
{
    public bool Enabled { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int Hz { get; set; }
    public string Fit { get; set; } = "stretch";
}

public sealed record Crosshair
{
    public bool Enabled { get; set; }
    public string Style { get; set; } = "cross";
    public int Size { get; set; } = 8;
    public int Gap { get; set; } = 4;
    public int Thickness { get; set; } = 2;
    public bool Dot { get; set; }
    public bool Outline { get; set; } = true;
    public string Color { get; set; } = "#00ff88";
    public int Opacity { get; set; } = 100;
}

public sealed record Profile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public Look Look { get; set; } = new();
    public ScreenMode Mode { get; set; } = new();
    public Crosshair Crosshair { get; set; } = new();
}

public sealed record ManualGame(string Id, string Name, string Exe);

public sealed record AppSettings
{
    public string? Display { get; set; }
    public string LoadedProfile { get; set; } = Store.GlobalId;
    public bool AutoSwitch { get; set; } = true;
    public bool BoostPower { get; set; } = true;
    public bool QuietApps { get; set; }
    public bool CheckUpdates { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public string Motion { get; set; } = "full";
    public string Accent { get; set; } = "#ffffff";
    public string StartPage { get; set; } = "display";
    public string LookHotkey { get; set; } = "Ctrl+Alt+C";
    public string CrosshairHotkey { get; set; } = "Ctrl+Alt+X";
}

public sealed record StoreData
{
    public AppSettings Settings { get; set; } = new();
    public List<Profile> Profiles { get; set; } = [];
    public Dictionary<string, string> Assignments { get; set; } = [];
    public List<ManualGame> ManualGames { get; set; } = [];
    public List<string> HiddenGames { get; set; } = [];
    public string? AnnouncedVersion { get; set; }
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public static readonly JsonSerializerOptions Compact = new(JsonSerializerDefaults.Web);
}

public sealed partial class Store
{
    public const string GlobalId = "global";
    readonly string path;
    [GeneratedRegex("^#[0-9a-fA-F]{6}\\z")] private static partial Regex HexColor();
    public string Folder { get; }
    public StoreData Data { get; private set; }
    public bool IsNew { get; }

    public Store(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(folder);
        path = Path.Combine(folder, "gamut.json");
        IsNew = !File.Exists(path);
        Data = Load() ?? new StoreData();
        if (Data.Profiles.All(p => p.Id != GlobalId))
            Data.Profiles.Insert(0, new Profile { Id = GlobalId, Name = "Global" });
    }

    public Profile Global => Data.Profiles.First(p => p.Id == GlobalId);

    public Profile Loaded => Find(Data.Settings.LoadedProfile) ?? Global;

    public Profile? Find(string? id) => Data.Profiles.FirstOrDefault(p => p.Id == id);

    public Profile ForGame(string gameId) =>
        Data.Assignments.TryGetValue(gameId, out var id) ? Find(id) ?? Loaded : Loaded;

    public void Replace(Profile profile)
    {
        var index = Data.Profiles.FindIndex(p => p.Id == profile.Id);
        if (index < 0) return;
        Data.Profiles[index] = Clean(profile);
    }

    public static Profile Clean(Profile p)
    {
        p.Name = string.IsNullOrWhiteSpace(p.Name) ? "Config" : p.Name.Trim()[..Math.Min(p.Name.Trim().Length, 40)];
        var l = p.Look;
        l.Saturation = Math.Clamp(l.Saturation, 0, 200);
        l.Brightness = Math.Clamp(l.Brightness, 20, 100);
        l.Contrast = Math.Clamp(l.Contrast, 20, 150);
        l.Gamma = Math.Clamp(l.Gamma, 0.4, 3);
        l.Shadows = Math.Clamp(l.Shadows, 0, 200);
        l.Temperature = Math.Clamp(l.Temperature, -200, 200);
        l.Hue = Math.Clamp(l.Hue, 0, 359);
        l.Red = Math.Clamp(l.Red, 50, 150);
        l.Green = Math.Clamp(l.Green, 50, 150);
        l.Blue = Math.Clamp(l.Blue, 50, 150);
        var c = p.Crosshair;
        c.Size = Math.Clamp(c.Size, 1, 100);
        c.Gap = Math.Clamp(c.Gap, 0, 60);
        c.Thickness = Math.Clamp(c.Thickness, 1, 24);
        c.Opacity = Math.Clamp(c.Opacity, 10, 100);
        if (c.Color is null || !HexColor().IsMatch(c.Color)) c.Color = "#00ff88";
        if (c.Style is not ("cross" or "t" or "dot" or "circle")) c.Style = "cross";
        return p;
    }

    public void Save()
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(Data, Json.Options));
        File.Move(temp, path, true);
    }

    StoreData? Load()
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<StoreData>(File.ReadAllText(path), Json.Options);
        }
        catch (JsonException)
        {
            File.Copy(path, path + ".broken", true);
            return null;
        }
    }
}
