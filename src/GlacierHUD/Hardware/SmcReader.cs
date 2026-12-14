using System.Runtime.InteropServices;
using GlacierHUD.Native;

namespace GlacierHUD.Hardware;

public sealed class SmcReader : IDisposable
{
    private const uint KernelIndexSmc = 2;
    private const byte SmcCmdReadBytes = 5;
    private const byte SmcCmdReadKeyInfo = 9;

    private uint _connection;
    private bool _disposed;
    private readonly Dictionary<uint, SMCKeyData_keyInfo_t> _keyInfoCache = new();

    public bool IsConnected => _connection != 0;

    public SmcReader()
    {
        TryOpen();
    }

    public bool TryOpen()
    {
        if (_connection != 0) return true;
        uint service = IOKitNative.IOServiceGetMatchingService(0, IOKitNative.IOServiceMatching("AppleSMC"));
        if (service == 0) return false;
        try
        {
            int kr = IOKitNative.IOServiceOpen(service, MachNative.mach_task_self(), 0, out uint conn);
            if (kr == 0 && conn != 0)
            {
                _connection = conn;
                return true;
            }
            return false;
        }
        finally
        {
            IOKitNative.IOObjectRelease(service);
        }
    }

    public double ReadCpuTempC()
    {
        // Primary package/die sensors (Intel + VirtualSMC + Apple)
        string[] primary = ["TC0P", "TC0D", "TC0E", "TC0F", "TC0H", "TC0p", "Tp09", "Tp01"];
        foreach (string key in primary)
        {
            if (TryReadDouble(key, out double val) && val is > 1.0 and < 125.0)
                return val;
        }

        // Fallback: average of per-core sensors TC0C..TC7C
        double sum = 0;
        int count = 0;
        for (int i = 0; i < 8; i++)
        {
            if (TryReadDouble($"TC{i}C", out double val) && val is > 1.0 and < 125.0)
            {
                sum += val;
                count++;
            }
        }
        return count > 0 ? sum / count : 0;
    }

    public double ReadCpuPowerWatts()
    {
        string[] keys = ["PCPT", "PCPR", "PCTR", "PCPC", "PC0C", "PC0R", "PCAM"];
        foreach (string key in keys)
        {
            if (TryReadDouble(key, out double val) && val is > 0.1 and < 600.0)
                return val;
        }
        return 0;
    }

    public double ReadBoardTempC()
    {
        string[] keys = ["TM0P", "TM0S", "TA0P", "TA0p", "Ts0P", "TH0P", "Tm0P"];
        foreach (string key in keys)
        {
            if (TryReadDouble(key, out double val) && val is > 1.0 and < 120.0)
                return val;
        }
        return 0;
    }

    public double ReadGpuTempFallbackC()
    {
        string[] keys = ["TG0D", "TG0P", "TG0H", "TGDD", "Tg05"];
        foreach (string key in keys)
        {
            if (TryReadDouble(key, out double val) && val is > 1.0 and < 125.0)
                return val;
        }
        return 0;
    }

    public int ReadPrimaryFanRpm()
    {
        int fanCount = 6;
        if (TryReadDouble("FNum", out double fn) && fn is >= 1 and <= 16)
            fanCount = (int)fn;

        for (int i = 0; i < fanCount; i++)
        {
            if (TryReadDouble($"F{i}Ac", out double rpm) && rpm >= 100 && rpm < 15000)
                return (int)Math.Round(rpm);
        }
        return 0;
    }

    public unsafe bool TryReadDouble(string keyName, out double value)
    {
        value = 0;
        if (_connection == 0 && !TryOpen()) return false;
        if (keyName.Length != 4) return false;

        uint key = StrToFourCC(keyName);
        if (!_keyInfoCache.TryGetValue(key, out var keyInfo))
        {
            var infoIn = new SMCKeyData_t { key = key, data8 = SmcCmdReadKeyInfo };
            var infoOut = new SMCKeyData_t();
            nuint infoOutSize = (nuint)Marshal.SizeOf<SMCKeyData_t>();
            int krInfo = IOKitNative.IOConnectCallStructMethod(
                _connection, KernelIndexSmc, &infoIn, (nuint)Marshal.SizeOf<SMCKeyData_t>(), &infoOut, ref infoOutSize);
            if (krInfo != 0 || infoOut.result != 0 || infoOut.keyInfo.dataSize == 0)
                return false;
            keyInfo = infoOut.keyInfo;
            _keyInfoCache[key] = keyInfo;
        }

        var readIn = new SMCKeyData_t { key = key, data8 = SmcCmdReadBytes, keyInfo = keyInfo };
        var readOut = new SMCKeyData_t();
        nuint readOutSize = (nuint)Marshal.SizeOf<SMCKeyData_t>();
        int kr = IOKitNative.IOConnectCallStructMethod(
            _connection, KernelIndexSmc, &readIn, (nuint)Marshal.SizeOf<SMCKeyData_t>(), &readOut, ref readOutSize);
        if (kr != 0 || readOut.result != 0)
            return false;

        Span<byte> b = stackalloc byte[32];
        int sz = (int)Math.Min(32u, keyInfo.dataSize);
        for (int i = 0; i < sz; i++) b[i] = readOut.bytes[i];

        string dt = FourCCToStr(keyInfo.dataType);
        switch (dt)
        {
            case "sp78" when sz >= 2:
                value = (short)((b[0] << 8) | b[1]) / 256.0;
                return true;
            case "sp87" when sz >= 2:
                value = (short)((b[0] << 8) | b[1]) / 128.0;
                return true;
            case "sp96" when sz >= 2:
                value = (short)((b[0] << 8) | b[1]) / 64.0;
                return true;
            case "spa5" when sz >= 2:
                value = (short)((b[0] << 8) | b[1]) / 32.0;
                return true;
            case "fpe2" when sz >= 2:
                value = (ushort)((b[0] << 8) | b[1]) / 4.0;
                return true;
            case "flt " when sz >= 4:
                value = BitConverter.ToSingle(b[..4]);
                return true;
            case "ui8 " when sz >= 1:
                value = b[0];
                return true;
            case "ui16" when sz >= 2:
                value = (b[0] << 8) | b[1];
                return true;
            case "ui32" when sz >= 4:
                value = (uint)((b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3]);
                return true;
            default:
                return false;
        }
    }

    private static uint StrToFourCC(string s)
        => ((uint)s[0] << 24) | ((uint)s[1] << 16) | ((uint)s[2] << 8) | s[3];

    private static string FourCCToStr(uint v)
        => new([(char)((v >> 24) & 0xFF), (char)((v >> 16) & 0xFF), (char)((v >> 8) & 0xFF), (char)(v & 0xFF)]);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_connection != 0)
        {
            IOKitNative.IOServiceClose(_connection);
            _connection = 0;
        }
    }
}
