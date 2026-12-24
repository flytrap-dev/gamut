using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Gamut;

public sealed record Sample(double Cpu, double Ram, double RamUsedGb, double RamTotalGb,
    double? Gpu, double? Vram, double? VramUsedGb, double? VramTotalGb, int? GpuTemp, int? GpuWatts, int? GpuClock);

public sealed class Telemetry
{
    [StructLayout(LayoutKind.Sequential)] struct Utilization { public uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)] struct Memory { public ulong Total, Free, Used; }

    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetName(nint device, byte[] name, uint length);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(nint device, out Utilization rates);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(nint device, out Memory memory);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(nint device, int sensor, out uint value);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(nint device, out uint milliwatts);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(nint device, int type, out uint megahertz);

    readonly nint device;
    long lastIdle, lastTotal;

    public string GpuName { get; } = "Graphics card";
    public string CpuName { get; }

    public Telemetry()
    {
        try
        {
            if (nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out var handle) == 0)
            {
                device = handle;
                var name = new byte[96];
                if (nvmlDeviceGetName(handle, name, 96) == 0) GpuName = Encoding.ASCII.GetString(name).Split('\0')[0].Replace("NVIDIA ", "");
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { device = 0; }
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        CpuName = (key?.GetValue("ProcessorNameString") as string ?? "Processor").Trim();
        Read();
    }

    public Sample Read()
    {
        Native.GetSystemTimes(out var idle, out var kernel, out var user);
        var total = kernel + user;
        var cpu = total == lastTotal ? 0 : 100.0 * (1 - (double)(idle - lastIdle) / (total - lastTotal));
        (lastIdle, lastTotal) = (idle, total);

        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        Native.GlobalMemoryStatusEx(ref memory);
        const double gb = 1024.0 * 1024 * 1024;
        var ramUsed = (memory.TotalPhys - memory.AvailPhys) / gb;
        var sample = new Sample(Math.Clamp(cpu, 0, 100), memory.Load, ramUsed, memory.TotalPhys / gb, null, null, null, null, null, null, null);
        if (device == 0) return sample;

        if (nvmlDeviceGetUtilizationRates(device, out var rates) == 0) sample = sample with { Gpu = rates.Gpu };
        if (nvmlDeviceGetMemoryInfo(device, out var vram) == 0 && vram.Total > 0)
            sample = sample with { Vram = 100.0 * vram.Used / vram.Total, VramUsedGb = vram.Used / gb, VramTotalGb = vram.Total / gb };
        if (nvmlDeviceGetTemperature(device, 0, out var temperature) == 0) sample = sample with { GpuTemp = (int)temperature };
        if (nvmlDeviceGetPowerUsage(device, out var power) == 0) sample = sample with { GpuWatts = (int)(power / 1000) };
        if (nvmlDeviceGetClockInfo(device, 0, out var clock) == 0) sample = sample with { GpuClock = (int)clock };
        return sample;
    }
}
