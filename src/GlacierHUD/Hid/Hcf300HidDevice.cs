using GlacierHUD.Models;
using GlacierHUD.Native;

namespace GlacierHUD.Hid;

public sealed class Hcf300HidDevice : IDisposable
{
    public const int VendorId = 0xAA88;
    public const int ProductId = 0x8666;

    private nint _manager;
    private nint _device;
    private bool _disposed;

    public bool IsConnected => _device != 0;
    public string DeviceName { get; private set; } = "HCF300 / HKCF300";
    public int OutputReportSize { get; private set; } = 10;
    public string? LastError { get; private set; }
    public int LastStatus { get; private set; }

    public bool EnsureConnected()
    {
        if (_device != 0) return true;
        return TryConnect();
    }

    public bool TryConnect()
    {
        Disconnect();

        _manager = IOKitNative.IOHIDManagerCreate(0, IOKitNative.kIOHIDOptionsTypeNone);
        if (_manager == 0)
        {
            LastError = "Falha ao criar IOHIDManager";
            return false;
        }

        nint matching = CreateVidPidMatching(VendorId, ProductId);
        if (matching != 0)
        {
            IOKitNative.IOHIDManagerSetDeviceMatching(_manager, matching);
            IOKitNative.CFRelease(matching);
        }

        int openMgr = IOKitNative.IOHIDManagerOpen(_manager, IOKitNative.kIOHIDOptionsTypeNone);
        if (openMgr != 0)
        {
            LastStatus = openMgr;
            LastError = $"IOHIDManagerOpen falhou (0x{openMgr:X8})";
            Disconnect();
            return false;
        }

        nint devSet = IOKitNative.IOHIDManagerCopyDevices(_manager);
        if (devSet == 0)
        {
            LastError = "Water cooler USB HID (0xAA88:0x8666) não encontrado";
            Disconnect();
            return false;
        }

        try
        {
            long count = IOKitNative.CFSetGetCount(devSet);
            if (count <= 0)
            {
                LastError = "Water cooler USB HID (0xAA88:0x8666) não encontrado";
                Disconnect();
                return false;
            }

            nint[] devices = new nint[count];
            IOKitNative.CFSetGetValues(devSet, devices);

            nint chosen = devices[0];
            int maxOut = IOKitNative.GetHidIntProperty(chosen, "MaxOutputReportSize");
            string name = IOKitNative.GetHidStringProperty(chosen, "Product");

            int openDev = IOKitNative.IOHIDDeviceOpen(chosen, IOKitNative.kIOHIDOptionsTypeNone);
            if (openDev != 0)
            {
                LastStatus = openDev;
                LastError = $"IOHIDDeviceOpen falhou (0x{openDev:X8})";
                Disconnect();
                return false;
            }

            IOKitNative.CFRetain(chosen);
            _device = chosen;
            OutputReportSize = maxOut > 0 ? maxOut : 10;
            if (!string.IsNullOrWhiteSpace(name))
                DeviceName = name;

            LastError = null;
            LastStatus = 0;
            return true;
        }
        finally
        {
            IOKitNative.CFRelease(devSet);
        }
    }

    public unsafe bool SendMetrics(SystemMetrics metrics, bool sendFahrenheit = false)
    {
        if (!EnsureConnected())
            return false;

        byte[] payload = metrics.ToHidPayload(sendFahrenheit);
        int reportLen = Math.Max(OutputReportSize, 10);
        byte[] report = new byte[reportLen];
        Array.Copy(payload, 0, report, 0, Math.Min(payload.Length, reportLen));

        fixed (byte* ptr = report)
        {
            int kr = IOKitNative.IOHIDDeviceSetReport(
                _device,
                IOKitNative.kIOHIDReportTypeOutput,
                0,
                ptr,
                reportLen);

            LastStatus = kr;
            if (kr != 0)
            {
                LastError = $"IOHIDDeviceSetReport falhou (0x{kr:X8})";
                Disconnect();
                return false;
            }
        }

        LastError = null;
        return true;
    }

    public void Disconnect()
    {
        if (_device != 0)
        {
            try { IOKitNative.IOHIDDeviceClose(_device, IOKitNative.kIOHIDOptionsTypeNone); } catch { }
            IOKitNative.CFRelease(_device);
            _device = 0;
        }

        if (_manager != 0)
        {
            try { IOKitNative.IOHIDManagerClose(_manager, IOKitNative.kIOHIDOptionsTypeNone); } catch { }
            IOKitNative.CFRelease(_manager);
            _manager = 0;
        }
    }

    private static nint CreateVidPidMatching(int vid, int pid)
    {
        nint dict = IOKitNative.CFDictionaryCreateMutable(
            0, 2,
            IOKitNative.kCFTypeDictionaryKeyCallBacks,
            IOKitNative.kCFTypeDictionaryValueCallBacks);
        if (dict == 0) return 0;

        nint kVid = IOKitNative.CreateCFString("VendorID");
        nint kPid = IOKitNative.CreateCFString("ProductID");
        int v = vid;
        int p = pid;
        nint nVid = IOKitNative.CFNumberCreate(0, IOKitNative.kCFNumberSInt32Type, ref v);
        nint nPid = IOKitNative.CFNumberCreate(0, IOKitNative.kCFNumberSInt32Type, ref p);

        IOKitNative.CFDictionarySetValue(dict, kVid, nVid);
        IOKitNative.CFDictionarySetValue(dict, kPid, nPid);

        IOKitNative.CFRelease(kVid);
        IOKitNative.CFRelease(kPid);
        IOKitNative.CFRelease(nVid);
        IOKitNative.CFRelease(nPid);
        return dict;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Disconnect();
    }
}
