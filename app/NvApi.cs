using System.Runtime.InteropServices;
using System.Text;

namespace Gamut;

public sealed record DriverSettings
{
    public string Filtering { get; set; } = "default";
    public int Anisotropic { get; set; }
    public string LowLatency { get; set; } = "default";
    public string Vsync { get; set; } = "default";
    public bool MaxPower { get; set; }
    public int FpsCap { get; set; }
}

public static unsafe class NvApi
{
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    static extern void* QueryInterface(uint id);

    [StructLayout(LayoutKind.Sequential)]
    public struct Vibrance { public uint Version; public int Current, Min, Max, Default; }

    [StructLayout(LayoutKind.Sequential)]
    struct HueInfo { public uint Version; public int Current, Default; }

    const int SettingSize = 12320;
    const int ValueOffset = 8220;
    const int NotFound = -160;

    const uint AnisoMode = 0x10D2BB16, AnisoLevel = 0x101E61A9, FilterQuality = 0x00CE2691, PowerState = 0x1057EB71;
    const uint PreRendered = 0x007BA09E, UltraLatency = 0x10835000, LatencyState = 0x0005F543, FrameCap = 0x10835002, VsyncMode = 0x00A879CF;
    const uint HighQuality = 0xFFFFFFF6, HighPerformance = 0x14, VsyncOff = 0x08416747, VsyncOn = 0x47814940;

    const uint ShaderCacheSize = 0x00AC8497;
    public const uint LargeShaderCache = 10240;

    static readonly uint[] ManagedSettings =
        [AnisoMode, AnisoLevel, FilterQuality, PowerState, PreRendered, UltraLatency, LatencyState, FrameCap, VsyncMode];

    public static bool Available { get; private set; }

    public static void Initialize()
    {
        try
        {
            var init = (delegate* unmanaged[Cdecl]<int>)QueryInterface(0x0150E828);
            Available = init != null && init() == 0;
        }
        catch (DllNotFoundException) { Available = false; }
    }

    static nint HandleFor(string device)
    {
        if (!Available) return 0;
        var call = (delegate* unmanaged[Cdecl]<byte*, nint*, int>)QueryInterface(0x35C29134);
        if (call == null) return 0;
        nint handle = 0;
        fixed (byte* name = Encoding.ASCII.GetBytes(device + "\0"))
            return call(name, &handle) == 0 ? handle : 0;
    }

    public static Vibrance? GetVibrance(string device)
    {
        var handle = HandleFor(device);
        var call = handle == 0 ? null : (delegate* unmanaged[Cdecl]<nint, uint, Vibrance*, int>)QueryInterface(0x0E45002D);
        if (call == null) return null;
        var info = new Vibrance { Version = 0x10000u | (uint)sizeof(Vibrance) };
        return call(handle, 0, &info) == 0 && info.Max > info.Min ? info : null;
    }

    public static bool SetVibrance(string device, int level)
    {
        if (GetVibrance(device) is not { } info) return false;
        info.Current = Math.Clamp(level, info.Min, info.Max);
        var call = (delegate* unmanaged[Cdecl]<nint, uint, Vibrance*, int>)QueryInterface(0x4A82C2B1);
        return call != null && call(HandleFor(device), 0, &info) == 0;
    }

    public static int? GetHue(string device)
    {
        var handle = HandleFor(device);
        var call = handle == 0 ? null : (delegate* unmanaged[Cdecl]<nint, uint, HueInfo*, int>)QueryInterface(0x95B64341);
        if (call == null) return null;
        var info = new HueInfo { Version = 0x10000u | (uint)sizeof(HueInfo) };
        return call(handle, 0, &info) == 0 ? info.Current : null;
    }

    public static bool SetHue(string device, int angle)
    {
        var handle = HandleFor(device);
        var call = handle == 0 ? null : (delegate* unmanaged[Cdecl]<nint, uint, int, int>)QueryInterface(0xF5A0F22C);
        return call != null && call(handle, 0, angle) == 0;
    }

    static uint DisplayId(string device)
    {
        if (!Available) return 0;
        var call = (delegate* unmanaged[Cdecl]<byte*, uint*, int>)QueryInterface(0xAE457190);
        if (call == null) return 0;
        uint id = 0;
        fixed (byte* name = Encoding.ASCII.GetBytes(device + "\0"))
            return call(name, &id) == 0 ? id : 0;
    }

    public static int TryCustomMode(string device, int width, int height, int nativeWidth, int nativeHeight, int hz)
    {
        var id = DisplayId(device);
        if (id == 0) return -1;
        var getTiming = (delegate* unmanaged[Cdecl]<uint, byte*, byte*, int>)QueryInterface(0x175167E9);
        var tryMode = (delegate* unmanaged[Cdecl]<uint*, uint, byte*, int>)QueryInterface(0x1F7DB630);
        if (getTiming == null || tryMode == null) return -1;

        var display = stackalloc byte[144];
        new Span<byte>(display, 144).Clear();
        var timing = display + 44;
        var status = -1;
        var input = stackalloc byte[40];
        foreach (var size in new[] { 32, 28, 24 })
        {
            new Span<byte>(input, 40).Clear();
            *(uint*)input = 0x10000u | (uint)size;
            *(uint*)(input + 4) = (uint)nativeWidth;
            *(uint*)(input + 8) = (uint)nativeHeight;
            *(float*)(input + 12) = hz;
            status = getTiming(id, input, timing);
            if (status == 0) break;
        }
        if (status != 0) return status;

        *(uint*)display = 0x10000u | 144;
        *(uint*)(display + 4) = (uint)width;
        *(uint*)(display + 8) = (uint)height;
        *(uint*)(display + 12) = 32;
        *(uint*)(display + 16) = 21;
        *(float*)(display + 28) = 1f;
        *(float*)(display + 32) = 1f;
        *(float*)(display + 36) = 1f;
        *(float*)(display + 40) = 1f;
        return tryMode(&id, 1, display);
    }

    public static int KeepCustomMode(string device)
    {
        var id = DisplayId(device);
        var call = id == 0 ? null : (delegate* unmanaged[Cdecl]<uint*, uint, uint, uint, int>)QueryInterface(0x49882876);
        return call == null ? -1 : call(&id, 1, 1, 1);
    }

    public static bool RevertCustomMode(string device)
    {
        var id = DisplayId(device);
        var call = id == 0 ? null : (delegate* unmanaged[Cdecl]<uint*, uint, int>)QueryInterface(0xCBBD40F0);
        return call != null && call(&id, 1) == 0;
    }

    static List<byte[]> SavedCustomModes(uint id)
    {
        var found = new List<byte[]>();
        var call = id == 0 ? null : (delegate* unmanaged[Cdecl]<uint, uint, byte*, int>)QueryInterface(0xA2072D59);
        if (call == null) return found;
        for (uint i = 0; i < 64; i++)
        {
            var display = new byte[144];
            BitConverter.TryWriteBytes(display, 0x10000u | 144u);
            fixed (byte* p = display) if (call(id, i, p) != 0) break;
            found.Add(display);
        }
        return found;
    }

    public static int[][] CustomModes(string device) =>
        SavedCustomModes(DisplayId(device)).Select(m => new[] { BitConverter.ToInt32(m, 4), BitConverter.ToInt32(m, 8) }).DistinctBy(m => (m[0], m[1])).ToArray();

    public static bool RemoveCustomMode(string device, int width, int height)
    {
        var id = DisplayId(device);
        var call = (delegate* unmanaged[Cdecl]<uint*, uint, byte*, int>)QueryInterface(0x552E5B9B);
        if (id == 0 || call == null) return false;
        var removed = false;
        foreach (var mode in SavedCustomModes(id).Where(m => BitConverter.ToInt32(m, 4) == width && BitConverter.ToInt32(m, 8) == height))
            fixed (byte* p = mode) removed |= call(&id, 1, p) == 0;
        return removed;
    }

    static void Check(int status, string action)
    {
        if (status != 0) throw new InvalidOperationException($"The NVIDIA driver refused to {action} (code {status}).");
    }

    static T WithSession<T>(Func<nint, T> work)
    {
        if (!Available) throw new InvalidOperationException("Per-game GPU settings need an NVIDIA card.");
        nint session = 0;
        Check(((delegate* unmanaged[Cdecl]<nint*, int>)QueryInterface(0x0694D52E))(&session), "open its settings");
        try
        {
            Check(((delegate* unmanaged[Cdecl]<nint, int>)QueryInterface(0x375DBD6B))(session), "load its settings");
            return work(session);
        }
        finally { ((delegate* unmanaged[Cdecl]<nint, int>)QueryInterface(0xDAD9CFF8))(session); }
    }

    static void WriteText(byte* target, string text)
    {
        var length = Math.Min(text.Length, 2047);
        for (var i = 0; i < length; i++) ((char*)target)[i] = text[i];
        ((char*)target)[length] = '\0';
    }

    static nint FindProfile(nint session, string exe)
    {
        var find = (delegate* unmanaged[Cdecl]<nint, char*, nint*, byte*, int>)QueryInterface(0xEEE566B2);
        foreach (var candidate in new[] { exe.Replace('\\', '/'), Path.GetFileName(exe) })
        {
            var name = new char[2048];
            candidate.AsSpan(0, Math.Min(candidate.Length, 2047)).CopyTo(name);
            var application = new byte[12296];
            BitConverter.TryWriteBytes(application, 0x10000u | 12296u);
            nint profile = 0;
            fixed (char* n = name)
            fixed (byte* a = application)
                if (find(session, n, &profile, a) == 0) return profile;
        }
        return 0;
    }

    static nint CreateProfile(nint session, string gameName, string exe)
    {
        var info = new byte[4116];
        nint profile = 0;
        fixed (byte* p = info)
        {
            *(uint*)p = 0x10000u | 4116u;
            WriteText(p + 4, $"{gameName} (Gamut)");
            Check(((delegate* unmanaged[Cdecl]<nint, byte*, nint*, int>)QueryInterface(0xCC176068))(session, p, &profile), "add a profile for this game");
        }
        var application = new byte[12296];
        fixed (byte* p = application)
        {
            *(uint*)p = 0x10000u | 12296u;
            WriteText(p + 8, Path.GetFileName(exe).ToLowerInvariant());
            WriteText(p + 8 + 4096, gameName);
            Check(((delegate* unmanaged[Cdecl]<nint, nint, byte*, int>)QueryInterface(0x4347A9DE))(session, profile, p), "link this game to its profile");
        }
        return profile;
    }

    static uint? Read(nint session, nint profile, uint id)
    {
        var buffer = new byte[SettingSize];
        uint extra = 0;
        fixed (byte* p = buffer)
        {
            *(uint*)p = 0x10000u | SettingSize;
            var status = ((delegate* unmanaged[Cdecl]<nint, nint, uint, byte*, uint*, int>)QueryInterface(0xEA99498D))(session, profile, id, p, &extra);
            return status == 0 ? *(uint*)(p + ValueOffset) : null;
        }
    }

    static void Write(nint session, nint profile, uint id, uint? value)
    {
        if (value is null)
        {
            var restore = (delegate* unmanaged[Cdecl]<nint, nint, uint, int>)QueryInterface(0x7DD5B261);
            var status = restore(session, profile, id);
            if (status is not (0 or NotFound)) Check(status, "reset a setting");
            return;
        }
        var buffer = new byte[SettingSize];
        fixed (byte* p = buffer)
        {
            *(uint*)p = 0x10000u | SettingSize;
            *(uint*)(p + 4100) = id;
            *(uint*)(p + ValueOffset) = value.Value;
            Check(((delegate* unmanaged[Cdecl]<nint, nint, byte*, uint, uint, int>)QueryInterface(0x8A2CF5F5))(session, profile, p, 0, 0), "change a setting");
        }
    }

    static void Save(nint session) =>
        Check(((delegate* unmanaged[Cdecl]<nint, int>)QueryInterface(0xFCBC7E14))(session), "save its settings");

    static nint BaseProfile(nint session)
    {
        nint profile = 0;
        Check(((delegate* unmanaged[Cdecl]<nint, nint*, int>)QueryInterface(0xDA8466A0))(session, &profile), "open its global settings");
        return profile;
    }

    public static uint? GetShaderCache() => WithSession(session => Read(session, BaseProfile(session), ShaderCacheSize));

    public static void SetShaderCache(uint? megabytes) => WithSession(session =>
    {
        Write(session, BaseProfile(session), ShaderCacheSize, megabytes);
        Save(session);
        return true;
    });

    public static DriverSettings GetDriver(string exe) => WithSession(session =>
    {
        var profile = FindProfile(session, exe);
        if (profile == 0) return new DriverSettings();
        uint? Value(uint id) => Read(session, profile, id);
        return new DriverSettings
        {
            Filtering = Value(FilterQuality) switch { HighQuality => "quality", HighPerformance => "performance", _ => "default" },
            Anisotropic = Value(AnisoMode) == 1 ? (int)(Value(AnisoLevel) ?? 0) : 0,
            LowLatency = Value(LatencyState) switch { 1 => "on", 2 => "ultra", _ => "default" },
            Vsync = Value(VsyncMode) switch { VsyncOff => "off", VsyncOn => "on", _ => "default" },
            MaxPower = Value(PowerState) == 1,
            FpsCap = (int)(Value(FrameCap) ?? 0)
        };
    });

    public static DriverSettings SetDriver(string gameName, string exe, DriverSettings wanted)
    {
        WithSession(session =>
        {
            var profile = FindProfile(session, exe);
            if (profile == 0) profile = CreateProfile(session, gameName, exe);
            var level = wanted.Anisotropic is 2 or 4 or 8 or 16 ? (uint?)wanted.Anisotropic : null;
            Write(session, profile, AnisoMode, level is null ? null : 1u);
            Write(session, profile, AnisoLevel, level);
            Write(session, profile, FilterQuality, wanted.Filtering switch { "quality" => HighQuality, "performance" => HighPerformance, _ => null });
            Write(session, profile, VsyncMode, wanted.Vsync switch { "off" => VsyncOff, "on" => VsyncOn, _ => null });
            Write(session, profile, PowerState, wanted.MaxPower ? 1u : null);
            Write(session, profile, FrameCap, wanted.FpsCap is >= 20 and <= 1000 ? (uint)wanted.FpsCap : null);
            var latency = wanted.LowLatency is "on" or "ultra";
            Write(session, profile, PreRendered, latency ? 1u : null);
            Write(session, profile, UltraLatency, wanted.LowLatency == "ultra" ? 1u : null);
            Write(session, profile, LatencyState, wanted.LowLatency switch { "on" => 1u, "ultra" => 2u, _ => null });
            Save(session);
            return true;
        });
        return GetDriver(exe);
    }

    public static DriverSettings ResetDriver(string exe)
    {
        WithSession(session =>
        {
            var profile = FindProfile(session, exe);
            if (profile == 0) return false;
            foreach (var id in ManagedSettings) Write(session, profile, id, null);
            Save(session);
            return true;
        });
        return GetDriver(exe);
    }
}
