using System.Runtime.InteropServices;
using System.Text;

namespace Gamut;

public sealed record ModeSize(int Width, int Height, int[] Rates);
public sealed record DisplayInfo(
    string Device, string Label, string Name, bool Primary, int Width, int Height, int Hz,
    int NativeWidth, int NativeHeight, bool Hdr, bool HdrSupported, bool Nvidia, ModeSize[] Modes, int[][] Custom);

public static class Displays
{
    const uint FixedOutputField = 0x20000000;
    const uint SizeFields = 0x00080000 | 0x00100000 | 0x00400000;
    const uint UpdateRegistry = 0x1, Test = 0x2;

    sealed record Target(string Name, int NativeWidth, int NativeHeight, bool Hdr, bool HdrSupported);

    public static List<DisplayInfo> List()
    {
        var targets = QueryTargets();
        return Screen.AllScreens.OrderBy(s => s.DeviceName).Select(screen =>
        {
            var current = Current(screen.DeviceName);
            var modes = Modes(screen.DeviceName);
            var target = targets.GetValueOrDefault(screen.DeviceName);
            var largest = modes.FirstOrDefault();
            return new DisplayInfo(
                screen.DeviceName,
                "Display " + new string(screen.DeviceName.Where(char.IsDigit).ToArray()),
                target?.Name is { Length: > 0 } name ? name : "Monitor",
                screen.Primary,
                (int)current.Width, (int)current.Height, (int)current.Frequency,
                target?.NativeWidth is > 0 ? target.NativeWidth : largest?.Width ?? (int)current.Width,
                target?.NativeHeight is > 0 ? target.NativeHeight : largest?.Height ?? (int)current.Height,
                target?.Hdr ?? false, target?.HdrSupported ?? false,
                NvApi.GetVibrance(screen.DeviceName) is not null,
                modes,
                NvApi.CustomModes(screen.DeviceName));
        }).ToList();
    }

    public static DevMode Current(string device)
    {
        var mode = DevMode.Create();
        Native.EnumDisplaySettingsW(device, -1, ref mode);
        return mode;
    }

    static ModeSize[] Modes(string device)
    {
        var found = new Dictionary<(int, int), HashSet<int>>();
        var mode = DevMode.Create();
        for (var i = 0; Native.EnumDisplaySettingsW(device, i, ref mode); i++)
        {
            if (mode.BitsPerPel != 32 || mode.Width < 800 || mode.Height < 600) continue;
            var key = ((int)mode.Width, (int)mode.Height);
            if (!found.TryGetValue(key, out var rates)) found[key] = rates = [];
            rates.Add((int)mode.Frequency);
        }
        return found
            .Select(m => new ModeSize(m.Key.Item1, m.Key.Item2,
                m.Value.Where(r => !m.Value.Contains(r + 1)).OrderByDescending(r => r).ToArray()))
            .OrderByDescending(m => m.Width * m.Height).ThenByDescending(m => m.Width).ToArray();
    }

    public static bool Supports(string device, int width, int height, int hz) =>
        Modes(device).Any(m => m.Width == width && m.Height == height && m.Rates.Contains(hz));

    static DevMode Build(string device, ScreenMode wanted)
    {
        var mode = Current(device);
        mode.Width = (uint)wanted.Width;
        mode.Height = (uint)wanted.Height;
        mode.Frequency = (uint)wanted.Hz;
        mode.Fields = SizeFields | FixedOutputField;
        mode.FixedOutput = wanted.Fit switch { "stretch" => 1u, "center" => 2u, _ => 0u };
        return mode;
    }

    public static void Apply(string device, ScreenMode wanted, bool permanent)
    {
        var mode = Build(device, wanted);
        if (Native.ChangeDisplaySettingsExW(device, ref mode, 0, Test, 0) != 0)
        {
            mode.FixedOutput = 0;
            mode.Fields = SizeFields;
            if (Native.ChangeDisplaySettingsExW(device, ref mode, 0, Test, 0) != 0)
                throw new InvalidOperationException($"This display does not accept {wanted.Width} × {wanted.Height} at {wanted.Hz} Hz.");
        }
        var flags = permanent ? UpdateRegistry : 0;
        var result = Native.ChangeDisplaySettingsExW(device, ref mode, 0, flags, 0);
        if (result != 0) throw new InvalidOperationException($"Windows could not switch the mode (code {result}).");
    }

    public static void RestoreSaved(string device) =>
        Native.ChangeDisplaySettingsExW(device, 0, 0, 0, 0);

    static Dictionary<string, Target> QueryTargets()
    {
        var result = new Dictionary<string, Target>();
        if (Native.GetDisplayConfigBufferSizes(2, out var pathCount, out var modeCount) != 0) return result;
        var paths = new byte[pathCount * 72];
        var modes = new byte[modeCount * 64];
        if (Native.QueryDisplayConfig(2, ref pathCount, paths, ref modeCount, modes, 0) != 0) return result;
        for (var i = 0; i < pathCount; i++)
        {
            var path = i * 72;
            var source = Ask(1, 84, paths, path, path + 8);
            var name = Ask(2, 420, paths, path + 20, path + 28);
            var preferred = Ask(3, 80, paths, path + 20, path + 28);
            var color = Ask(9, 32, paths, path + 20, path + 28);
            if (source is null) continue;
            var flags = color is null ? 0 : BitConverter.ToUInt32(color, 20);
            result[Text(source, 20, 64)] = new Target(
                name is null ? "" : Text(name, 36, 128),
                preferred is null ? 0 : BitConverter.ToInt32(preferred, 20),
                preferred is null ? 0 : BitConverter.ToInt32(preferred, 24),
                (flags & 2) != 0, (flags & 1) != 0);
        }
        return result;
    }

    static byte[]? Ask(int type, int size, byte[] paths, int adapter, int id)
    {
        var packet = new byte[size];
        BitConverter.TryWriteBytes(packet.AsSpan(0), type);
        BitConverter.TryWriteBytes(packet.AsSpan(4), size);
        paths.AsSpan(adapter, 8).CopyTo(packet.AsSpan(8));
        paths.AsSpan(id, 4).CopyTo(packet.AsSpan(16));
        return Native.DisplayConfigGetDeviceInfo(packet) == 0 ? packet : null;
    }

    static string Text(byte[] data, int offset, int bytes) =>
        Encoding.Unicode.GetString(data, offset, bytes).Split('\0')[0];

    public static (int value, int max)? GetHardware(string device, byte code) =>
        WithMonitor(device, m => Native.GetVCPFeatureAndVCPFeatureReply(m, code, 0, out var current, out var max) && max > 0
            ? ((int, int)?)((int)current, (int)max) : null);

    public static bool SetHardware(string device, byte code, int value) =>
        WithMonitor(device, m => Native.SetVCPFeature(m, code, (uint)Math.Max(0, value)));

    static T? WithMonitor<T>(string device, Func<nint, T> work)
    {
        var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == device);
        if (screen is null) return default;
        var center = new PointI { X = screen.Bounds.X + screen.Bounds.Width / 2, Y = screen.Bounds.Y + screen.Bounds.Height / 2 };
        var monitor = Native.MonitorFromPoint(center, 2);
        if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count) || count == 0) return default;
        var physical = new PhysicalMonitor[count];
        if (!Native.GetPhysicalMonitorsFromHMONITOR(monitor, count, physical)) return default;
        try { return work(physical[0].Handle); }
        finally { Native.DestroyPhysicalMonitors(count, physical); }
    }
}
