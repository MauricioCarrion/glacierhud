using System.Runtime.InteropServices;
using GlacierHUD.Native;

namespace GlacierHUD.Hardware;

public sealed class MachMetricsReader
{
    private ulong _prevUser;
    private ulong _prevSystem;
    private ulong _prevIdle;
    private ulong _prevNice;
    private bool _hasCpuBaseline;
    private readonly ulong _totalMemoryBytes;

    public MachMetricsReader()
    {
        _totalMemoryBytes = ReadTotalMemoryBytes();
        // Capture initial baseline so first real tick already has a valid delta
        _ = ReadCpuUsagePercent();
    }

    public unsafe double ReadCpuUsagePercent()
    {
        int kr = MachNative.host_processor_info(
            MachNative.mach_host_self(),
            MachNative.PROCESSOR_CPU_LOAD_INFO,
            out uint cpuCount,
            out nint infoPtr,
            out uint infoCnt);

        if (kr != 0 || infoPtr == 0)
            return 0;

        try
        {
            uint* data = (uint*)infoPtr;
            ulong user = 0, system = 0, idle = 0, nice = 0;
            for (int i = 0; i < cpuCount; i++)
            {
                int baseIdx = i * MachNative.CPU_STATE_MAX;
                user += data[baseIdx + MachNative.CPU_STATE_USER];
                system += data[baseIdx + MachNative.CPU_STATE_SYSTEM];
                idle += data[baseIdx + MachNative.CPU_STATE_IDLE];
                nice += data[baseIdx + MachNative.CPU_STATE_NICE];
            }

            if (!_hasCpuBaseline)
            {
                _prevUser = user;
                _prevSystem = system;
                _prevIdle = idle;
                _prevNice = nice;
                _hasCpuBaseline = true;
                return 0;
            }

            ulong dUser = user - _prevUser;
            ulong dSystem = system - _prevSystem;
            ulong dIdle = idle - _prevIdle;
            ulong dNice = nice - _prevNice;

            _prevUser = user;
            _prevSystem = system;
            _prevIdle = idle;
            _prevNice = nice;

            ulong total = dUser + dSystem + dIdle + dNice;
            if (total == 0) return 0;

            double busy = dUser + dSystem + dNice;
            return Math.Clamp((busy / total) * 100.0, 0.0, 100.0);
        }
        finally
        {
            MachNative.vm_deallocate(MachNative.mach_task_self(), infoPtr, infoCnt * sizeof(uint));
        }
    }

    public (double UsagePercent, double UsedGb, double TotalGb) ReadMemoryUsage()
    {
        if (_totalMemoryBytes == 0) return (0, 0, 0);

        var stats = new VmStatistics64();
        uint count = MachNative.HOST_VM_INFO64_COUNT;
        int kr = MachNative.host_statistics64(
            MachNative.mach_host_self(),
            MachNative.HOST_VM_INFO64,
            ref stats,
            ref count);

        if (kr != 0) return (0, 0, _totalMemoryBytes / (1024.0 * 1024.0 * 1024.0));

        ulong pageSize = (ulong)Environment.SystemPageSize;
        // Matches macOS Activity Monitor "Memory Used": App (internal - purgeable) + Wired + Compressed
        ulong appPages = stats.internal_page_count > stats.purgeable_count
            ? stats.internal_page_count - stats.purgeable_count
            : 0;
        ulong usedPages = appPages + stats.wire_count + stats.compressor_page_count;
        ulong usedBytes = usedPages * pageSize;

        double totalGb = _totalMemoryBytes / (1024.0 * 1024.0 * 1024.0);
        double usedGb = usedBytes / (1024.0 * 1024.0 * 1024.0);
        double pct = Math.Clamp((usedBytes / (double)_totalMemoryBytes) * 100.0, 0.0, 100.0);
        return (pct, usedGb, totalGb);
    }

    private static ulong ReadTotalMemoryBytes()
    {
        nuint len = sizeof(ulong);
        int rc = MachNative.sysctlbyname("hw.memsize", out ulong mem, ref len, 0, 0);
        return rc == 0 ? mem : 0;
    }
}
