using GlacierHUD.Models;

namespace GlacierHUD.Hardware;

public sealed class HardwareMonitor : IDisposable
{
    private readonly SmcReader _smc = new();
    private readonly MachMetricsReader _mach = new();
    private readonly GpuReader _gpu = new();

    public bool IsSmcAvailable => _smc.IsConnected;

    public SystemMetrics Sample()
    {
        double cpuTemp = _smc.ReadCpuTempC();
        double cpuPower = _smc.ReadCpuPowerWatts();
        double boardTemp = _smc.ReadBoardTempC();
        int fanRpm = _smc.ReadPrimaryFanRpm();

        double cpuUsage = _mach.ReadCpuUsagePercent();
        var (memPct, memUsedGb, memTotalGb) = _mach.ReadMemoryUsage();

        GpuMetrics gpu = _gpu.Read();
        double gpuTemp = gpu.TempC > 0 ? gpu.TempC : _smc.ReadGpuTempFallbackC();

        return new SystemMetrics(
            CpuTempC: cpuTemp,
            GpuTempC: gpuTemp,
            CpuUsagePercent: cpuUsage,
            MemoryUsagePercent: memPct,
            BoardTempC: boardTemp,
            GpuUsagePercent: gpu.UsagePercent,
            FanRpm: fanRpm,
            CpuPowerWatts: cpuPower,
            GpuFanRpm: gpu.FanRpm,
            GpuPowerWatts: gpu.PowerWatts,
            MemoryUsedGb: memUsedGb,
            MemoryTotalGb: memTotalGb);
    }

    public void Dispose()
    {
        _smc.Dispose();
    }
}
