namespace GlacierHUD.Models;

public readonly record struct SystemMetrics(
    double CpuTempC,
    double GpuTempC,
    double CpuUsagePercent,
    double MemoryUsagePercent,
    double BoardTempC,
    double GpuUsagePercent,
    int FanRpm,
    double CpuPowerWatts,
    int GpuFanRpm = 0,
    double GpuPowerWatts = 0,
    double MemoryUsedGb = 0,
    double MemoryTotalGb = 0)
{
    /// <summary>
    /// Builds the 10-byte HID Output Report payload expected by the HCF300 / HKCF300
    /// water cooler display (VID 0xAA88, PID 0x8666, Report ID 0x00).
    /// Layout reverse-engineered from CPU COOLER V3.0.exe (MainForm.Timer_Tick) + SendTemp.exe:
    ///   [0] CPU Temp (°C, uint8)
    ///   [1] GPU Temp (°C, uint8)
    ///   [2] CPU Usage (%, uint8)
    ///   [3] Memory Usage (%, uint8)
    ///   [4] Motherboard/System Temp (°C, uint8)
    ///   [5] GPU Usage (%, uint8)
    ///   [6] Fan RPM High Byte ((rpm >> 8) & 0xFF)
    ///   [7] Fan RPM Low Byte (rpm & 0xFF)
    ///   [8] CPU Power High Byte ((watts >> 8) & 0xFF)
    ///   [9] CPU Power Low Byte (watts & 0xFF)
    /// </summary>
    public byte[] ToHidPayload(bool sendFahrenheit = false)
    {
        double cpuT = sendFahrenheit ? ToFahrenheit(CpuTempC) : CpuTempC;
        double gpuT = sendFahrenheit ? ToFahrenheit(GpuTempC) : GpuTempC;
        double brdT = sendFahrenheit ? ToFahrenheit(BoardTempC) : BoardTempC;

        int fan = Math.Clamp(FanRpm, 0, 65535);
        int power = Math.Clamp((int)Math.Round(CpuPowerWatts), 0, 65535);

        return
        [
            ClampByte(cpuT),
            ClampByte(gpuT),
            ClampByte(CpuUsagePercent, 0, 100),
            ClampByte(MemoryUsagePercent, 0, 100),
            ClampByte(brdT),
            ClampByte(GpuUsagePercent, 0, 100),
            (byte)((fan >> 8) & 0xFF),
            (byte)(fan & 0xFF),
            (byte)((power >> 8) & 0xFF),
            (byte)(power & 0xFF),
        ];
    }

    public static double ToFahrenheit(double celsius) => celsius > 0 ? (celsius * 9.0 / 5.0) + 32.0 : 0;

    private static byte ClampByte(double value, int min = 0, int max = 255)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
        return (byte)Math.Clamp((int)Math.Round(value), min, max);
    }
}
