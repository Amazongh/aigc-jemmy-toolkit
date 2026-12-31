using System;
using System.Runtime.InteropServices;

namespace JemmyWidget;

public readonly record struct HardwareMetrics(
    int CpuPercent,
    int MemoryPercent,
    double MemoryUsedGb,
    double MemoryTotalGb
);

/// <summary>
/// Zero-dependency, zero-lag Win32 CPU and RAM monitor using GetSystemTimes + GlobalMemoryStatusEx.
/// </summary>
public sealed class SystemMetricsService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
        public ulong ToUInt64() => ((ulong)dwHighDateTime << 32) | dwLowDateTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasPrev;
    private int _lastCpu;

    public HardwareMetrics Sample()
    {
        int cpu = _lastCpu;
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong i = idle.ToUInt64();
            ulong k = kernel.ToUInt64();
            ulong u = user.ToUInt64();
            if (_hasPrev)
            {
                ulong dIdle = i >= _prevIdle ? i - _prevIdle : 0;
                ulong dKernel = k >= _prevKernel ? k - _prevKernel : 0;
                ulong dUser = u >= _prevUser ? u - _prevUser : 0;
                ulong total = dKernel + dUser;
                if (total > 0)
                {
                    double busy = Math.Clamp((total - dIdle) * 100.0 / total, 0.0, 100.0);
                    cpu = (int)Math.Round(busy);
                    _lastCpu = cpu;
                }
            }
            _prevIdle = i;
            _prevKernel = k;
            _prevUser = u;
            _hasPrev = true;
        }

        int memPct = 0;
        double usedGb = 0;
        double totalGb = 0;
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            memPct = (int)mem.dwMemoryLoad;
            totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
            usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
        }

        return new HardwareMetrics(cpu, memPct, Math.Round(usedGb, 1), Math.Round(totalGb, 1));
    }
}
