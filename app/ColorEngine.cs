using System.Text.Json;

namespace Gamut;

public sealed class ColorEngine(string folder)
{
    public sealed record Baseline(ushort[] Ramp, int? Vibrance, int? Hue);

    static readonly Look Neutral = new();
    readonly string restorePath = Path.Combine(folder, "restore.json");
    readonly HashSet<string> touched = [];
    Dictionary<string, Baseline> baselines = [];
    bool magnifierReady, magnifierActive;
    (string Device, Look Look)? applied;

    public bool Limited { get; private set; }

    public void Load()
    {
        if (!File.Exists(restorePath)) return;
        try
        {
            baselines = JsonSerializer.Deserialize<Dictionary<string, Baseline>>(File.ReadAllText(restorePath), Json.Options) ?? [];
            baselines = baselines.Where(b => b.Value.Ramp?.Length == 768).ToDictionary();
        }
        catch (JsonException) { baselines = []; }
    }

    Baseline BaselineFor(string device)
    {
        if (baselines.TryGetValue(device, out var known)) return known;
        var baseline = new Baseline(ReadRamp(device), NvApi.GetVibrance(device)?.Current, NvApi.GetHue(device));
        baselines[device] = baseline;
        File.WriteAllText(restorePath, JsonSerializer.Serialize(baselines, Json.Compact));
        return baseline;
    }

    public int CurrentSaturation(string device)
    {
        if (NvApi.GetVibrance(device) is not { } info) return 50;
        var original = BaselineFor(device).Vibrance ?? info.Default;
        return original >= info.Default
            ? 50 + (int)Math.Round(50.0 * (original - info.Default) / Math.Max(1, info.Max - info.Default))
            : (int)Math.Round(50.0 * (original - info.Min) / Math.Max(1, info.Default - info.Min));
    }

    static Look Tone(Look look) => look with { Saturation = 50, Hue = 0 };

    public void Apply(string device, Look look, bool rewrite)
    {
        var last = !rewrite && applied?.Device == device ? applied?.Look : null;
        if (look == last) return;
        var baseline = BaselineFor(device);
        foreach (var other in touched.Where(d => d != device).ToList()) Restore(other);
        touched.Add(device);
        if (last is null || Tone(last) != Tone(look)) ApplyRamp(device, baseline, look);
        if (last?.Saturation != look.Saturation) ApplySaturation(device, look.Saturation);
        if (last?.Hue != look.Hue && baseline.Hue is { } hue) NvApi.SetHue(device, (hue + look.Hue) % 360);
        applied = (device, look with { });
    }

    public void Restore(string device)
    {
        if (!baselines.TryGetValue(device, out var baseline)) return;
        WriteRamp(device, baseline.Ramp);
        if (baseline.Vibrance is { } level) NvApi.SetVibrance(device, level);
        if (baseline.Hue is { } hue) NvApi.SetHue(device, hue);
        if (magnifierActive) SetMagnifier(50);
        touched.Remove(device);
        if (applied?.Device == device) applied = null;
    }

    public void RestoreAll()
    {
        foreach (var device in baselines.Keys.ToList()) Restore(device);
        if (magnifierReady) Native.MagUninitialize();
        magnifierReady = false;
        File.Delete(restorePath);
    }

    void ApplySaturation(string device, int saturation)
    {
        if (NvApi.GetVibrance(device) is { } info)
        {
            var level = saturation >= 50
                ? info.Default + (info.Max - info.Default) * (Math.Min(saturation, 100) - 50) / 50.0
                : info.Min + (info.Default - info.Min) * saturation / 50.0;
            NvApi.SetVibrance(device, (int)Math.Round(level));
            if (saturation > 100 || magnifierActive) SetMagnifier(Math.Max(50, saturation - 50));
            return;
        }
        if (saturation != 50 || magnifierActive) SetMagnifier(saturation);
    }

    void SetMagnifier(int saturation)
    {
        magnifierReady = magnifierReady || Native.MagInitialize();
        if (!magnifierReady) return;
        var s = saturation / 50f;
        float r = 0.2126f * (1 - s), g = 0.7152f * (1 - s), b = 0.0722f * (1 - s);
        Native.MagSetFullscreenColorEffect(
        [
            r + s, r, r, 0, 0,
            g, g + s, g, 0, 0,
            b, b, b + s, 0, 0,
            0, 0, 0, 1, 0,
            0, 0, 0, 0, 1
        ]);
        magnifierActive = saturation != 50;
    }

    void ApplyRamp(string device, Baseline baseline, Look look)
    {
        var wanted = BuildRamp(baseline.Ramp, look);
        if (WriteRamp(device, wanted)) { Limited = false; return; }
        Limited = true;
        double low = 0, high = 1;
        for (var i = 0; i < 6; i++)
        {
            var middle = (low + high) / 2;
            if (WriteRamp(device, Blend(baseline.Ramp, wanted, middle))) low = middle; else high = middle;
        }
        WriteRamp(device, Blend(baseline.Ramp, wanted, low));
    }

    static ushort[] Blend(ushort[] from, ushort[] to, double amount) =>
        from.Zip(to, (a, b) => (ushort)(a + (b - a) * amount)).ToArray();

    public static double Curve(double x, Look look)
    {
        var value = (x - 0.5) * (1 + (look.Contrast - 50) / 50.0) + 0.5 + (look.Brightness - 50) / 100.0;
        value = Math.Clamp(value, 0, 1);
        value = Math.Pow(value, 1 / look.Gamma);
        value += look.Shadows / 100.0 * 1.6 * value * Math.Pow(1 - value, 3);
        return Math.Clamp(value, 0, 1);
    }

    static double[] Gains(Look look)
    {
        var warm = Math.Max(0, look.Temperature) / 100.0;
        var cool = Math.Max(0, -look.Temperature) / 100.0;
        return
        [
            look.Red / 100.0 * (1 - 0.28 * cool),
            look.Green / 100.0 * (1 - 0.10 * warm - 0.08 * cool),
            look.Blue / 100.0 * (1 - 0.42 * warm)
        ];
    }

    static double ReadableShare(Look look, double[] gains)
    {
        const double least = 0.15, normal = 0.8;
        double bright = Curve(0.9, look), dark = Curve(0.1, look);
        double[] weights = [0.21, 0.72, 0.07];
        var spread = gains.Zip(weights, (gain, weight) => weight * (Math.Min(1, bright * gain) - Math.Min(1, dark * gain))).Sum();
        return spread >= least ? 1 : (normal - least) / (normal - spread);
    }

    public static ushort[] BuildRamp(ushort[] baseline, Look look)
    {
        if (Tone(look) == Neutral) return baseline;
        var gains = Gains(look);
        var keep = ReadableShare(look, gains);
        var ramp = new ushort[768];
        for (var channel = 0; channel < 3; channel++)
        for (var i = 0; i < 256; i++)
        {
            var tone = Math.Min(1, Curve(i / 255.0, look) * gains[channel]);
            var position = (tone * keep + i / 255.0 * (1 - keep)) * 255;
            var lower = (int)position;
            var upper = Math.Min(255, lower + 1);
            var a = baseline[channel * 256 + lower];
            var b = baseline[channel * 256 + upper];
            ramp[channel * 256 + i] = (ushort)(a + (b - a) * (position - lower));
        }
        return ramp;
    }

    public static ushort[] ReadRamp(string device)
    {
        var ramp = new ushort[768];
        var dc = Native.CreateDCW(null, device, null, 0);
        var read = dc != 0 && Native.GetDeviceGammaRamp(dc, ramp);
        if (dc != 0) Native.DeleteDC(dc);
        if (read && ramp[255] > 0x4000) return ramp;
        for (var i = 0; i < 768; i++) ramp[i] = (ushort)(i % 256 * 257);
        return ramp;
    }

    static bool WriteRamp(string device, ushort[] ramp)
    {
        var dc = Native.CreateDCW(null, device, null, 0);
        if (dc == 0) return false;
        try { return Native.SetDeviceGammaRamp(dc, ramp); }
        finally { Native.DeleteDC(dc); }
    }
}
