using GlacierHUD.Native;

namespace GlacierHUD.Hardware;

public readonly record struct GpuMetrics(double TempC, double UsagePercent, int FanRpm, double PowerWatts);

public sealed class GpuReader
{
    public GpuMetrics Read()
    {
        nint matching = IOKitNative.IOServiceMatching("IOAccelerator");
        if (matching == 0) return default;

        int kr = IOKitNative.IOServiceGetMatchingServices(0, matching, out uint iterator);
        if (kr != 0 || iterator == 0) return default;

        GpuMetrics best = default;
        nint perfKey = IOKitNative.CreateCFString("PerformanceStatistics");
        try
        {
            uint entry;
            while ((entry = IOKitNative.IOIteratorNext(iterator)) != 0)
            {
                try
                {
                    nint perfDict = IOKitNative.IORegistryEntryCreateCFProperty(entry, perfKey, 0, 0);
                    if (perfDict == 0) continue;
                    try
                    {
                        if (IOKitNative.CFGetTypeID(perfDict) != IOKitNative.CFDictionaryGetTypeID())
                            continue;

                        double temp = 0;
                        if (IOKitNative.TryGetDictLong(perfDict, "Temperature(C)", out long t) && t is > 0 and < 150)
                            temp = t;

                        double usage = 0;
                        if (IOKitNative.TryGetDictLong(perfDict, "Device Utilization %", out long u))
                            usage = Math.Clamp(u, 0, 100);
                        else if (IOKitNative.TryGetDictLong(perfDict, "GPU Activity(%)", out long act))
                            usage = Math.Clamp(act, 0, 100);

                        int fanRpm = 0;
                        if (IOKitNative.TryGetDictLong(perfDict, "Fan Speed(RPM)", out long rpm) && rpm > 0)
                            fanRpm = (int)rpm;

                        double power = 0;
                        if (IOKitNative.TryGetDictLong(perfDict, "Total Power(W)", out long watts) && watts > 0)
                            power = watts;

                        // Prefer discrete GPU reporting temperature, or higher activity if none reports temp
                        if (temp > best.TempC || (best.TempC == 0 && usage >= best.UsagePercent))
                        {
                            best = new GpuMetrics(temp, usage, fanRpm, power);
                        }
                    }
                    finally
                    {
                        IOKitNative.CFRelease(perfDict);
                    }
                }
                finally
                {
                    IOKitNative.IOObjectRelease(entry);
                }
            }
        }
        finally
        {
            if (perfKey != 0) IOKitNative.CFRelease(perfKey);
            IOKitNative.IOObjectRelease(iterator);
        }

        return best;
    }
}
