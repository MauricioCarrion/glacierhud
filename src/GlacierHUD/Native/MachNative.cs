using System.Runtime.InteropServices;

namespace GlacierHUD.Native;

internal static class MachNative
{
    public const string SystemLib = "/usr/lib/libSystem.B.dylib";

    public const int PROCESSOR_CPU_LOAD_INFO = 2;
    public const int CPU_STATE_USER = 0;
    public const int CPU_STATE_SYSTEM = 1;
    public const int CPU_STATE_IDLE = 2;
    public const int CPU_STATE_NICE = 3;
    public const int CPU_STATE_MAX = 4;

    public const int HOST_VM_INFO64 = 4;
    public const uint HOST_VM_INFO64_COUNT = 38;

    [DllImport(SystemLib)] public static extern uint mach_task_self();
    [DllImport(SystemLib)] public static extern uint mach_host_self();

    [DllImport(SystemLib)]
    public static extern int host_processor_info(
        uint host,
        int flavor,
        out uint outProcessorCount,
        out nint outProcessorInfo,
        out uint outProcessorInfoCnt);

    [DllImport(SystemLib)]
    public static extern int vm_deallocate(uint targetTask, nint address, nuint size);

    [DllImport(SystemLib)]
    public static extern int host_statistics64(
        uint hostPriv,
        int flavor,
        ref VmStatistics64 hostInfoOut,
        ref uint hostInfoOutCnt);

    [DllImport(SystemLib)]
    public static extern int sysctlbyname(
        string name,
        out ulong oldp,
        ref nuint oldlenp,
        nint newp,
        nuint newlen);
}

[StructLayout(LayoutKind.Sequential)]
internal struct VmStatistics64
{
    public uint free_count;
    public uint active_count;
    public uint inactive_count;
    public uint wire_count;
    public ulong zero_fill_count;
    public ulong reactivations;
    public ulong pageins;
    public ulong pageouts;
    public ulong faults;
    public ulong cow_faults;
    public ulong lookups;
    public ulong hits;
    public ulong purges;
    public uint purgeable_count;
    public uint speculative_count;
    public ulong decompressions;
    public ulong compressions;
    public ulong swapins;
    public ulong swapouts;
    public uint compressor_page_count;
    public uint throttled_count;
    public uint external_page_count;
    public uint internal_page_count;
    public ulong total_uncompressed_pages_in_compressor;
}
