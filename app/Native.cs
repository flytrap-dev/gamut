using System.Runtime.InteropServices;
using System.Text;

namespace Gamut;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct DevMode
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
    public ushort SpecVersion, DriverVersion, Size, DriverExtra;
    public uint Fields;
    public int PositionX, PositionY;
    public uint Orientation, FixedOutput;
    public short Color, Duplex, YResolution, TTOption, Collate;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
    public ushort LogPixels;
    public uint BitsPerPel, Width, Height, Flags, Frequency;
    public uint IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;

    public static DevMode Create() => new()
    {
        DeviceName = "", FormName = "", Size = (ushort)Marshal.SizeOf<DevMode>()
    };
}

[StructLayout(LayoutKind.Sequential)]
public struct Rect { public int Left, Top, Right, Bottom; }

[StructLayout(LayoutKind.Sequential)]
public struct MemoryStatus
{
    public uint Length, Load;
    public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct PhysicalMonitor
{
    public nint Handle;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
}

[StructLayout(LayoutKind.Sequential)]
public struct PointI { public int X, Y; }

[StructLayout(LayoutKind.Sequential)]
public struct SizeI { public int W, H; }

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct BlendFunction { public byte Op, Flags, Alpha, Format; }

public static class Native
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettingsW(string device, int index, ref DevMode mode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsExW(string device, ref DevMode mode, nint hwnd, uint flags, nint param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsExW(string device, nint mode, nint hwnd, uint flags, nint param);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern nint CreateDCW(string? driver, string device, string? port, nint mode);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] public static extern bool SetDeviceGammaRamp(nint dc, ushort[] ramp);
    [DllImport("gdi32.dll")] public static extern bool GetDeviceGammaRamp(nint dc, [Out] ushort[] ramp);

    [DllImport("user32.dll")] public static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] public static extern int QueryDisplayConfig(uint flags, ref uint pathCount, byte[] paths, ref uint modeCount, byte[] modes, nint topology);
    [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(byte[] packet);

    [DllImport("Magnification.dll")] public static extern bool MagInitialize();
    [DllImport("Magnification.dll")] public static extern bool MagUninitialize();
    [DllImport("Magnification.dll")] public static extern bool MagSetFullscreenColorEffect(float[] matrix);

    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("kernel32.dll")] public static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(nint process, uint flags, StringBuilder name, ref uint size);
    [DllImport("psapi.dll")] public static extern bool EnumProcesses([Out] uint[] ids, uint bytes, out uint needed);

    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("user32.dll")] public static extern nint MonitorFromPoint(PointI point, uint flags);
    [DllImport("dxva2.dll")] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);
    [DllImport("dxva2.dll")] public static extern bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitors(uint count, PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] public static extern bool GetVCPFeatureAndVCPFeatureReply(nint monitor, byte code, nint type, out uint current, out uint max);
    [DllImport("dxva2.dll")] public static extern bool SetVCPFeature(nint monitor, byte code, uint value);

    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")] public static extern bool SystemParametersInfoW(uint action, uint param, int[] value, uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint hwnd, uint attribute, ref int value, uint size);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] public static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] public static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(nint obj);
    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(nint hwnd, nint screen, ref PointI position, ref SizeI size, nint source, ref PointI origin, uint key, ref BlendFunction blend, uint flags);

    public delegate void WindowEvent(nint hook, uint kind, nint hwnd, int target, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint first, uint last, nint module, WindowEvent handler, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(nint hook);
    public static nint WatchFrontWindow(WindowEvent handler) => SetWinEventHook(3, 3, 0, handler, 0, 0, 0);

    delegate bool WindowVisitor(nint hwnd, nint param);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visit, nint param);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);

    public static HashSet<uint> ProcessesWithWindows()
    {
        var found = new HashSet<uint>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out var pid);
            found.Add(pid);
            return true;
        }, 0);
        return found;
    }

    public static string? ProcessPath(uint pid)
    {
        var handle = OpenProcess(0x1000, false, pid);
        if (handle == 0) return null;
        try
        {
            var name = new StringBuilder(1024);
            var size = (uint)name.Capacity;
            return QueryFullProcessImageNameW(handle, 0, name, ref size) ? name.ToString() : null;
        }
        finally { CloseHandle(handle); }
    }
}
