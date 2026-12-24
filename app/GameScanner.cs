using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Gamut;

public sealed record Game(string Id, string Name, string Source, string Folder, string Exe, string? Launch, string? LaunchArgs, bool HasCover, bool HasHero)
{
    public string? CoverPath { get; init; }
    public string? HeroPath { get; init; }
}

public static partial class GameScanner
{
    static readonly HashSet<string> IgnoredSteamApps = ["228980", "431960", "250820", "1070560", "1391110", "1628350"];

    static readonly string[] HelperNames =
    [
        "crash", "unins", "setup", "install", "redist", "launcher", "bootstrap", "easyanticheat", "beservice", "battleye",
        "webhelper", "helper", "cleaner", "firewall", "protected_game", "dxwebsetup", "report", "vconsole", "updater",
        "_be.exe", "_eac.exe", "cefprocess", "subprocess", "studio", "benchmark", "server"
    ];

    static readonly Dictionary<string, string> KnownExecutables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["730"] = @"game\bin\win64\cs2.exe",
        ["252490"] = "RustClient.exe",
        ["578080"] = @"TslGame\Binaries\Win64\TslGame.exe",
        ["1172470"] = "r5apex.exe",
        ["359550"] = "RainbowSix.exe",
        ["271590"] = "GTA5.exe",
        ["244210"] = "acs.exe",
        ["570"] = @"game\bin\win64\dota2.exe"
    };

    [GeneratedRegex("\"(\\w+)\"\\s+\"([^\"]*)\"")] private static partial Regex VdfPair();
    [GeneratedRegex(@"[ ._-]v?\d+(\.\d+)+$")] private static partial Regex TrailingVersion();
    [GeneratedRegex("product_install_full_path: \"(.+?)\"")] private static partial Regex RiotPath();

    public static bool IsHelper(string exe)
    {
        var name = Path.GetFileName(exe).ToLowerInvariant();
        return HelperNames.Any(name.Contains);
    }

    public static List<Game> Scan(StoreData store)
    {
        var played = PlayedExecutables();
        var games = new List<Game>();
        foreach (var source in new Func<List<string>, IEnumerable<Game>>[] { Steam, Epic, Riot, Roblox, Ubisoft, Gog, Xbox })
        {
            try { games.AddRange(source(played)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
            {
                Debug.WriteLine(error);
            }
        }
        games = games.DistinctBy(g => g.Folder.ToLowerInvariant()).ToList();
        games.AddRange(Standalone(played, games));
        games.AddRange(store.ManualGames.Where(m => File.Exists(m.Exe))
            .Select(m => new Game(m.Id, m.Name, "Added", Path.GetDirectoryName(m.Exe)!, m.Exe, m.Exe, null, false, false)));
        return games.DistinctBy(g => g.Id).Where(g => !store.HiddenGames.Contains(g.Id)).OrderBy(g => g.Name).ToList();
    }

    static List<string> PlayedExecutables()
    {
        using var root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
        if (root is null) return [];
        return root.GetSubKeyNames()
            .Select(name => { using var key = root.OpenSubKey(name); return key?.GetValue("MatchedExeFullPath") as string; })
            .Where(path => path is not null && File.Exists(path) && !IsHelper(path))
            .Select(path => path!).ToList();
    }

    static string? FindExecutable(string folder, List<string> played, string? known = null)
    {
        if (known is not null && File.Exists(Path.Combine(folder, known))) return Path.Combine(folder, known);
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true };
        var files = Directory.EnumerateFiles(folder, "*.exe", options).Where(f => !IsHelper(f)).ToList();
        return files.FirstOrDefault(f => f.EndsWith("-Win64-Shipping.exe", StringComparison.OrdinalIgnoreCase))
            ?? played.FirstOrDefault(p => IsInside(p, folder))
            ?? files.OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
    }

    public static bool IsInside(string path, string folder) =>
        path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    static IEnumerable<Game> Steam(List<string> played)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        if ((key?.GetValue("SteamPath") as string)?.Replace('/', '\\') is not { } steam) yield break;
        var libraries = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
        if (!File.Exists(libraries)) yield break;
        var folders = VdfPair().Matches(File.ReadAllText(libraries))
            .Where(m => m.Groups[1].Value == "path").Select(m => m.Groups[2].Value.Replace(@"\\", @"\"));
        foreach (var library in folders)
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var manifest in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                var values = VdfPair().Matches(File.ReadAllText(manifest))
                    .GroupBy(m => m.Groups[1].Value.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().Groups[2].Value);
                var id = values.GetValueOrDefault("appid", "");
                var name = values.GetValueOrDefault("name", "");
                if (IgnoredSteamApps.Contains(id) || name.StartsWith("Proton") || name.StartsWith("Steam Linux")) continue;
                var folder = Path.Combine(apps, "common", values.GetValueOrDefault("installdir", ""));
                if (id == "" || !Directory.Exists(folder)) continue;
                var exe = FindExecutable(folder, played, KnownExecutables.GetValueOrDefault(id));
                if (exe is null) continue;
                var art = Path.Combine(steam, @"appcache\librarycache", id);
                yield return WithArt(new Game($"steam-{id}", name, "Steam", folder, exe, $"steam://rungameid/{id}", null, false, false),
                    Art(art, "library_600x900.jpg") ?? Art(art, "library_capsule.jpg"), Art(art, "library_hero.jpg"));
            }
        }
    }

    static Game WithArt(Game game, string? cover, string? hero) =>
        game with { CoverPath = cover, HeroPath = hero, HasCover = cover is not null, HasHero = hero is not null };

    static string? Art(string folder, string file) =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, file, SearchOption.AllDirectories).FirstOrDefault() : null;

    static IEnumerable<Game> Epic(List<string> played)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
        if (!Directory.Exists(folder)) yield break;
        foreach (var file in Directory.EnumerateFiles(folder, "*.item"))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            string Text(string name) => json.RootElement.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
            var location = Text("InstallLocation").Replace('/', '\\');
            var isGame = json.RootElement.TryGetProperty("bIsApplication", out var app) && app.GetBoolean();
            if (!isGame || !Directory.Exists(location)) continue;
            if (FindExecutable(location, played) is not { } exe) continue;
            var launch = $"com.epicgames.launcher://apps/{Text("CatalogNamespace")}%3A{Text("CatalogItemId")}%3A{Text("AppName")}?action=launch&silent=true";
            yield return new Game($"epic-{Text("AppName")}", Text("DisplayName"), "Epic", location, exe, launch, null, false, false);
        }
    }

    static IEnumerable<Game> Riot(List<string> played)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games");
        var metadata = Path.Combine(root, "Metadata");
        if (!Directory.Exists(metadata)) yield break;
        var installs = Path.Combine(root, "RiotClientInstalls.json");
        string? client = null;
        if (File.Exists(installs))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(installs));
            client = json.RootElement.TryGetProperty("rc_default", out var value) ? value.GetString()?.Replace('/', '\\') : null;
        }
        foreach (var (product, name, exeName) in new[]
        {
            ("valorant", "VALORANT", @"ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe"),
            ("league_of_legends", "League of Legends", @"Game\League of Legends.exe")
        })
        {
            var file = Path.Combine(metadata, $"{product}.live", $"{product}.live.product_settings.yaml");
            if (!File.Exists(file)) continue;
            var match = RiotPath().Match(File.ReadAllText(file));
            var folder = match.Groups[1].Value.Replace('/', '\\');
            var exe = Path.Combine(folder, exeName);
            if (!match.Success || !File.Exists(exe)) continue;
            yield return new Game($"riot-{product}", name, "Riot", folder, exe, client, $"--launch-product={product} --launch-patchline=live", false, false);
        }
    }

    static IEnumerable<Game> Roblox(List<string> played)
    {
        var versions = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Roblox\Versions");
        if (!Directory.Exists(versions)) yield break;
        var exe = Directory.EnumerateDirectories(versions).Select(d => Path.Combine(d, "RobloxPlayerBeta.exe"))
            .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (exe is not null) yield return new Game("roblox", "Roblox", "Roblox", versions, exe, exe, null, false, false);
    }

    static IEnumerable<Game> Ubisoft(List<string> played) =>
        FromRegistry(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs", "InstallDir", null, "Ubisoft", "uplay://launch/{0}/0", played);

    static IEnumerable<Game> Gog(List<string> played) =>
        FromRegistry(@"SOFTWARE\WOW6432Node\GOG.com\Games", "path", "gameName", "GOG", null, played);

    static IEnumerable<Game> FromRegistry(string path, string folderValue, string? nameValue, string source, string? launch, List<string> played)
    {
        using var root = Registry.LocalMachine.OpenSubKey(path);
        if (root is null) yield break;
        foreach (var id in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(id);
            var folder = (key?.GetValue(folderValue) as string)?.Replace('/', '\\').TrimEnd('\\');
            if (folder is null || !Directory.Exists(folder) || FindExecutable(folder, played) is not { } exe) continue;
            var name = nameValue is null ? null : key!.GetValue(nameValue) as string;
            yield return new Game($"{source.ToLowerInvariant()}-{id}", name ?? Path.GetFileName(folder), source, folder, exe,
                launch is null ? exe : string.Format(launch, id), null, false, false);
        }
    }

    static IEnumerable<Game> Xbox(List<string> played)
    {
        foreach (var drive in DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed, IsReady: true }))
        {
            var root = Path.Combine(drive.Name, "XboxGames");
            if (!Directory.Exists(root)) continue;
            foreach (var folder in Directory.EnumerateDirectories(root))
            {
                var content = Path.Combine(folder, "Content");
                if (!Directory.Exists(content) || FindExecutable(content, played) is not { } exe) continue;
                yield return new Game($"xbox-{Path.GetFileName(folder)}", Path.GetFileName(folder), "Xbox", content, exe, exe, null, false, false);
            }
        }
    }

    static IEnumerable<Game> Standalone(List<string> played, List<Game> known)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var exe in played)
        {
            if (known.Any(g => IsInside(exe, g.Folder))) continue;
            var folder = GameRoot(exe);
            if (exe.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase)) continue;
            if (!seen.Add(folder) || !IsLargerThan(folder, 200_000_000)) continue;
            var name = Path.GetFileNameWithoutExtension(exe);
            if (exe.Contains(@"\Binaries\Win64\", StringComparison.OrdinalIgnoreCase)) name = TrailingVersion().Replace(Path.GetFileName(folder), "");
            else if (FileVersionInfo.GetVersionInfo(exe).ProductName is { Length: > 1 and < 40 } product) name = product.Trim();
            var id = "exe-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder.ToLowerInvariant())))[..12].ToLowerInvariant();
            yield return new Game(id, name, "PC", folder, exe, exe, null, false, false);
        }
    }

    static string GameRoot(string exe)
    {
        var index = exe.IndexOf(@"\Binaries\Win64\", StringComparison.OrdinalIgnoreCase);
        if (index > 0) return Path.GetDirectoryName(exe[..index])!;
        var folder = Path.GetDirectoryName(exe)!;
        return Path.GetFileName(folder).ToLowerInvariant() is "bin64" or "bin" or "x64" or "win64" ? Path.GetDirectoryName(folder)! : folder;
    }

    static bool IsLargerThan(string folder, long bytes)
    {
        long total = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
            if ((total += file.Length) > bytes) return true;
        return false;
    }
}
