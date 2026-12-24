using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Gamut;

public sealed record UpdateState(string Phase, string? Version = null, string? Notes = null, double Share = 0, string? Error = null);

public sealed class Updater
{
    public const string Repository = "flytrap-dev/gamut";
    const string Feed = $"https://api.github.com/repos/{Repository}/releases/latest";
    const string Downloads = $"https://github.com/{Repository}/releases/download/";
    const long LargestSetup = 300_000_000;

    sealed record Release(Version Version, string Notes, string Url, long Size, string Hash);

    static readonly string Folder = Path.Combine(Path.GetTempPath(), "Gamut-update");
    readonly Version current = Parse(Application.ProductVersion.Split('+')[0]) ?? new Version(0, 0);
    Release? found;
    DateTime lastCheck;

    public UpdateState State { get; private set; } = new("idle");
    public bool IsBusy => State.Phase is "checking" or "downloading" or "installing";
    public bool IsDue => !IsBusy && found is null && DateTime.UtcNow - lastCheck > TimeSpan.FromHours(24);
    public static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "installed-files.txt"));
    public event Action? Changed;

    void Show(UpdateState next)
    {
        State = next;
        Changed?.Invoke();
    }

    UpdateState Available => new("available", found!.Version.ToString(), found.Notes);

    static Version? Parse(string? text) => Version.TryParse(text?.TrimStart('v'), out var version) ? version : null;

    static HttpClient Connect()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Gamut", null));
        return client;
    }

    public async Task Check(bool quiet)
    {
        if (IsBusy) return;
        var before = State;
        if (!quiet) Show(new("checking"));
        lastCheck = DateTime.UtcNow;
        try
        {
            var latest = await Task.Run(ReadLatest);
            found = latest is not null && latest.Version > current ? latest : null;
            Show(found is null ? new("current") : Available);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Debug.WriteLine(error);
            if (quiet) Show(before);
            else Show(new("failed", Error: "Could not reach GitHub. Check your connection and try again."));
        }
    }

    static async Task<Release?> ReadLatest()
    {
        using var client = Connect();
        using var response = await client.GetAsync(Feed);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        if (Parse(root.GetProperty("tag_name").GetString()) is not { } version) return null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            var digest = asset.TryGetProperty("digest", out var value) ? value.GetString() ?? "" : "";
            var size = asset.GetProperty("size").GetInt64();
            if (asset.GetProperty("name").GetString() != $"GamutSetup-{version}.exe") continue;
            if (!url.StartsWith(Downloads, StringComparison.Ordinal) || !digest.StartsWith("sha256:", StringComparison.Ordinal) || size is <= 0 or > LargestSetup) return null;
            return new Release(version, root.GetProperty("body").GetString() ?? "", url, size, digest[7..]);
        }
        return null;
    }

    public async Task Install(bool hidden)
    {
        if (IsBusy || found is not { } release) return;
        try
        {
            Show(new("downloading", release.Version.ToString()));
            var progress = new Progress<double>(share => { if (State.Phase == "downloading") Show(State with { Share = share }); });
            var setup = await Task.Run(() => Download(release, progress));
            Show(new("installing", release.Version.ToString()));
            var arguments = IsInstalled ? hidden ? "--update --tray" : "--update" : "";
            using var process = Process.Start(new ProcessStartInfo(setup, arguments) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
            await process!.WaitForExitAsync();
            Show(Available);
        }
        catch (InvalidDataException error) { Show(Failed(error.Message)); }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Debug.WriteLine(error);
            Show(Failed("The download did not finish. Nothing was changed, so you can try again."));
        }
    }

    UpdateState Failed(string message) => Available with { Error = message };

    static async Task<string> Download(Release release, IProgress<double> progress)
    {
        var folder = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"GamutSetup-{release.Version}.exe");
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        using var client = Connect();
        using var response = await client.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        response.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long done = 0;
        await using (var input = await response.Content.ReadAsStreamAsync(limit.Token))
        await using (var output = File.Create(path))
        {
            var buffer = new byte[128 * 1024];
            var shown = 0;
            int count;
            while ((count = await input.ReadAsync(buffer, limit.Token)) > 0 && done <= release.Size)
            {
                done += count;
                hash.AppendData(buffer, 0, count);
                await output.WriteAsync(buffer.AsMemory(0, count), limit.Token);
                var percent = (int)(100 * done / release.Size);
                if (percent == shown) continue;
                shown = percent;
                progress.Report(percent / 100.0);
            }
        }
        if (done == release.Size && Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Hash, StringComparison.OrdinalIgnoreCase)) return path;
        File.Delete(path);
        throw new InvalidDataException("The download was damaged, so it was thrown away. Try again.");
    }

    public static void RemoveOldDownloads()
    {
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Debug.WriteLine(error.Message); }
    }
}
